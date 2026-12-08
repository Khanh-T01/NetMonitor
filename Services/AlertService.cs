using NetMonitor.Models;

namespace NetMonitor.Services;

public class AlertService : IAlertService
{
    private readonly AlertThresholdConfig _config;
    private readonly object _syncLock = new();
    private readonly IAlertRepository? _repository;

    // Hàng đợi ưu tiên (Min-Heap): PriorityRank nhỏ hơn ra trước; cùng mức thì Sequence nhỏ hơn ra trước (FIFO)
    private readonly PriorityQueue<AlertQueueItem, (int PriorityRank, long Sequence)> _alertQueue = new();
    private long _sequenceCounter = 0;

    // Bảng băm chống trùng lặp: Key = "DeviceId:Rule", Value = Cảnh báo đang mở
    private readonly Dictionary<string, Alert> _activeAlerts = new();

    // Danh sách lưu lịch sử toàn bộ cảnh báo
    private readonly List<Alert> _alertHistory = new();

    // Bộ nhớ trạng thái cho Rule Engine
    private readonly Dictionary<string, int> _pingFailureCounts = new();
    private readonly Dictionary<string, DateTime> _thresholdStartTimes = new();

    public AlertService(AlertThresholdConfig? config = null, IAlertRepository? repository = null)
    {
        _config = config ?? new AlertThresholdConfig();
        _repository = repository;
    }

    private void EnqueueAlert(AlertQueueItem item)
    {
        int priorityRank = item.Severity == AlertSeverity.Critical ? 0 : 1;
        long sequence = ++_sequenceCounter;

        _alertQueue.Enqueue(item, (priorityRank, sequence));
    }

    public void EvaluatePing(string deviceId, bool isReachable, DateTime timestampUtc)
    {
        if (string.IsNullOrWhiteSpace(deviceId)) return;

        lock (_syncLock)
        {
            string dedupKey = $"{deviceId}:{AlertRules.PingUnreachable}";

            if (!isReachable)
            {
                int failCount = _pingFailureCounts.GetValueOrDefault(deviceId, 0) + 1;
                _pingFailureCounts[deviceId] = failCount;

                if (failCount >= _config.PingConsecutiveFailures)
                {
                    EnqueueAlert(new AlertQueueItem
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
                int previousFailCount = _pingFailureCounts.GetValueOrDefault(deviceId, 0);
                _pingFailureCounts[deviceId] = 0;

                if (previousFailCount >= _config.PingConsecutiveFailures || _activeAlerts.ContainsKey(dedupKey))
                {
                    EnqueueAlert(new AlertQueueItem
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
    }

    public void EvaluateMetrics(string deviceId, double? cpuPercent, double? ramPercent, double? diskPercent, DateTime timestampUtc)
    {
        if (string.IsNullOrWhiteSpace(deviceId)) return;

        lock (_syncLock)
        {
            if (cpuPercent.HasValue)
            {
                EvaluateCpu(deviceId, cpuPercent.Value, timestampUtc);
            }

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
    }

    private void EvaluateCpu(string deviceId, double cpuPercent, DateTime timestampUtc)
    {
        string warnKey = $"{deviceId}:{AlertRules.HighCpu}:WARN";
        string critKey = $"{deviceId}:{AlertRules.HighCpu}:CRIT";
        string dedupKey = $"{deviceId}:{AlertRules.HighCpu}";

        if (cpuPercent >= _config.CpuWarningPercent)
        {
            if (!_thresholdStartTimes.ContainsKey(warnKey))
                _thresholdStartTimes[warnKey] = timestampUtc;

            if (cpuPercent >= _config.CpuCriticalPercent)
            {
                if (!_thresholdStartTimes.ContainsKey(critKey))
                    _thresholdStartTimes[critKey] = timestampUtc;

                double critDuration = (timestampUtc - _thresholdStartTimes[critKey]).TotalSeconds;
                if (critDuration >= _config.CpuSustainedSeconds)
                {
                    EnqueueAlert(new AlertQueueItem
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
                _thresholdStartTimes.Remove(critKey);
            }

            double warnDuration = (timestampUtc - _thresholdStartTimes[warnKey]).TotalSeconds;
            if (warnDuration >= _config.CpuSustainedSeconds)
            {
                EnqueueAlert(new AlertQueueItem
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
            bool hadViolation = _thresholdStartTimes.Remove(warnKey);
            _thresholdStartTimes.Remove(critKey);

            if (hadViolation || _activeAlerts.ContainsKey(dedupKey))
            {
                EnqueueAlert(new AlertQueueItem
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
                EnqueueAlert(new AlertQueueItem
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
                EnqueueAlert(new AlertQueueItem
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
        lock (_syncLock)
        {
            while (_alertQueue.Count > 0)
            {
                var item = _alertQueue.Dequeue();
                string dedupKey = $"{item.DeviceId}:{item.Rule}";

                if (item.IsRecovery)
                {
                    if (_activeAlerts.TryGetValue(dedupKey, out var activeAlert))
                    {
                        activeAlert.State = AlertState.Resolved;
                        activeAlert.LastSeen = item.TimestampUtc;
                        activeAlert.Message = item.Message;
                        _activeAlerts.Remove(dedupKey);
                        _repository?.UpsertAlert(activeAlert);
                    }
                    continue;
                }

                if (_activeAlerts.TryGetValue(dedupKey, out var existingAlert))
                {
                    if (item.TimestampUtc >= existingAlert.LastSeen)
                    {
                        existingAlert.LastSeen = item.TimestampUtc;
                        existingAlert.Message = item.Message;
                    }

                    if (item.Severity > existingAlert.Severity)
                    {
                        existingAlert.Severity = item.Severity;
                    }

                    _repository?.UpsertAlert(existingAlert);
                }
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
                    _repository?.UpsertAlert(newAlert);
                }
            }
        }
    }

    public List<Alert> GetOpenAlerts()
    {
        lock (_syncLock)
        {
            return _activeAlerts.Values.ToList();
        }
    }

    public List<Alert> GetAlertHistory()
    {
        lock (_syncLock)
        {
            return _alertHistory.ToList();
        }
    }
}