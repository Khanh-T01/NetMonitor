namespace NetMonitor.Analysis;

public interface IFaultAnalysisService
{
    /// <summary>Luồng 1: mô phỏng ngắt nút/cạnh (What-if).</summary>
    FaultAnalysisReport SimulateFailure(FaultSimulationRequest request);

    /// <summary>Luồng 2: khoanh vùng nguyên nhân nghi vấn từ tập thiết bị đang Unreachable.</summary>
    FaultAnalysisReport CorrelateRealTimeFailures(string sourceDeviceId, IReadOnlyCollection<string> unreachableDeviceIds);

    /// <summary>(Nâng cao) Đỉnh khớp và cầu bằng Tarjan.</summary>
    SpofReport FindSinglePointsOfFailure();

    /// <summary>Luồng 3: khi các thiết bị trong báo cáo đã Reachable trở lại thì chuyển báo cáo sang Resolved.</summary>
    FaultAnalysisReport Reconcile(FaultAnalysisReport report, IReadOnlyCollection<string> currentUnreachableDeviceIds);
}