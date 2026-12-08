namespace NetMonitor.Models;

/// <summary>
/// Mức độ nghiêm trọng của cảnh báo (số càng lớn càng ưu tiên xử lý trước)
/// </summary>
public enum AlertSeverity
{
    Warning = 1,
    Critical = 2
}

/// <summary>
/// Trạng thái vòng đời của một cảnh báo
/// </summary>
public enum AlertState
{
    Open,
    Resolved
}

/// <summary>
/// Hằng số tên các quy tắc cảnh báo để dùng thống nhất và tạo khóa chống trùng
/// </summary>
public static class AlertRules
{
    public const string PingUnreachable = "PING_UNREACHABLE";
    public const string HighCpu = "HIGH_CPU";
    public const string HighRam = "HIGH_RAM";
    public const string HighDisk = "HIGH_DISK";
}

/// <summary>
/// Model cảnh báo chính theo hợp đồng dữ liệu chung của nhóm
/// </summary>
public class Alert
{
    public string Id { get; set; } = Guid.NewGuid().ToString();
    public string DeviceId { get; set; } = string.Empty; // Dùng DeviceId làm khóa, không dùng IP
    public string Rule { get; set; } = string.Empty;     // Giá trị từ AlertRules
    public AlertSeverity Severity { get; set; } = AlertSeverity.Warning;
    public DateTime FirstSeen { get; set; } = DateTime.UtcNow;
    public DateTime LastSeen { get; set; } = DateTime.UtcNow;
    public AlertState State { get; set; } = AlertState.Open;
    public string Message { get; set; } = string.Empty;

    /// <summary>
    /// Khóa ghép dùng cho Dictionary chống cảnh báo trùng lặp (DeviceId + Rule)
    /// </summary>
    public string DedupKey => $"{DeviceId}:{Rule}";
}

/// <summary>
/// Bộ cấu hình ngưỡng và thời gian duy trì cho hệ thống cảnh báo
/// </summary>
public class AlertThresholdConfig
{
    // Quy tắc Ping: 3 lần liên tiếp không phản hồi -> Warning
    public int PingConsecutiveFailures { get; set; } = 3;

    // Quy tắc CPU: >= 80% trong 60s -> Warning; >= 95% kéo dài -> Critical
    public double CpuWarningPercent { get; set; } = 80.0;
    public double CpuCriticalPercent { get; set; } = 95.0;
    public int CpuSustainedSeconds { get; set; } = 60;

    // Quy tắc RAM và Disk: cấu hình ngưỡng % và thời gian duy trì
    public double RamWarningPercent { get; set; } = 90.0;
    public double DiskWarningPercent { get; set; } = 95.0;
    public int ResourceSustainedSeconds { get; set; } = 60;
}

/// <summary>
/// Gói sự kiện trung gian được đẩy vào Queue trước khi AlertService xử lý
/// </summary>
public class AlertQueueItem
{
    public string DeviceId { get; set; } = string.Empty;
    public string Rule { get; set; } = string.Empty;
    public AlertSeverity Severity { get; set; } = AlertSeverity.Warning;
    public DateTime TimestampUtc { get; set; } = DateTime.UtcNow;
    public string Message { get; set; } = string.Empty;
    public bool IsRecovery { get; set; } = false; // true nếu thiết bị đã phục hồi ổn định
}