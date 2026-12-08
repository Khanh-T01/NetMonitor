using NetMonitor.Algorithms;
using NetMonitor.Core.Graph;
using NetMonitor.Core.Models;
using NetMonitor.Pages;

namespace NetMonitor.Analysis;

/// <summary>
/// Module 8 – phân tích và khoanh vùng sự cố trên mô hình topology.
/// Mọi mô phỏng chỉ chạy trên "mặt nạ" nút/cạnh bị loại trong bộ nhớ, không sửa đồ thị gốc.
/// Kết quả là NGHI VẤN dựa trên mô hình nhập tay, không khẳng định nguyên nhân thật.
/// Không ném exception cho dữ liệu đầu vào xấu: trả về báo cáo IsValid=false kèm Messages.
/// </summary>
public sealed class FaultAnalysisService : IFaultAnalysisService
{
    private readonly NetworkGraph _graph;
    private readonly Dictionary<string, Device> _devices;
    private readonly LocationDirectory _locations;
    private readonly Func<DateTime> _clock;

    public FaultAnalysisService(
        NetworkGraph graph, IEnumerable<Device> devices, LocationDirectory locations,
        Func<DateTime>? utcClock = null)
    {
        _graph = graph;
        _devices = devices.ToDictionary(d => d.Id);
        _locations = locations;
        _clock = utcClock ?? (() => DateTime.UtcNow);
    }

    // ------------------------------------------------------------------ Luồng 1
    public FaultAnalysisReport SimulateFailure(FaultSimulationRequest request)
    {
        var source = request?.SourceDeviceId ?? "";
        var report = NewReport(AnalysisMode.Simulation, source);
        if (request is null)
        {
            report.IsValid = false;
            report.Messages.Add("Yêu cầu mô phỏng rỗng.");
            return report;
        }
        if (!CheckSource(report, source)) return report;

        var unknownNodes = request.FailedDeviceIds.Where(id => !_graph.ContainsNode(id)).ToList();
        var unknownEdges = request.FailedConnectionIds.Where(id => !_graph.ContainsEdge(id)).ToList();
        if (unknownNodes.Count > 0) report.Messages.Add($"Bỏ qua thiết bị không tồn tại: {string.Join(", ", unknownNodes)}.");
        if (unknownEdges.Count > 0) report.Messages.Add($"Bỏ qua kết nối không tồn tại: {string.Join(", ", unknownEdges)}.");

        var nodes = new HashSet<string>(request.FailedDeviceIds.Where(id => _graph.ContainsNode(id)));
        var edges = new HashSet<string>(request.FailedConnectionIds.Where(id => _graph.ContainsEdge(id)));
        report.FailedDeviceIds.UnionWith(nodes);
        report.FailedConnectionIds.UnionWith(edges);

        if (nodes.Count == 0 && edges.Count == 0)
            report.Messages.Add("Chưa chọn nút/kết nối nào để giả lập; kết quả là trạng thái bình thường.");
        if (nodes.Contains(source))
            report.Messages.Add("Nguồn giám sát nằm trong tập lỗi: toàn bộ thiết bị mất đường quan sát từ nguồn này.");

        // Bước 2-4: BFS trước và sau, I = R_normal \ R_after.
        var before = GraphAlgorithms.Bfs(_graph, source);
        var after = GraphAlgorithms.Bfs(_graph, source, nodes, edges);

        foreach (var id in before.Where(n => !after.Contains(n)).OrderBy(n => n, StringComparer.Ordinal))
            report.ImpactedDevices.Add(Info(id, nodes.Contains(id)));

        // Bước 5: thiết bị còn liên thông nhưng đường tối ưu cũ đi qua nút/cạnh lỗi -> Dijkstra tìm đường mới.
        foreach (var id in after.Where(n => n != source).OrderBy(n => n, StringComparer.Ordinal))
        {
            var baseline = GraphAlgorithms.Dijkstra(_graph, source, id);
            if (!baseline.Found || !PathUsesFailed(baseline.Path, nodes, edges)) continue;

            var alt = GraphAlgorithms.Dijkstra(_graph, source, id, nodes, edges);
            if (alt.Found) report.BackupPaths[id] = alt;
        }

        if (report.ImpactedDevices.Count == 0 && (nodes.Count > 0 || edges.Count > 0))
            report.Messages.Add("Không thiết bị nào mất đường đến nguồn: mạng còn đường dự phòng.");

        return report;
    }

