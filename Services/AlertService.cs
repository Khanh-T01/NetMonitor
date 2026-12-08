using NetMonitor.Models;

namespace NetMonitor.Services;

public class AlertService : IAlertService
{
    private readonly AlertThresholdConfig _config;

    // Hàng đợi FIFO chứa các sự kiện chờ xử lý
    private readonly Queue<AlertQueueItem> _alertQueue = new();

    // Bảng băm chống trùng lặp: Key = "DeviceId:Rule", Value = Cảnh báo đang mở
    private readonly Dictionary<string, Alert> _activeAlerts = new();

    // Danh sách lưu lịch sử toàn bộ cảnh báo (sẽ đồng bộ với SQLite ở bước tích hợp)
    private readonly List<Alert> _alertHistory = new();

    public AlertService(AlertThresholdConfig? config = null)
    {
        _config = config ?? new AlertThresholdConfig();
    }

    public void EvaluatePing(string deviceId, bool isReachable, DateTime timestampUtc)
    {
        // Sẽ cài đặt ở Công việc 2 (Rule Engine)
        throw new NotImplementedException();
    }

    public void EvaluateMetrics(string deviceId, double? cpuPercent, double? ramPercent, double? diskPercent, DateTime timestampUtc)
    {
        // Sẽ cài đặt ở Công việc 2 (Rule Engine)
        throw new NotImplementedException();
    }

    public void ProcessPendingAlerts()
    {
        // Sẽ cài đặt ở Công việc 3 (Xử lý Queue và chống trùng bằng Dictionary)
        throw new NotImplementedException();
    }

    public List<Alert> GetOpenAlerts()
    {
        return _activeAlerts.Values.ToList();
    }

    public List<Alert> GetAlertHistory()
    {
        return _alertHistory;
    }
}