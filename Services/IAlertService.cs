using NetMonitor.Models;

namespace NetMonitor.Services;

public interface IAlertService
{
    void EvaluatePing(string deviceId, bool isReachable, DateTime timestampUtc);
    void EvaluateMetrics(string deviceId, double? cpuPercent, double? ramPercent, double? diskPercent, DateTime timestampUtc);
    void ProcessPendingAlerts();
    List<Alert> GetOpenAlerts();
    List<Alert> GetAlertHistory();
}