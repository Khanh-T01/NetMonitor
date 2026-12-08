using NetMonitor.Models;

namespace NetMonitor.Services;

/// <summary>
/// Đầu nối lưu trữ xuống SQLite (TV5 sẽ cài đặt class kế thừa interface này)
/// </summary>
public interface IAlertRepository
{
    void UpsertAlert(Alert alert);
}