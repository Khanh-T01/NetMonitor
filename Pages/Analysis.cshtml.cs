using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using NetMonitor.Algorithms;
using NetMonitor.Analysis;
using NetMonitor.Core.Graph;
using NetMonitor.Core.Models;

namespace NetMonitor.Pages;

public class AnalysisModel : PageModel
{
    public const int SvgWidth = 760;

    private readonly Dictionary<string, Device> _devices;
    private readonly Dictionary<string, (int X, int Y)> _pos = new();

    public AnalysisModel()
    {
        Snapshot = SampleTopology.CreateDashboard();
        _devices = Snapshot.Devices.ToDictionary(d => d.Id);
    }

    public NetworkSnapshot Snapshot { get; }

    // ---- Đầu vào (GET) ----
    [BindProperty(SupportsGet = true)] public string Source { get; set; } = SampleTopology.DashboardSourceId;
    [BindProperty(SupportsGet = true)] public string Mode { get; set; } = "live";        // "sim" | "live"
    [BindProperty(SupportsGet = true)] public List<string> FailedNodes { get; set; } = new();
    [BindProperty(SupportsGet = true)] public List<string> FailedEdges { get; set; } = new();
    [BindProperty(SupportsGet = true)] public List<string> Observed { get; set; } = new();  // ghi đè Unreachable thật (để thử kịch bản)

    // ---- Kết quả ----
    public FaultAnalysisReport? SimReport { get; private set; }
    public FaultAnalysisReport? LiveReport { get; private set; }
    public FaultAnalysisReport? ViewReport { get; private set; }
    public SpofReport Spof { get; private set; } = new(DateTime.UtcNow, Array.Empty<string>(), Array.Empty<string>());
    public bool UsedManualObserved { get; private set; }

    // ---- Tô màu sơ đồ ----
    public HashSet<string> RedNodes { get; } = new();
    public HashSet<string> OrangeNodes { get; } = new();
    public HashSet<string> RedEdges { get; } = new();
    public HashSet<string> GreenEdges { get; } = new();
    public int SvgHeight { get; private set; } = 260;

    public void OnGet()
    {
        if (string.IsNullOrWhiteSpace(Source)) Source = SampleTopology.DashboardSourceId;

        var service = new FaultAnalysisService(Snapshot.Graph, Snapshot.Devices, Snapshot.Locations);
        Spof = service.FindSinglePointsOfFailure();

        if (Mode == "sim" && (FailedNodes.Count > 0 || FailedEdges.Count > 0))
        {
            SimReport = service.SimulateFailure(new FaultSimulationRequest
            {
                SourceDeviceId = Source,
                FailedDeviceIds = new HashSet<string>(FailedNodes),
                FailedConnectionIds = new HashSet<string>(FailedEdges)
            });
        }

        // Luồng 2, bước 1: U_actual lấy từ trạng thái thiết bị (Unreachable); có thể ghi đè để thử kịch bản.
        UsedManualObserved = Observed.Count > 0;
        var unreachable = UsedManualObserved
            ? Observed
            : Snapshot.Devices.Where(d => d.Status == DeviceStatus.Unreachable).Select(d => d.Id).ToList();
        if (unreachable.Count > 0)
            LiveReport = service.CorrelateRealTimeFailures(Source, unreachable);

        BuildView();
        BuildLayout();
    }

    public IReadOnlyList<FaultAnalysisReport> Reports()
    {
        var list = new List<FaultAnalysisReport>();
        if (SimReport is not null) list.Add(SimReport);
        if (LiveReport is not null) list.Add(LiveReport);
        return list;
    }

