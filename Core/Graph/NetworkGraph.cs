namespace NetMonitor.Core.Graph;

/// <summary>
/// Đồ thị vô hướng, biểu diễn bằng danh sách kề: Dictionary&lt;nodeId, List&lt;Edge&gt;&gt;.
/// Mỗi cạnh nằm trong danh sách của cả hai đầu mút.
/// </summary>
public sealed class NetworkGraph
{
    private readonly Dictionary<string, List<Edge>> _adj = new();
    private readonly Dictionary<string, Edge> _edges = new();

    public IReadOnlyCollection<string> Nodes => _adj.Keys;
    public IReadOnlyCollection<Edge> Edges => _edges.Values;

    public bool ContainsNode(string id) => _adj.ContainsKey(id);

    public bool ContainsEdge(string id) => _edges.ContainsKey(id);

    public Edge? GetEdge(string id) => _edges.TryGetValue(id, out var e) ? e : null;

    public void AddNode(string id)
    {
        if (string.IsNullOrWhiteSpace(id)) throw new ArgumentException("Id nút không hợp lệ.", nameof(id));
        if (!_adj.ContainsKey(id)) _adj[id] = new List<Edge>();
    }

    public Edge AddEdge(string a, string b, double weight = 1, string? id = null)
    {
        if (!_adj.ContainsKey(a)) throw new ArgumentException($"Nút '{a}' chưa tồn tại.", nameof(a));
        if (!_adj.ContainsKey(b)) throw new ArgumentException($"Nút '{b}' chưa tồn tại.", nameof(b));
        if (a == b) throw new ArgumentException("Không cho phép cạnh tự nối.");
        if (double.IsNaN(weight) || double.IsInfinity(weight) || weight < 0)
            throw new ArgumentOutOfRangeException(nameof(weight), "Trọng số phải là số hữu hạn và >= 0.");

        id ??= Edge.MakeId(a, b);
        if (_edges.ContainsKey(id)) throw new InvalidOperationException($"Cạnh '{id}' đã tồn tại.");

        var edge = new Edge(id, a, b, weight);
        _edges[id] = edge;
        _adj[a].Add(edge);
        _adj[b].Add(edge);
        return edge;
    }

    public IReadOnlyList<Edge> GetEdges(string nodeId) =>
        _adj.TryGetValue(nodeId, out var list) ? list : throw new ArgumentException($"Không tìm thấy nút '{nodeId}'.");

    public bool SetEdgeActive(string edgeId, bool active)
    {
        if (!_edges.TryGetValue(edgeId, out var e)) return false;
        e.IsActive = active;
        return true;
    }

    public bool RemoveEdge(string edgeId)
    {
        if (!_edges.Remove(edgeId, out var e)) return false;
        _adj[e.A].Remove(e);
        _adj[e.B].Remove(e);
        return true;
    }

    public bool RemoveNode(string id)
    {
        if (!_adj.TryGetValue(id, out var list)) return false;
        foreach (var e in list.ToList()) RemoveEdge(e.Id);
        _adj.Remove(id);
        return true;
    }
}