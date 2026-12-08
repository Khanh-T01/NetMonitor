using Microsoft.Data.SqlClient;
using System.ComponentModel.DataAnnotations;
using System.Net;
using Microsoft.AspNetCore.Mvc;
using NetMonitor.Models;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using NetMonitor.Data;

namespace NetMonitor.Pages;

public class IndexModel(NetMonitorDbContext db) : PageModel
{
    private static readonly (int X, int Y)[] DefaultPositions =
    [
        (270, 35), (140, 125), (400, 125), (65, 225),
        (205, 225), (335, 225), (475, 225)
    ];

    public record Node(int Id, string Name, string Type, bool IsOnline, int X, int Y);
    public record Link(Node From, Node To, bool IsActive);

    public sealed class ConnectionRow
    {
        public int FromDeviceId { get; set; }
        public int ToDeviceId { get; set; }
        public bool IsActive { get; set; }
    }

    public List<Node> Nodes { get; private set; } = [];
    public List<Link> Links { get; private set; } = [];
    public int TotalDevices => Nodes.Count;
    public int OnlineDevices => Nodes.Count(node => node.IsOnline);
    public int OfflineDevices => TotalDevices - OnlineDevices;
    public int TotalConnections => Links.Count;
    public int ActiveConnections => Links.Count(link => link.IsActive);
    public int GraphHeight => Nodes.Count == 0 ? 280 : Math.Max(280, Nodes.Max(node => node.Y) + 55);

    public static readonly string[] DeviceTypes = ["Router", "Switch", "Máy chủ", "Máy trạm", "Access Point"];

    [BindProperty]
    public DeviceInput Input { get; set; } = new();

    public sealed class DeviceInput
    {
        [Required, StringLength(100)]
        public string Name { get; set; } = "";
        [Required, StringLength(45)]
        public string IpAddress { get; set; } = "";
        [Required]
        public string Type { get; set; } = "";
        public bool IsOnline { get; set; } = true;
        public int? ConnectedToId { get; set; }
    }

    public async Task<IActionResult> OnPostAddDeviceAsync(CancellationToken cancellationToken)
    {
        if (!IPAddress.TryParse(Input.IpAddress, out var address))
            ModelState.AddModelError(nameof(Input.IpAddress), "Nhập địa chỉ IPv4 hoặc IPv6 hợp lệ.");

        if (!DeviceTypes.Contains(Input.Type))
            ModelState.AddModelError(nameof(Input.Type), "Chọn loại thiết bị trong danh sách.");

        if (!ModelState.IsValid)
        {
            await OnGetAsync(cancellationToken);
            return Page();
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        // Devices.Id is assigned by the app. Serialize allocation across concurrent requests.
        var id = await db.Database.SqlQuery<int>(
            $"SELECT COALESCE(MAX(Id), 0) + 1 AS [Value] FROM dbo.Devices WITH (TABLOCKX, HOLDLOCK)")
            .SingleAsync(cancellationToken);

        var ip = address!.ToString();
        if (await db.Devices.AnyAsync(device => device.IpAddress == ip, cancellationToken))
            ModelState.AddModelError(nameof(Input.IpAddress), "Địa chỉ IP này đã được sử dụng.");

        if (Input.ConnectedToId is int parentId &&
            !await db.Devices.AnyAsync(device => device.Id == parentId, cancellationToken))
            ModelState.AddModelError(nameof(Input.ConnectedToId), "Thiết bị được chọn để nối không còn tồn tại.");

        if (!ModelState.IsValid)
        {
            await transaction.RollbackAsync(cancellationToken);
            await OnGetAsync(cancellationToken);
            return Page();
        }

        db.Devices.Add(new Device
        {
            Id = id,
            Name = Input.Name.Trim(),
            IpAddress = ip,
            Type = Input.Type,
            IsOnline = Input.IsOnline
        });
        await db.SaveChangesAsync(cancellationToken);

        if (Input.ConnectedToId is int connectedToId)
        {
            await db.Database.ExecuteSqlAsync(
                $"INSERT INTO dbo.Connections (FromDeviceId, ToDeviceId, IsActive) VALUES ({connectedToId}, {id}, 1)",
                cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        return RedirectToPage();
    }

    [TempData]
    public string? DeleteNotice { get; set; }

    public async Task<IActionResult> OnPostDeleteDeviceAsync(int deviceId, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            await db.Database.ExecuteSqlAsync(
                $"DELETE FROM dbo.Connections WHERE FromDeviceId = {deviceId} OR ToDeviceId = {deviceId}",
                cancellationToken);
            var deleted = await db.Devices.Where(device => device.Id == deviceId)
                .ExecuteDeleteAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            DeleteNotice = deleted == 1 ? "Đã xóa thiết bị." : "Thiết bị này không còn trong danh sách.";
        }
        catch (SqlException exception) when (exception.Number == 547)
        {
            await transaction.RollbackAsync(cancellationToken);
            DeleteNotice = "Thiết bị này có dữ liệu theo dõi hoặc sự cố nên không thể xóa.";
        }

        return RedirectToPage();
    }

    public async Task OnGetAsync(CancellationToken cancellationToken)
    {
        var devices = await db.Devices.AsNoTracking()
            .OrderBy(device => device.Id)
            .Select(device => new { device.Id, device.Name, device.Type, device.IsOnline })
            .ToListAsync(cancellationToken);

        var nextPosition = 0;
        foreach (var device in devices)
        {
            var (x, y) = device.Id is >= 1 and <= 7
                ? DefaultPositions[device.Id - 1]
                : (65 + nextPosition % 4 * 135, 315 + nextPosition++ / 4 * 90);

            Nodes.Add(new Node(device.Id, device.Name, device.Type, device.IsOnline, x, y));
        }

        var nodesById = Nodes.ToDictionary(node => node.Id);
        var connections = await db.Database
            .SqlQuery<ConnectionRow>($"SELECT FromDeviceId, ToDeviceId, IsActive FROM dbo.Connections")
            .ToListAsync(cancellationToken);

        foreach (var connection in connections)
        {
            if (nodesById.TryGetValue(connection.FromDeviceId, out var from) &&
                nodesById.TryGetValue(connection.ToDeviceId, out var to))
            {
                Links.Add(new Link(from, to, connection.IsActive && from.IsOnline && to.IsOnline));
            }
        }
    }
}