    private void BuildView()
    {
        var r = SimReport ?? LiveReport;
        ViewReport = r;
        if (r is null) return;

        if (r.Mode == AnalysisMode.Simulation)
        {
            RedNodes.UnionWith(r.FailedDeviceIds);
            RedEdges.UnionWith(r.FailedConnectionIds);
            foreach (var path in r.BackupPaths.Values)
                GreenEdges.UnionWith(GraphAlgorithms.PathEdgeIds(Snapshot.Graph, path.Path, r.FailedConnectionIds));
        }
        else if (r.SuspectedCauses.Count > 0)
        {
            var top = r.SuspectedCauses[0].ConfidenceScore;
            foreach (var s in r.SuspectedCauses.Where(s => s.ConfidenceScore >= top - 1e-9))
            {
                if (s.TargetType == SuspectTargetType.Node) RedNodes.Add(s.TargetId);
                else RedEdges.Add(s.TargetId);
            }
        }

        foreach (var d in r.ImpactedDevices) OrangeNodes.Add(d.DeviceId);
    }

    private void BuildLayout()
    {
        var g = Snapshot.Graph;
        var levels = g.ContainsNode(Source) ? GraphAlgorithms.BfsLevels(g, Source) : new List<List<string>>();
        var placed = new HashSet<string>(levels.SelectMany(l => l));
        var orphans = g.Nodes.Where(n => !placed.Contains(n)).OrderBy(n => n, StringComparer.Ordinal).ToList();
        if (orphans.Count > 0) levels.Add(orphans);

        for (var r = 0; r < levels.Count; r++)
            for (var i = 0; i < levels[r].Count; i++)
                _pos[levels[r][i]] = ((int)Math.Round(SvgWidth * (i + 1.0) / (levels[r].Count + 1)), 60 + r * 130);

        SvgHeight = Math.Max(240, 60 + Math.Max(levels.Count - 1, 0) * 130 + 90);
    }

    // ---- Tiện ích cho view ----
    public int X(string id) => _pos.TryGetValue(id, out var p) ? p.X : 0;
    public int Y(string id) => _pos.TryGetValue(id, out var p) ? p.Y : 0;
    public bool HasPos(string id) => _pos.ContainsKey(id);

    /// <summary>
    /// Nhãn SVG dựng bằng chuỗi: thẻ &lt;text&gt; của SVG bị Razor hiểu nhầm là thẻ giả &lt;text&gt; khi nằm trong khối code.
    /// </summary>
    public string LabelSvg(string id) =>
        $"<text class=\"ad-label\" x=\"{X(id)}\" y=\"{Y(id) + 48}\">{System.Net.WebUtility.HtmlEncode(NameOf(id))}</text>";

    public string NameOf(string id) => _devices.TryGetValue(id, out var d) ? d.Name : id;
    public DeviceStatus StatusOf(string id) => _devices.TryGetValue(id, out var d) ? d.Status : DeviceStatus.Unknown;

    public string EdgeLabel(string edgeId)
    {
        var e = Snapshot.Graph.GetEdge(edgeId);
        return e is null ? edgeId : $"{NameOf(e.A)} – {NameOf(e.B)}";
    }

    public string NodeCss(string id)
    {
        var css = "ad-node";
        if (RedNodes.Contains(id)) css += " fail";
        else if (OrangeNodes.Contains(id)) css += " impact";
        else if (StatusOf(id) == DeviceStatus.Unreachable) css += " down";
        if (id == Source) css += " source";
        return css;
    }

    public string EdgeCss(Edge e)
    {
        var css = "ad-edge";
        if (!e.IsActive) css += " off";
        else if (RedEdges.Contains(e.Id)) css += " fail";
        else if (GreenEdges.Contains(e.Id)) css += " backup";
        return css;
    }

    public static string StatusText(DeviceStatus s) => s switch
    {
        DeviceStatus.Reachable => "Online",
        DeviceStatus.Unreachable => "Offline",
        _ => "Chưa rõ"
    };

    public static string StatusCss(DeviceStatus s) => s switch
    {
        DeviceStatus.Reachable => "ok",
        DeviceStatus.Unreachable => "bad",
        _ => "muted"
    };
}