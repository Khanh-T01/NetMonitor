using NetMonitor.Algorithms;
using NetMonitor.Core.Models;

namespace NetMonitor.Analysis;

public enum AnalysisMode { Simulation, RealTimeCorrelation }
public enum SuspectTargetType { Node, Edge }
public enum IncidentState { Active, Resolved }

public sealed class FaultSimulationRequest
{
    public string SourceDeviceId { get; init; } = "";
    public HashSet<string> FailedDeviceIds { get; init; } = new();
    public HashSet<string> FailedConnectionIds { get; init; } = new();
}

public sealed record ImpactedDeviceInfo(
    string DeviceId, string DeviceName, string LocationPath,
    DeviceStatus ActualStatus, bool IsFailedTarget);

public sealed record SuspectCandidate(
    string TargetId, string TargetName, SuspectTargetType TargetType,
    double ConfidenceScore, string EvidenceSummary,
    IReadOnlyList<string> Predicted, IReadOnlyList<string> Matched,
    IReadOnlyList<string> Missed, IReadOnlyList<string> Extra);

public sealed class FaultAnalysisReport
{
    public Guid ReportId { get; init; }
    public DateTime AnalyzedAtUtc { get; init; }
    public AnalysisMode Mode { get; init; }
    public string SourceDeviceId { get; init; } = "";

    /// <summary>false khi không thể phân tích (đồ thị rỗng, nguồn không tồn tại...). Khi đó xem Messages.</summary>
    public bool IsValid { get; set; } = true;
    public List<string> Messages { get; } = new();

    public HashSet<string> FailedDeviceIds { get; } = new();
    public HashSet<string> FailedConnectionIds { get; } = new();

    public List<ImpactedDeviceInfo> ImpactedDevices { get; } = new();
    public List<SuspectCandidate> SuspectedCauses { get; } = new();
    public Dictionary<string, PathResult> BackupPaths { get; } = new();

    public IncidentState State { get; set; } = IncidentState.Active;
    public DateTime? ResolvedAtUtc { get; set; }
}

public sealed record SpofReport(
    DateTime AnalyzedAtUtc,
    IReadOnlyList<string> ArticulationPointIds,
    IReadOnlyList<string> BridgeConnectionIds);