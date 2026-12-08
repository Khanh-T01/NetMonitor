using NetMonitor.Core.DataStructures;
using NetMonitor.Core.Graph;

namespace NetMonitor.Algorithms;

public sealed record PathResult(bool Found, double Cost, IReadOnlyList<string> Path);

/// <summary>
/// BFS / DFS / Dijkstra trên NetworkGraph. Mọi hàm đều bỏ qua cạnh không hoạt động
/// và cho phép "loại tạm" một số nút/cạnh để mô phỏng sự cố mà không sửa đồ thị gốc.
/// </summary>
public static class GraphAlgorithms
{
    private static bool IsUsable(Edge e, ISet<string>? badNodes, ISet<string>? badEdges) =>
        e.IsActive
        && badEdges?.Contains(e.Id) != true
        && badNodes?.Contains(e.A) != true
        && badNodes?.Contains(e.B) != true;

    private static void Require(NetworkGraph g, string node)
    {
        if (!g.ContainsNode(node))
            throw new ArgumentException($"Không tìm thấy nút '{node}'.");
    }

    /// <summary>Tập nút đến được từ source. O(V+E).</summary>
    public static HashSet<string> Bfs(
        NetworkGraph g, string source,
        ISet<string>? excludedNodes = null, ISet<string>? excludedEdges = null,
        IList<string>? visitOrder = null)
    {
        Require(g, source);
        var visited = new HashSet<string>();
        if (excludedNodes?.Contains(source) == true) return visited;

        var queue = new SimpleQueue<string>();
        visited.Add(source);
        queue.Enqueue(source);

        while (!queue.IsEmpty)
        {
            var u = queue.Dequeue();
            visitOrder?.Add(u);
            foreach (var e in g.GetEdges(u))
            {
                if (!IsUsable(e, excludedNodes, excludedEdges)) continue;
                var v = e.Other(u);
                if (visited.Add(v)) queue.Enqueue(v);
            }
        }
        return visited;
    }

    /// <summary>Thứ tự duyệt DFS (dùng Stack, không đệ quy nên không tràn stack). O(V+E).</summary>
    public static List<string> Dfs(
        NetworkGraph g, string source,
        ISet<string>? excludedNodes = null, ISet<string>? excludedEdges = null)
    {
        Require(g, source);
        var order = new List<string>();
        if (excludedNodes?.Contains(source) == true) return order;

        var visited = new HashSet<string>();
        var stack = new SimpleStack<string>();
        stack.Push(source);

        while (!stack.IsEmpty)
        {
            var u = stack.Pop();
            if (!visited.Add(u)) continue;
            order.Add(u);
            foreach (var e in g.GetEdges(u))
            {
                if (!IsUsable(e, excludedNodes, excludedEdges)) continue;
                var v = e.Other(u);
                if (!visited.Contains(v)) stack.Push(v);
            }
        }
        return order;
    }

    /// <summary>Đường đi chi phí thấp nhất (Dijkstra, trọng số >= 0). O((V+E) log E).</summary>
    public static PathResult Dijkstra(
        NetworkGraph g, string source, string target,
        ISet<string>? excludedNodes = null, ISet<string>? excludedEdges = null)
    {
        Require(g, source);
        Require(g, target);
        var notFound = new PathResult(false, double.PositiveInfinity, Array.Empty<string>());
        if (excludedNodes?.Contains(source) == true || excludedNodes?.Contains(target) == true)
            return notFound;

        var dist = new Dictionary<string, double> { [source] = 0 };
        var prev = new Dictionary<string, string>();
        var done = new HashSet<string>();
        var pq = new PriorityQueue<string, double>();
        pq.Enqueue(source, 0);

        while (pq.TryDequeue(out var u, out var d))
        {
            if (!done.Add(u)) continue;      // bản ghi cũ (lazy deletion)
            if (u == target) break;

            foreach (var e in g.GetEdges(u))
            {
                if (!IsUsable(e, excludedNodes, excludedEdges)) continue;
                var v = e.Other(u);
                if (done.Contains(v)) continue;
                var nd = d + e.Weight;
                if (!dist.TryGetValue(v, out var old) || nd < old)
                {
                    dist[v] = nd;
                    prev[v] = u;
                    pq.Enqueue(v, nd);
                }
            }
        }

        if (!done.Contains(target)) return notFound;

        // Truy vết ngược bằng Stack để ra thứ tự source -> target.
        var stack = new SimpleStack<string>();
        for (var cur = target; ; cur = prev[cur])
        {
            stack.Push(cur);
            if (cur == source) break;
        }
        var path = new List<string>(stack.Count);
        while (!stack.IsEmpty) path.Add(stack.Pop());

        return new PathResult(true, dist[target], path);
    }

    /// <summary>Các tầng BFS từ source (tầng 0 = source), giữ thứ tự khám phá. Dùng để bố trí sơ đồ.</summary>
    public static List<List<string>> BfsLevels(NetworkGraph g, string source)
    {
        Require(g, source);
        var levels = new List<List<string>>();
        var depth = new Dictionary<string, int> { [source] = 0 };
        var queue = new SimpleQueue<string>();
        queue.Enqueue(source);

        while (!queue.IsEmpty)
        {
            var u = queue.Dequeue();
            var d = depth[u];
            while (levels.Count <= d) levels.Add(new List<string>());
            levels[d].Add(u);

            foreach (var e in g.GetEdges(u))
            {
                if (!e.IsActive) continue;
                var v = e.Other(u);
                if (depth.ContainsKey(v)) continue;
                depth[v] = d + 1;
                queue.Enqueue(v);
            }
        }
        return levels;
    }

    /// <summary>Id các cạnh dọc theo một đường đi (chọn cạnh hoạt động rẻ nhất giữa hai nút liên tiếp).</summary>
    public static List<string> PathEdgeIds(NetworkGraph g, IReadOnlyList<string> path, ISet<string>? excludedEdges = null)
    {
        var ids = new List<string>();
        for (var i = 0; i + 1 < path.Count; i++)
        {
            var a = path[i];
            var b = path[i + 1];
            Edge? best = null;
            foreach (var e in g.GetEdges(a))
            {
                if (!e.IsActive || e.Other(a) != b || excludedEdges?.Contains(e.Id) == true) continue;
                if (best is null || e.Weight < best.Weight) best = e;
            }
            if (best is not null) ids.Add(best.Id);
        }
        return ids;
    }
}