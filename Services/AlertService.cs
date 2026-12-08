using NetMonitor.Models;

namespace NetMonitor.Services;

public class AlertService : IAlertService
{
    private readonly AlertThresholdConfig _config;

    // Hàng đợi FIFO chứa các sự kiện chờ xử lý
    private readonly Queue<AlertQueueItem> _alertQueue = new();

    // Bảng băm chống trùng lặp: Key = "DeviceId:Rule", Value = Cảnh báo đang mở
    private readonly Dictionary<string, Alert> _activeAlerts = new();

    // Danh sách lưu lịch sử toàn bộ cảnh báo
    private readonly List<Alert> _alertHistory = new();

    // --- BỘ NHỚ TRẠNG THÁI CHO RULE ENGINE (CÔNG VIỆC 2) ---
    // Lưu số lần Ping lỗi liên tiếp theo DeviceId
    private readonly Dictionary<string, int> _pingFailureCounts = new();

    // Lưu mốc thời gian bắt đầu vượt ngưỡng: Key = "DeviceId:Rule:Level"
    private readonly Dictionary<string, DateTime> _thresholdStartTimes = new();

    public AlertService(AlertThresholdConfig? config = null)
    {
        _config = config ?? new AlertThresholdConfig();
    }

    public void EvaluatePing(string deviceId, bool isReachable, DateTime timestampUtc)
    {
        if (string.IsNullOrWhiteSpace(deviceId)) return;

        string dedupKey = $"{deviceId}:{AlertRules.PingUnreachable}";

        if (!isReachable)
        {
            // Tăng số lần lỗi liên tiếp
            int failCount = _pingFailureCounts.GetValueOrDefault(deviceId, 0) + 1;
            _pingFailureCounts[deviceId] = failCount;

            if (failCount >= _config.PingConsecutiveFailures)
            {
                _alertQueue.Enqueue(new AlertQueueItem
                {
                    DeviceId = deviceId,
                    Rule = AlertRules.PingUnreachable,
                    Severity = AlertSeverity.Warning,
                    TimestampUtc = timestampUtc,
                    IsRecovery = false,
                    Message = $"Thiết bị {deviceId} không phản hồi Ping {failCount} lần liên tiếp. Cần xem xét dữ liệu bổ sung trước khi kết luận lỗi phần cứng."
                });
            }
        }
        else
        {
            // Ping thành công -> reset bộ đếm lỗi
            int previousFailCount = _pingFailureCounts.GetValueOrDefault(deviceId, 0);
            _pingFailureCounts[deviceId] = 0;

            // Chỉ đẩy sự kiện phục hồi nếu trước đó đã chạm ngưỡng lỗi hoặc đang có cảnh báo mở
            if (previousFailCount >= _config.PingConsecutiveFailures || _activeAlerts.ContainsKey(dedupKey))
            {
                _alertQueue.Enqueue(new AlertQueueItem
                {
                    DeviceId = deviceId,
                    Rule = AlertRules.PingUnreachable,
                    Severity = AlertSeverity.Warning,
                    TimestampUtc = timestampUtc,
                    IsRecovery = true,
                    Message = $"Thiết bị {deviceId} đã phản hồi Ping trở lại bình thường."
                });
            }
        }
    }

    public void EvaluateMetrics(string deviceId, double? cpuPercent, double? ramPercent, double? diskPercent, DateTime timestampUtc)
    {
        if (string.IsNullOrWhiteSpace(deviceId)) return;

        // 1. Đánh giá CPU (có 2 mức: Warning >= 80% và Critical >= 95%)
        if (cpuPercent.HasValue)
        {
            EvaluateCpu(deviceId, cpuPercent.Value, timestampUtc);
        }

        // 2. Đánh giá RAM (>= 90% duy trì theo cấu hình)
        if (ramPercent.HasValue)
        {
            EvaluateSingleThresholdResource(
                deviceId,
                AlertRules.HighRam,
                "RAM",
                ramPercent.Value,
                _config.RamWarningPercent,
                _config.ResourceSustainedSeconds,
                timestampUtc);
        }

        // 3. Đánh giá Disk (>= 95% duy trì theo cấu hình)
        if (diskPercent.HasValue)
        {
            EvaluateSingleThresholdResource(
                deviceId,
                AlertRules.HighDisk,
                "Disk",
                diskPercent.Value,
                _config.DiskWarningPercent,
                _config.ResourceSustainedSeconds,
                timestampUtc);
        }
    }