    // ------------------------------------------------------------------ Luồng 2
    public FaultAnalysisReport CorrelateRealTimeFailures(
        string sourceDeviceId, IReadOnlyCollection<string> unreachableDeviceIds)
    {
        var source = sourceDeviceId ?? "";
        var report = NewReport(AnalysisMode.RealTimeCorrelation, source);
        if (!CheckSource(report, source)) return report;

        var input = (unreachableDeviceIds ?? Array.Empty<string>()).Distinct().ToList();
        var before = GraphAlgorithms.Bfs(_graph, source);

        var observed = new HashSet<string>(input.Where(id => before.Contains(id) && id != source));
        var ignored = input.Where(id => !before.Contains(id) || id == source).ToList();
        if (ignored.Count > 0)
            report.Messages.Add($"Bỏ qua {ignored.Count} id không nằm trong vùng liên thông của nguồn hoặc là chính nguồn: {string.Join(", ", ignored)}.");

        if (observed.Count == 0)
        {
            report.Messages.Add("Không có thiết bị Unreachable nào để đối chiếu.");
            return report;
        }

        foreach (var id in observed.OrderBy(n => n, StringComparer.Ordinal))
            report.ImpactedDevices.Add(Info(id, false));

        report.SuspectedCauses.AddRange(Rank(source, before, observed));
        if (report.SuspectedCauses.Count == 0)
            report.Messages.Add("Không nút/kết nối nào trong mô hình giải thích được tập thiết bị mất kết nối. Hãy kiểm tra lại topology.");

        return report;
    }

    private List<SuspectCandidate> Rank(string source, HashSet<string> before, HashSet<string> observed)
    {
        var list = new List<SuspectCandidate>();

        foreach (var node in _graph.Nodes)
        {
            if (node == source) continue;
            var predicted = Predict(source, before, new HashSet<string> { node }, new HashSet<string>());
            TryAdd(list, SuspectTargetType.Node, node, NameOf(node), predicted, observed);
        }

        foreach (var edge in _graph.Edges)
        {
            if (!edge.IsActive) continue;
            var predicted = Predict(source, before, new HashSet<string>(), new HashSet<string> { edge.Id });
            TryAdd(list, SuspectTargetType.Edge, edge.Id, EdgeName(edge), predicted, observed);
        }

        return list
            .OrderByDescending(s => s.ConfidenceScore)
            .ThenBy(s => s.Predicted.Count)
            .ThenBy(s => s.TargetType)
            .ThenBy(s => s.TargetId, StringComparer.Ordinal)
            .ToList();
    }

    private List<string> Predict(string source, HashSet<string> before, ISet<string> nodes, ISet<string> edges)
    {
        var after = GraphAlgorithms.Bfs(_graph, source, nodes, edges);
        return before.Where(n => !after.Contains(n)).OrderBy(n => n, StringComparer.Ordinal).ToList();
    }

    private void TryAdd(
        List<SuspectCandidate> list, SuspectTargetType type, string id, string name,
        List<string> predicted, HashSet<string> observed)
    {
        if (predicted.Count == 0) return;                        // lỗi này không làm ai mất đường
        var matched = predicted.Where(observed.Contains).ToList();
        if (matched.Count == 0) return;

        var missed = observed.Where(o => !predicted.Contains(o)).OrderBy(x => x, StringComparer.Ordinal).ToList();
        var extra = predicted.Where(p => !observed.Contains(p)).ToList();
        var score = matched.Count / (double)(predicted.Count + observed.Count - matched.Count);

        var text = $"Nếu '{name}' lỗi, mô hình dự đoán {predicted.Count} thiết bị mất kết nối; " +
                   $"khớp {matched.Count}/{observed.Count} thiết bị thực tế không phản hồi";
        if (extra.Count > 0)
        {
            text += $"; dự đoán thừa {extra.Count} ({Names(extra)})";
            var contradict = extra.Count(e => StatusOf(e) == DeviceStatus.Reachable);
            if (contradict > 0) text += $", trong đó {contradict} thiết bị đang Reachable nên mâu thuẫn với giả thuyết này";
        }
        if (missed.Count > 0) text += $"; chưa giải thích được {missed.Count} ({Names(missed)})";
        text += ". Đây là nghi vấn dựa trên topology, chưa phải kết luận nguyên nhân.";

        list.Add(new SuspectCandidate(id, name, type, score, text, predicted, matched, missed, extra));
    }

