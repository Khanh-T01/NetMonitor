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
    public bool? Up { get; set; }          // null = chưa đo
    public long? Rtt { get; set; }
    public DateTime? LastCheck { get; set; }
}

public class DevicesModel : PageModel
{
    static readonly List<Device> store = new()
    {
        new Device { Id = 1, Name = "AP thư viện",   IP = "192.0.2.3", Room = "Thư viện" },
        new Device { Id = 2, Name = "Switch tầng 1", IP = "192.0.2.2", Room = "Nhà A / Tầng 1" },
        new Device { Id = 3, Name = "Máy demo",      IP = "127.0.0.1", Room = "Phòng thực hành" },
    };
    static int nextId = 4;

    [BindProperty(SupportsGet = true)]
    public string? Q { get; set; }

    public IEnumerable<Device> Filtered =>
        string.IsNullOrWhiteSpace(Q) ? store
        : store.Where(d => d.Name.Contains(Q, StringComparison.OrdinalIgnoreCase)
                        || d.IP.Contains(Q)
                        || d.Room.Contains(Q, StringComparison.OrdinalIgnoreCase));

    public void OnGet() { }

    public IActionResult OnPostPing(int id)
    {
        var d = store.Find(x => x.Id == id);
        if (d == null) return RedirectToPage();
        try
        {
            using var p = new Ping();
            var r = p.Send(d.IP, 1000);
            d.Up = r.Status == IPStatus.Success;
            d.Rtt = d.Up == true ? r.RoundtripTime : null;
        }
        catch { d.Up = false; d.Rtt = null; }
        d.LastCheck = DateTime.Now;
        TempData["Msg"] = "Đã ping " + d.Name + ".";
        return RedirectToPage();
    }

    public IActionResult OnPostDelete(int id)
    {
        store.RemoveAll(x => x.Id == id);
        TempData["Msg"] = "Đã xóa thiết bị.";
        return RedirectToPage();
    }

    public IActionResult OnPostAdd(string name, string ip, string? room)
    {
        ip = ip.Trim();
        if (!IPAddress.TryParse(ip, out _))
        {
            TempData["Msg"] = "Địa chỉ IP không hợp lệ.";
            return RedirectToPage();
        }
        store.Add(new Device { Id = nextId++, Name = name.Trim(), IP = ip, Room = room?.Trim() ?? "" });
        TempData["Msg"] = "Đã thêm thiết bị.";
        return RedirectToPage();
    }
}