    private void EvaluateCpu(string deviceId, double cpuPercent, DateTime timestampUtc)
    {
        string warnKey = $"{deviceId}:{AlertRules.HighCpu}:WARN";
        string critKey = $"{deviceId}:{AlertRules.HighCpu}:CRIT";
        string dedupKey = $"{deviceId}:{AlertRules.HighCpu}";

        if (cpuPercent >= _config.CpuWarningPercent)
        {
            // Bắt đầu đếm thời gian duy trì mức Warning
            if (!_thresholdStartTimes.ContainsKey(warnKey))
                _thresholdStartTimes[warnKey] = timestampUtc;

            // Nếu vượt mức Critical (>= 95%), đếm thêm thời gian duy trì mức Critical
            if (cpuPercent >= _config.CpuCriticalPercent)
            {
                if (!_thresholdStartTimes.ContainsKey(critKey))
                    _thresholdStartTimes[critKey] = timestampUtc;

                double critDuration = (timestampUtc - _thresholdStartTimes[critKey]).TotalSeconds;
                if (critDuration >= _config.CpuSustainedSeconds)
                {
                    _alertQueue.Enqueue(new AlertQueueItem
                    {
                        DeviceId = deviceId,
                        Rule = AlertRules.HighCpu,
                        Severity = AlertSeverity.Critical,
                        TimestampUtc = timestampUtc,
                        IsRecovery = false,
                        Message = $"CPU thiết bị {deviceId} đạt {cpuPercent:F1}% (>= {_config.CpuCriticalPercent}%) kéo dài {critDuration:F0} giây."
                    });
                    return;
                }
            }
            else
            {
                // Nếu CPU hạ xuống dưới 95% (nhưng vẫn >= 80%) thì xóa mốc đếm Critical
                _thresholdStartTimes.Remove(critKey);
            }

            // Kiểm tra thời gian duy trì mức Warning
            double warnDuration = (timestampUtc - _thresholdStartTimes[warnKey]).TotalSeconds;
            if (warnDuration >= _config.CpuSustainedSeconds)
            {
                _alertQueue.Enqueue(new AlertQueueItem
                {
                    DeviceId = deviceId,
                    Rule = AlertRules.HighCpu,
                    Severity = AlertSeverity.Warning,
                    TimestampUtc = timestampUtc,
                    IsRecovery = false,
                    Message = $"CPU thiết bị {deviceId} đạt {cpuPercent:F1}% (>= {_config.CpuWarningPercent}%) trong {warnDuration:F0} giây."
                });
            }
        }
        else
        {
            // CPU trở về mức an toàn (< 80%)
            bool hadViolation = _thresholdStartTimes.Remove(warnKey);
            _thresholdStartTimes.Remove(critKey);

            if (hadViolation || _activeAlerts.ContainsKey(dedupKey))
            {
                _alertQueue.Enqueue(new AlertQueueItem
                {
                    DeviceId = deviceId,
                    Rule = AlertRules.HighCpu,
                    Severity = AlertSeverity.Warning,
                    TimestampUtc = timestampUtc,
                    IsRecovery = true,
                    Message = $"CPU thiết bị {deviceId} đã phục hồi ổn định ({cpuPercent:F1}%)."
                });
            }
        }
    }

    private void EvaluateSingleThresholdResource(
        string deviceId,
        string rule,
        string resourceName,
        double currentValue,
        double threshold,
        int sustainedSeconds,
        DateTime timestampUtc)
    {
        string trackKey = $"{deviceId}:{rule}:WARN";
        string dedupKey = $"{deviceId}:{rule}";

        if (currentValue >= threshold)
        {
            if (!_thresholdStartTimes.ContainsKey(trackKey))
                _thresholdStartTimes[trackKey] = timestampUtc;

            double duration = (timestampUtc - _thresholdStartTimes[trackKey]).TotalSeconds;
            if (duration >= sustainedSeconds)
            {
                _alertQueue.Enqueue(new AlertQueueItem
                {
                    DeviceId = deviceId,
                    Rule = rule,
                    Severity = AlertSeverity.Warning,
                    TimestampUtc = timestampUtc,
                    IsRecovery = false,
                    Message = $"{resourceName} thiết bị {deviceId} đạt {currentValue:F1}% (>= {threshold}%) trong {duration:F0} giây."
                });
            }
        }
        else
        {
            bool hadViolation = _thresholdStartTimes.Remove(trackKey);

            if (hadViolation || _activeAlerts.ContainsKey(dedupKey))
            {
                _alertQueue.Enqueue(new AlertQueueItem
                {
                    DeviceId = deviceId,
                    Rule = rule,
                    Severity = AlertSeverity.Warning,
                    TimestampUtc = timestampUtc,
                    IsRecovery = true,
                    Message = $"{resourceName} thiết bị {deviceId} đã phục hồi ổn định ({currentValue:F1}%)."
                });
            }
        }
    }

    public void ProcessPendingAlerts()
    {
        // Duyệt tuần tự theo nguyên tắc FIFO; nếu hàng đợi rỗng vòng lặp tự kết thúc an toàn
        while (_alertQueue.Count > 0)
        {
            var item = _alertQueue.Dequeue();
            string dedupKey = $"{item.DeviceId}:{item.Rule}";

            // Trường hợp 1: Sự kiện phục hồi -> Đóng cảnh báo đang mở
            if (item.IsRecovery)
            {
                if (_activeAlerts.TryGetValue(dedupKey, out var activeAlert))
                {
                    activeAlert.State = AlertState.Resolved;
                    activeAlert.LastSeen = item.TimestampUtc;
                    activeAlert.Message = item.Message;

                    // Xóa khỏi bảng cảnh báo đang mở (vẫn giữ nguyên trong _alertHistory)
                    _activeAlerts.Remove(dedupKey);
                }
                continue;
            }

            // Trường hợp 2: Cảnh báo cho (DeviceId + Rule) này đã mở -> Chống trùng lặp
            if (_activeAlerts.TryGetValue(dedupKey, out var existingAlert))
            {
                existingAlert.LastSeen = item.TimestampUtc;
                existingAlert.Message = item.Message;

                // Tăng mức độ cảnh báo nếu tình trạng nghiêm trọng hơn (Warning -> Critical)
                if (item.Severity > existingAlert.Severity)
                {
                    existingAlert.Severity = item.Severity;
                }
            }
            // Trường hợp 3: Lỗi mới hoàn toàn -> Sinh đúng 1 bản ghi cảnh báo
            else
            {
                var newAlert = new Alert
                {
                    DeviceId = item.DeviceId,
                    Rule = item.Rule,
                    Severity = item.Severity,
                    FirstSeen = item.TimestampUtc,
                    LastSeen = item.TimestampUtc,
                    State = AlertState.Open,
                    Message = item.Message
                };

                _activeAlerts[dedupKey] = newAlert;
                _alertHistory.Add(newAlert);
            }
        }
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