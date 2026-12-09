using System.Net;
using System.Net.NetworkInformation;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace NetMonitor.Pages;

public class Device
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string IP { get; set; } = "";
    public string Room { get; set; } = "";
    public string Category { get; set; } = "Khác";
    public string Owner { get; set; } = "";
    public string Notes { get; set; } = "";
    public bool? Up { get; set; }          // null = chưa đo
    public long? Rtt { get; set; }
    public DateTime? LastCheck { get; set; }
    public bool AutoDiscovered { get; set; }
    public string CategoryKey => Category switch
    {
        "Router" => "router",
        "Switch" => "switch",
        "Access Point" => "access-point",
        "Server" => "server",
        "Máy tính" => "computer",
        "Máy in" => "printer",
        _ => "other"
    };
}

public class DevicesModel : PageModel
{
    static readonly object storeLock = new();
    static readonly List<Device> store = new()
    {
        new Device { Id = 1, Name = "AP thư viện",   IP = "192.0.2.3", Room = "Thư viện" },
        new Device { Id = 2, Name = "Switch tầng 1", IP = "192.0.2.2", Room = "Nhà A / Tầng 1" },
        new Device { Id = 3, Name = "Máy demo",      IP = "127.0.0.1", Room = "Phòng thực hành" },
    };
    static int nextId = 4;

    [BindProperty(SupportsGet = true)]
    public string? Q { get; set; }

    [BindProperty(SupportsGet = true)]
    public string? Status { get; set; }

    [BindProperty(SupportsGet = true)]
    public string? Category { get; set; }

    [BindProperty(SupportsGet = true)]
    public string? Sort { get; set; }

    public int Total { get { lock (storeLock) return store.Count; } }
    public int Online { get { lock (storeLock) return store.Count(d => d.Up == true); } }
    public int Offline { get { lock (storeLock) return store.Count(d => d.Up == false); } }

    public IEnumerable<Device> Filtered
    {
        get
        {
            var filtered = GetSnapshot()
                .Where(d => string.IsNullOrWhiteSpace(Q)
                    || d.Name.Contains(Q, StringComparison.OrdinalIgnoreCase)
                    || d.IP.Contains(Q, StringComparison.OrdinalIgnoreCase)
                    || d.Room.Contains(Q, StringComparison.OrdinalIgnoreCase)
                    || d.Owner.Contains(Q, StringComparison.OrdinalIgnoreCase)
                    || d.Category.Contains(Q, StringComparison.OrdinalIgnoreCase)
                    || d.Notes.Contains(Q, StringComparison.OrdinalIgnoreCase))
                .Where(d => Status?.ToLowerInvariant() switch
                {
                    "online" => d.Up == true,
                    "offline" => d.Up == false,
                    "unknown" => d.Up == null,
                    _ => true
                })
                .Where(d => string.IsNullOrWhiteSpace(Category) || d.Category == Category);

            return Sort?.ToLowerInvariant() switch
            {
                "ip" => filtered.OrderBy(d => d.IP),
                "latency" => filtered.OrderBy(d => d.Rtt ?? long.MaxValue),
                _ => filtered.OrderBy(d => d.Name, StringComparer.OrdinalIgnoreCase)
            };
        }
    }

    internal static IReadOnlyList<Device> GetSnapshot()
    {
        lock (storeLock)
        {
            return store.Select(Clone).ToList();
        }
    }

    public IActionResult OnPostEdit(int id, string name, string ip, string? room, string? category, string? owner, string? notes)
    {
        name = name.Trim();
        ip = ip.Trim();
        room = room?.Trim() ?? "";
        owner = owner?.Trim() ?? "";
        notes = notes?.Trim() ?? "";

        if (string.IsNullOrWhiteSpace(name) || name.Length > 100 ||
            room.Length > 150 || owner.Length > 100 || notes.Length > 500 || !IPAddress.TryParse(ip, out var address) ||
            address.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork)
        {
            TempData["Msg"] = "Vui lòng nhập tên, vị trí và địa chỉ IPv4 hợp lệ.";
            return RedirectToPage();
        }
        ip = address.ToString();
        category = NormalizeCategory(category);

        lock (storeLock)
        {
            if (store.Any(d => d.Id != id && d.IP == ip))
            {
                TempData["Msg"] = "Địa chỉ IP này đã được sử dụng.";
                return RedirectToPage();
            }

            var device = store.FirstOrDefault(d => d.Id == id);
            if (device == null) return RedirectToPage();
            device.Name = name;
            device.IP = ip;
            device.Room = room;
            device.Category = category;
            device.Owner = owner;
            device.Notes = notes;
        }

        TempData["Msg"] = "Đã cập nhật thiết bị.";
        return RedirectToPage();
    }

