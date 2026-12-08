using NetMonitor.Core.Graph;
using NetMonitor.Core.Models;

namespace NetMonitor.Analysis;

public sealed record NetworkSnapshot(
    NetworkGraph Graph, IReadOnlyList<Device> Devices, LocationDirectory Locations);

/// <summary>Dữ liệu mẫu (mô phỏng, không phải đo thật).</summary>
public static class SampleTopology
{
    /// <summary>Nguồn của đồ thị trong ma trận test PRD.</summary>
    public const string SourceId = "Admin";

    /// <summary>Nguồn của mạng mẫu trên Dashboard.</summary>
    public const string DashboardSourceId = "Router";

    /// <summary>Đồ thị PRD: Admin - Core - Switch A - (PC01, PC02), Core - Switch B - PC03, có cạnh dự phòng A-B.</summary>
    public static NetworkGraph Create()
    {
        var g = new NetworkGraph();
        foreach (var n in new[] { "Admin", "Core", "SwitchA", "SwitchB", "PC01", "PC02", "PC03" })
            g.AddNode(n);

        g.AddEdge("Admin", "Core", 1);
        g.AddEdge("Core", "SwitchA", 2);
        g.AddEdge("Core", "SwitchB", 4);
        g.AddEdge("SwitchA", "SwitchB", 3);   // đường dự phòng
        g.AddEdge("SwitchA", "PC01", 1);
        g.AddEdge("SwitchA", "PC02", 1);
        g.AddEdge("SwitchB", "PC03", 1);
        return g;
    }

    /// <summary>Mạng mẫu giống Dashboard: 7 thiết bị, PC03 đang Offline, thêm liên kết dự phòng Switch A - Switch B.</summary>
    public static NetworkSnapshot CreateDashboard()
    {
        var g = new NetworkGraph();
        foreach (var n in new[] { "Router", "SwitchA", "SwitchB", "Server01", "PC01", "PC02", "PC03" })
            g.AddNode(n);

        g.AddEdge("Router", "SwitchA", 1);
        g.AddEdge("Router", "SwitchB", 1);
        g.AddEdge("SwitchA", "PC01", 1);
        g.AddEdge("SwitchA", "PC02", 1);
        g.AddEdge("SwitchB", "Server01", 1);
        g.AddEdge("SwitchB", "PC03", 1);
        g.AddEdge("SwitchA", "SwitchB", 3);   // liên kết dự phòng giữa hai switch

        var locations = new LocationDirectory(new[]
        {
            new Location("campus", null,   "Campus", LocationType.Campus),
            new Location("A",      "campus", "Nhà A",  LocationType.Building),
            new Location("A1",     "A",      "Tầng 1", LocationType.Floor),
            new Location("A2",     "A",      "Tầng 2", LocationType.Floor),
            new Location("A101",   "A1",     "P101",   LocationType.Room),
            new Location("A201",   "A2",     "P201",   LocationType.Room),
            new Location("A202",   "A2",     "P202",   LocationType.Room),
            new Location("B",      "campus", "Nhà B",  LocationType.Building),
            new Location("B1",     "B",      "Tầng 1", LocationType.Floor),
            new Location("B101",   "B1",     "P101",   LocationType.Room),
        });

        var devices = new List<Device>
        {
            new("Router",   "Router",    DeviceType.Router, "A101", DeviceStatus.Reachable),
            new("SwitchA",  "Switch A",  DeviceType.Switch, "A201", DeviceStatus.Reachable),
            new("SwitchB",  "Switch B",  DeviceType.Switch, "B101", DeviceStatus.Reachable),
            new("Server01", "Server 01", DeviceType.Server, "A101", DeviceStatus.Reachable),
            new("PC01",     "PC 01",     DeviceType.PC,     "A201", DeviceStatus.Reachable),
            new("PC02",     "PC 02",     DeviceType.PC,     "A202", DeviceStatus.Reachable),
            new("PC03",     "PC 03",     DeviceType.PC,     "B101", DeviceStatus.Unreachable),
        };

        return new NetworkSnapshot(g, devices, locations);
    }
}