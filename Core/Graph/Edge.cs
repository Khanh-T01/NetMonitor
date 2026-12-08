namespace NetMonitor.Core.Graph;

/// <summary>Liên kết vô hướng giữa hai thiết bị (đỉnh), có trọng số không âm.</summary>
public sealed class Edge
{
    public string Id { get; }
    public string A { get; }
    public string B { get; }
    public double Weight { get; set; }
    public bool IsActive { get; set; } = true;

    public Edge(string id, string a, string b, double weight)
    {
        Id = id; A = a; B = b; Weight = weight;
    }

    /// <summary>Trả về đầu mút còn lại của cạnh.</summary>
    public string Other(string node) => node == A ? B : A;

    /// <summary>Id mặc định không phụ thuộc thứ tự: MakeId("B","A") == MakeId("A","B").</summary>
    public static string MakeId(string a, string b) =>
        string.CompareOrdinal(a, b) <= 0 ? $"{a}-{b}" : $"{b}-{a}";
}