    // ------------------------------------------------------------------ Luồng 3
    public FaultAnalysisReport Reconcile(FaultAnalysisReport report, IReadOnlyCollection<string> currentUnreachableDeviceIds)
    {
        if (report.Mode != AnalysisMode.RealTimeCorrelation || report.State == IncidentState.Resolved) return report;
        if (report.ImpactedDevices.Count == 0) return report;

        // "Ổn định" (ví dụ 3 lần Ping liên tiếp) do PingService/AlertService quyết định; ở đây chỉ nhận kết quả cuối.
        var stillDown = report.ImpactedDevices.Any(d => currentUnreachableDeviceIds.Contains(d.DeviceId));
        if (!stillDown)
        {
            report.State = IncidentState.Resolved;
            report.ResolvedAtUtc = Now();
            report.Messages.Add("Tất cả thiết bị trong sự cố đã Reachable trở lại: báo cáo chuyển sang Resolved.");
        }
        return report;
    }

    // ------------------------------------------------------------------ SPOF (Tarjan)
    public SpofReport FindSinglePointsOfFailure()
    {
        var disc = new Dictionary<string, int>();
        var low = new Dictionary<string, int>();
        var articulation = new HashSet<string>();
        var bridges = new List<string>();
        var timer = 0;

        // Đệ quy: độ sâu tối đa = số nút của một thành phần liên thông (mạng cỡ trường là đủ).
        void Visit(string u, string? parentEdge)
        {
            disc[u] = low[u] = ++timer;
            var children = 0;

            foreach (var e in _graph.GetEdges(u))
            {
                if (!e.IsActive || e.Id == parentEdge) continue;
                var v = e.Other(u);

                if (disc.ContainsKey(v))
                {
                    low[u] = Math.Min(low[u], disc[v]);
                }
                else
                {
                    children++;
                    Visit(v, e.Id);
                    low[u] = Math.Min(low[u], low[v]);

                    if (low[v] > disc[u]) bridges.Add(e.Id);
                    if (parentEdge is not null && low[v] >= disc[u]) articulation.Add(u);
                }
            }

            if (parentEdge is null && children > 1) articulation.Add(u);
        }

        foreach (var n in _graph.Nodes)
            if (!disc.ContainsKey(n)) Visit(n, null);

        return new SpofReport(
            Now(),
            articulation.OrderBy(x => x, StringComparer.Ordinal).ToList(),
            bridges.OrderBy(x => x, StringComparer.Ordinal).ToList());
    }

    // ------------------------------------------------------------------ Tiện ích
    private DateTime Now() => DateTime.SpecifyKind(_clock(), DateTimeKind.Utc);

    private FaultAnalysisReport NewReport(AnalysisMode mode, string source) => new()
    {
        ReportId = Guid.NewGuid(),
        AnalyzedAtUtc = Now(),
        Mode = mode,
        SourceDeviceId = source
    };

    private bool CheckSource(FaultAnalysisReport report, string source)
    {
        if (_graph.Nodes.Count == 0)
        {
            report.IsValid = false;
            report.Messages.Add("Đồ thị rỗng: chưa có thiết bị nào để phân tích.");
            return false;
        }
        if (string.IsNullOrWhiteSpace(source) || !_graph.ContainsNode(source))
        {
            report.IsValid = false;
            report.Messages.Add($"Không tìm thấy nguồn giám sát '{source}' trong đồ thị.");
            return false;
        }
        return true;
    }

    private bool PathUsesFailed(IReadOnlyList<string> path, ISet<string> nodes, ISet<string> edges) =>
        path.Any(n => nodes.Contains(n))
        || GraphAlgorithms.PathEdgeIds(_graph, path).Any(e => edges.Contains(e));

    private string NameOf(string id) => _devices.TryGetValue(id, out var d) ? d.Name : id;
    private string Names(IEnumerable<string> ids) => string.Join(", ", ids.Select(NameOf));
    private string EdgeName(Edge e) => $"{NameOf(e.A)} – {NameOf(e.B)}";
    private DeviceStatus StatusOf(string id) => _devices.TryGetValue(id, out var d) ? d.Status : DeviceStatus.Unknown;

    private ImpactedDeviceInfo Info(string id, bool failedTarget) => new(
        id, NameOf(id),
        _locations.GetPath(_devices.TryGetValue(id, out var d) ? d.LocationId : null),
        StatusOf(id), failedTarget);
}