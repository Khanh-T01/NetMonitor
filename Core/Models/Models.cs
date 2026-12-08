namespace NetMonitor.Core.Models;

public enum DeviceType { Router, Switch, AP, PC, Server }
public enum DeviceStatus { Unknown, Reachable, Unreachable }
public enum LocationType { Campus, Building, Floor, Room }

/// <summary>Thiết bị (hợp đồng đọc từ Module 1). Id trùng với id nút trong NetworkGraph.</summary>
public sealed record Device(string Id, string Name, DeviceType Type, string? LocationId, DeviceStatus Status);

/// <summary>Vị trí dạng cây (Module 4).</summary>
public sealed record Location(string Id, string? ParentId, string Name, LocationType Type);

/// <summary>Tra đường dẫn vị trí, ví dụ "Campus &gt; Nhà A &gt; Tầng 2 &gt; P201". Có chặn vòng lặp dữ liệu sai.</summary>
public sealed class LocationDirectory
{
    private readonly Dictionary<string, Location> _byId;

    public LocationDirectory(IEnumerable<Location> locations) =>
        _byId = locations.ToDictionary(l => l.Id);

    public string GetPath(string? locationId)
    {
        if (locationId is null || !_byId.ContainsKey(locationId)) return "(chưa gán vị trí)";

        var parts = new List<string>();
        var seen = new HashSet<string>();
        var current = locationId;
        while (current is not null && _byId.TryGetValue(current, out var loc) && seen.Add(current))
        {
            parts.Add(loc.Name);
            current = loc.ParentId;
        }
        parts.Reverse();
        return string.Join(" > ", parts);
    }
}