    public IActionResult OnGetExport()
    {
        var csv = new System.Text.StringBuilder();
        csv.AppendLine("Name,Category,IP,Location,Owner,Notes,Status,LatencyMs,LastCheck,AutoDiscovered");
        foreach (var device in GetSnapshot())
        {
            var values = new[]
            {
                device.Name,
                device.Category,
                device.IP,
                device.Room,
                device.Owner,
                device.Notes,
                device.Up switch { true => "Online", false => "Offline", _ => "Not checked" },
                device.Rtt?.ToString() ?? "",
                device.LastCheck?.ToString("O") ?? "",
                device.AutoDiscovered ? "Yes" : "No"
            };
            csv.AppendLine(string.Join(",", values.Select(CsvEscape)));
        }

        return File(new System.Text.UTF8Encoding(true).GetBytes(csv.ToString()), "text/csv; charset=utf-8", "devices.csv");
    }

    static string CsvEscape(string value)
    {
        if (value.Length > 0 && "=+-@\t\r".Contains(value[0])) value = "'" + value;
        return $"\"{value.Replace("\"", "\"\"")}\"";
    }

    internal static Device RegisterDiscovered(string ip)
    {
        lock (storeLock)
        {
            var existing = store.FirstOrDefault(d => d.IP == ip);
            if (existing != null) return existing;

            var device = new Device
            {
                Id = nextId++,
                Name = $"Thiết bị {ip}",
                IP = ip,
                Room = "Tự động phát hiện",
                AutoDiscovered = true
            };
            store.Add(device);
            return device;
        }
    }

    internal static void SetPingResult(string ip, bool up, long? rtt)
    {
        lock (storeLock)
        {
            var device = store.FirstOrDefault(d => d.IP == ip);
            if (device == null) return;
            device.Up = up;
            device.Rtt = up ? rtt : null;
            device.LastCheck = DateTime.Now;
        }
    }

    static Device Clone(Device device) => new()
    {
        Id = device.Id,
        Name = device.Name,
        IP = device.IP,
        Room = device.Room,
        Category = device.Category,
        Owner = device.Owner,
        Notes = device.Notes,
        Up = device.Up,
        Rtt = device.Rtt,
        LastCheck = device.LastCheck,
        AutoDiscovered = device.AutoDiscovered
    };

    public void OnGet() { }

    public IActionResult OnPostPing(int id)
    {
        Device? d;
        lock (storeLock) d = store.FirstOrDefault(x => x.Id == id);
        if (d == null) return RedirectToPage();
        try
        {
            using var p = new Ping();
            var r = p.Send(d.IP, 1000);
            SetPingResult(d.IP, r.Status == IPStatus.Success, r.RoundtripTime);
        }
        catch { SetPingResult(d.IP, false, null); }
        TempData["Msg"] = "Đã ping " + d.Name + ".";
        return RedirectToPage();
    }

    public IActionResult OnPostDelete(int id)
    {
        lock (storeLock) store.RemoveAll(x => x.Id == id);
        TempData["Msg"] = "Đã xóa thiết bị.";
        return RedirectToPage();
    }

    public IActionResult OnPostAdd(string name, string ip, string? room, string? category, string? owner, string? notes)
    {
        ip = ip.Trim();
        name = name.Trim();
        room = room?.Trim() ?? "";
        owner = owner?.Trim() ?? "";
        notes = notes?.Trim() ?? "";
        if (string.IsNullOrWhiteSpace(name) || name.Length > 100 ||
            room.Length > 150 || owner.Length > 100 || notes.Length > 500 || !IPAddress.TryParse(ip, out var address) ||
            address.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork)
        {
            TempData["Msg"] = "Vui lòng nhập tên thiết bị và địa chỉ IPv4 hợp lệ.";
            return RedirectToPage();
        }
        ip = address.ToString();
        lock (storeLock)
        {
            if (store.Any(d => d.IP == ip))
            {
                TempData["Msg"] = "Địa chỉ IP này đã có trong danh mục.";
                return RedirectToPage();
            }
            store.Add(new Device
            {
                Id = nextId++, Name = name, IP = ip, Room = room,
                Category = NormalizeCategory(category), Owner = owner, Notes = notes
            });
        }
        TempData["Msg"] = "Đã thêm thiết bị.";
        return RedirectToPage();
    }

    static string NormalizeCategory(string? category) => category switch
    {
        "Router" or "Switch" or "Access Point" or "Server" or "Máy tính" or "Máy in" => category,
        _ => "Khác"
    };
}