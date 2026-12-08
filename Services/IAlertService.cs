using NetMonitor.Models;

namespace NetMonitor.Services;

public interface IAlertService
{
    // Đánh giá kết quả Ping của 1 thiết bị (true = phản hồi tốt, false = lỗi)
    void EvaluatePing(string deviceId, bool isReachable, DateTime timestampUtc);

    // Đánh giá mẫu hiệu năng CPU/RAM/Disk (giá trị thiếu truyền vào là null)
    void EvaluateMetrics(string deviceId, double? cpuPercent, double? ramPercent, double? diskPercent, DateTime timestampUtc);

    // Rút toàn bộ sự kiện đang chờ trong Queue ra xử lý (chống trùng, nâng mức, đóng cảnh báo)
    void ProcessPendingAlerts();

    // Lấy danh sách cảnh báo đang mở (hiển thị trang Overview)
    List<Alert> GetOpenAlerts();

    // Lấy toàn bộ lịch sử cảnh báo (cả Open và Resolved)
    List<Alert> GetAlertHistory();
}