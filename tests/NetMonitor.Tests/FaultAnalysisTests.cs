using NetMonitor.Algorithms;
using NetMonitor.Analysis;
using NetMonitor.Core.DataStructures;
using NetMonitor.Core.Graph;
using NetMonitor.Core.Models;
using Xunit;

namespace NetMonitor.Tests;

public class GraphAlgorithmTests
{
    private static HashSet<string> Set(params string[] items) => new(items);

    [Fact]
    public void Dijkstra_OptimalPath_Cost4()
    {
        var r = GraphAlgorithms.Dijkstra(SampleTopology.Create(), "Admin", "PC01");
        Assert.True(r.Found);
        Assert.Equal(4, r.Cost);
        Assert.Equal(new[] { "Admin", "Core", "SwitchA", "PC01" }, r.Path);
    }

    [Fact]
    public void Dijkstra_AfterCuttingCoreSwitchA_GoesViaSwitchB_Cost9()
    {
        var r = GraphAlgorithms.Dijkstra(SampleTopology.Create(), "Admin", "PC01",
            excludedEdges: Set(Edge.MakeId("Core", "SwitchA")));
        Assert.True(r.Found);
        Assert.Equal(9, r.Cost);
        Assert.Equal(new[] { "Admin", "Core", "SwitchB", "SwitchA", "PC01" }, r.Path);
    }

    [Fact]
    public void Dijkstra_SwitchARemoved_NoPathToPC01()
    {
        var r = GraphAlgorithms.Dijkstra(SampleTopology.Create(), "Admin", "PC01", excludedNodes: Set("SwitchA"));
        Assert.False(r.Found);
        Assert.Empty(r.Path);
    }

    [Fact]
    public void Dijkstra_SameSourceAndTarget_ZeroCost()
    {
        var r = GraphAlgorithms.Dijkstra(SampleTopology.Create(), "Core", "Core");
        Assert.True(r.Found);
        Assert.Equal(0, r.Cost);
    }

    [Fact]
    public void Graph_RejectsNegativeWeight_AllowsZero()
    {
        var g = new NetworkGraph();
        g.AddNode("A"); g.AddNode("B");
        Assert.Throws<ArgumentOutOfRangeException>(() => g.AddEdge("A", "B", -1));
        g.AddEdge("A", "B", 0);
        Assert.Equal(0, GraphAlgorithms.Dijkstra(g, "A", "B").Cost);
    }

    [Fact]
    public void SingleNodeGraph_Works()
    {
        var g = new NetworkGraph();
        g.AddNode("A");
        Assert.Single(GraphAlgorithms.Bfs(g, "A"));
        Assert.Single(GraphAlgorithms.Dfs(g, "A"));
    }

    [Fact]
    public void Bfs_Dfs_TerminateOnCycle()
    {
        var g = new NetworkGraph();
        foreach (var n in new[] { "A", "B", "C" }) g.AddNode(n);
        g.AddEdge("A", "B"); g.AddEdge("B", "C"); g.AddEdge("C", "A");
        Assert.Equal(3, GraphAlgorithms.Bfs(g, "A").Count);
        Assert.Equal(3, GraphAlgorithms.Dfs(g, "A").Count);
    }

    [Fact]
    public void Bfs_UnknownSource_Throws()
    {
        Assert.Throws<ArgumentException>(() => GraphAlgorithms.Bfs(new NetworkGraph(), "X"));
    }

    [Fact]
    public void Bfs_IgnoresInactiveEdges()
    {
        var g = SampleTopology.Create();
        g.SetEdgeActive(Edge.MakeId("SwitchA", "PC01"), false);
        Assert.DoesNotContain("PC01", GraphAlgorithms.Bfs(g, "Admin"));
    }

    [Fact]
    public void BfsLevels_GroupsByDepth()
    {
        var levels = GraphAlgorithms.BfsLevels(SampleTopology.Create(), "Admin");
        Assert.Equal(new[] { "Admin" }, levels[0]);
        Assert.Equal(new[] { "Core" }, levels[1]);
        Assert.Equal(new[] { "SwitchA", "SwitchB" }, levels[2]);
        Assert.Equal(3, levels[3].Count);
    }

    [Fact]
    public void SimpleQueue_IsFifo_SimpleStack_IsLifo()
    {
        var q = new SimpleQueue<int>(); var s = new SimpleStack<int>();
        foreach (var i in new[] { 1, 2, 3 }) { q.Enqueue(i); s.Push(i); }
        Assert.Equal(1, q.Dequeue());
        Assert.Equal(3, s.Pop());
        Assert.Throws<InvalidOperationException>(() => new SimpleQueue<int>().Dequeue());
        Assert.Throws<InvalidOperationException>(() => new SimpleStack<int>().Pop());
    }
}

public class LocationDirectoryTests
{
    [Fact]
    public void GetPath_BuildsFullPath_AndHandlesMissing()
    {
        var snap = SampleTopology.CreateDashboard();
        Assert.Equal("Campus > Nhà A > Tầng 2 > P201", snap.Locations.GetPath("A201"));
        Assert.Equal("(chưa gán vị trí)", snap.Locations.GetPath(null));
        Assert.Equal("(chưa gán vị trí)", snap.Locations.GetPath("khong-co"));
    }

    [Fact]
    public void GetPath_DoesNotLoopOnCyclicData()
    {
        var dir = new LocationDirectory(new[]
        {
            new Location("x", "y", "X", LocationType.Room),
            new Location("y", "x", "Y", LocationType.Floor),
        });
        Assert.False(string.IsNullOrEmpty(dir.GetPath("x")));
    }
}

/// <summary>Ma trận kiểm thử bắt buộc của PRD (mục 4.3) và các luồng nghiệp vụ.</summary>
public class FaultAnalysisServiceTests
{
    private const string Src = "Admin";

    private static FaultAnalysisService Svc(NetworkGraph g, Func<DateTime>? clock = null) =>
        new(g, Array.Empty<Device>(), new LocationDirectory(Array.Empty<Location>()), clock);

    private static FaultSimulationRequest Req(string source, string[]? nodes = null, string[]? edges = null) => new()
    {
        SourceDeviceId = source,
        FailedDeviceIds = new HashSet<string>(nodes ?? Array.Empty<string>()),
        FailedConnectionIds = new HashSet<string>(edges ?? Array.Empty<string>())
    };

    private static string[] Ids(FaultAnalysisReport r) => r.ImpactedDevices.Select(d => d.DeviceId).ToArray();

    // --- PRD #1
    [Fact]
    public void T1_NormalOperation_NothingImpacted()
    {
        var r = Svc(SampleTopology.Create()).SimulateFailure(Req(Src));
        Assert.True(r.IsValid);
        Assert.Empty(r.ImpactedDevices);
        Assert.Empty(r.BackupPaths);
    }

    // --- PRD #2
    [Fact]
    public void T2_SwitchAFails_PC01_PC02_AndSwitchAImpacted_SwitchBStillOk()
    {
        var r = Svc(SampleTopology.Create()).SimulateFailure(Req(Src, nodes: new[] { "SwitchA" }));
        Assert.Equal(new[] { "PC01", "PC02", "SwitchA" }, Ids(r));
        Assert.DoesNotContain("SwitchB", Ids(r));
        Assert.DoesNotContain("PC03", Ids(r));
        Assert.True(r.ImpactedDevices.Single(d => d.DeviceId == "SwitchA").IsFailedTarget);
        Assert.False(r.ImpactedDevices.Single(d => d.DeviceId == "PC01").IsFailedTarget);
    }

    // --- PRD #3
    [Fact]
    public void T3_RedundantLink_NothingImpacted_AndBackupPathFound()
    {
        var r = Svc(SampleTopology.Create()).SimulateFailure(
            Req(Src, edges: new[] { Edge.MakeId("Core", "SwitchA") }));

        Assert.Empty(r.ImpactedDevices);
        var backup = r.BackupPaths["PC01"];
        Assert.True(backup.Found);
        Assert.Equal(new[] { "Admin", "Core", "SwitchB", "SwitchA", "PC01" }, backup.Path);
        Assert.Equal(9, backup.Cost);
        Assert.DoesNotContain("PC03", r.BackupPaths.Keys);        // PC03 không đi qua liên kết lỗi
    }

    // --- PRD #4
    [Fact]
    public void T4_OnlyPC01Unreachable_DoesNotBlameSwitchA()
    {
        var r = Svc(SampleTopology.Create()).CorrelateRealTimeFailures(Src, new[] { "PC01" });
        var top = r.SuspectedCauses[0];

        Assert.Equal(1.0, top.ConfidenceScore);
        Assert.Contains(top.TargetId, new[] { "PC01", Edge.MakeId("SwitchA", "PC01") });
        Assert.NotEqual("SwitchA", top.TargetId);

        var switchA = r.SuspectedCauses.Single(s => s.TargetType == SuspectTargetType.Node && s.TargetId == "SwitchA");
        Assert.True(switchA.ConfidenceScore < top.ConfidenceScore);
    }

    [Fact]
    public void T4b_SwitchAGroupUnreachable_SwitchAIsTop_WithEvidence()
    {
        var r = Svc(SampleTopology.Create()).CorrelateRealTimeFailures(Src, new[] { "SwitchA", "PC01", "PC02" });
        var top = r.SuspectedCauses[0];
        Assert.Equal("SwitchA", top.TargetId);
        Assert.Equal(1.0, top.ConfidenceScore);
        Assert.Contains("nghi vấn", top.EvidenceSummary);
    }

    [Fact]
    public void T4c_KnownReachableDevicesAppearAsContradiction_InEvidence()
    {
        var snap = SampleTopology.CreateDashboard();
        var svc = new FaultAnalysisService(snap.Graph, snap.Devices, snap.Locations);
        var r = svc.CorrelateRealTimeFailures("Router", new[] { "PC03" });

        var switchB = r.SuspectedCauses.Single(s => s.TargetType == SuspectTargetType.Node && s.TargetId == "SwitchB");
        Assert.Contains("Reachable", switchB.EvidenceSummary);
        Assert.True(r.SuspectedCauses[0].ConfidenceScore > switchB.ConfidenceScore);
    }

    // --- PRD #5: không crash, báo cáo hợp lệ kèm thông báo
    [Fact]
    public void T5_EmptyGraph_NoException_InvalidReportWithMessage()
    {
        var svc = Svc(new NetworkGraph());
        var sim = svc.SimulateFailure(Req(Src));
        var live = svc.CorrelateRealTimeFailures(Src, new[] { "PC01" });

        Assert.False(sim.IsValid); Assert.NotEmpty(sim.Messages);
        Assert.False(live.IsValid); Assert.NotEmpty(live.Messages);
        Assert.Empty(svc.FindSinglePointsOfFailure().ArticulationPointIds);
    }

    [Fact]
    public void T5_UnknownSource_NoException_InvalidReportWithMessage()
    {
        var svc = Svc(SampleTopology.Create());
        var r = svc.SimulateFailure(Req("KhongCo"));
        Assert.False(r.IsValid);
        Assert.Contains("KhongCo", r.Messages[0]);
        Assert.False(svc.CorrelateRealTimeFailures("", new[] { "PC01" }).IsValid);
    }

    [Fact]
    public void T5_SourceItselfFails_ValidReport_EverythingLost_WithMessage()
    {
        var r = Svc(SampleTopology.Create()).SimulateFailure(Req(Src, nodes: new[] { Src }));
        Assert.True(r.IsValid);
        Assert.Equal(7, r.ImpactedDevices.Count);
        Assert.Contains(r.Messages, m => m.Contains("Nguồn giám sát"));
    }

    [Fact]
    public void UnknownFailedIds_AreIgnored_WithMessage()
    {
        var r = Svc(SampleTopology.Create()).SimulateFailure(Req(Src, nodes: new[] { "Ghost" }));
        Assert.True(r.IsValid);
        Assert.Empty(r.ImpactedDevices);
        Assert.Contains(r.Messages, m => m.Contains("Ghost"));
    }

    [Fact]
    public void Simulation_DoesNotMutateGraph()
    {
        var g = SampleTopology.Create();
        Svc(g).SimulateFailure(Req(Src, nodes: new[] { "SwitchA" }, edges: new[] { Edge.MakeId("Core", "SwitchB") }));
        Assert.Equal(7, g.Nodes.Count);
        Assert.Equal(7, g.Edges.Count);
        Assert.All(g.Edges, e => Assert.True(e.IsActive));
    }

    // --- UTC + vị trí
    [Fact]
    public void Report_UsesUtcTimestamp_AndLocationPath()
    {
        var fixedTime = new DateTime(2026, 12, 8, 3, 0, 0, DateTimeKind.Unspecified);
        var snap = SampleTopology.CreateDashboard();
        var svc = new FaultAnalysisService(snap.Graph, snap.Devices, snap.Locations, () => fixedTime);

        var r = svc.SimulateFailure(Req("Router", nodes: new[] { "SwitchA" }));
        Assert.Equal(DateTimeKind.Utc, r.AnalyzedAtUtc.Kind);
        Assert.Equal(fixedTime.Ticks, r.AnalyzedAtUtc.Ticks);

        // Dashboard có liên kết dự phòng A-B nhưng PC01/PC02 chỉ nối vào Switch A.
        Assert.Equal(new[] { "PC01", "PC02", "SwitchA" }, Ids(r));
        Assert.Equal("Campus > Nhà A > Tầng 2 > P201", r.ImpactedDevices.Single(d => d.DeviceId == "PC01").LocationPath);
    }

    // --- Luồng 3: khôi phục
    [Fact]
    public void Recovery_ResolvesOnlyWhenAllImpactedDevicesAreBack()
    {
        var svc = Svc(SampleTopology.Create());
        var r = svc.CorrelateRealTimeFailures(Src, new[] { "SwitchA", "PC01" });
        Assert.Equal(IncidentState.Active, r.State);

        svc.Reconcile(r, new[] { "PC01" });                    // còn PC01 chưa phục hồi
        Assert.Equal(IncidentState.Active, r.State);
        Assert.Null(r.ResolvedAtUtc);

        svc.Reconcile(r, Array.Empty<string>());
        Assert.Equal(IncidentState.Resolved, r.State);
        Assert.NotNull(r.ResolvedAtUtc);
        Assert.Equal(DateTimeKind.Utc, r.ResolvedAtUtc!.Value.Kind);
    }

    // --- SPOF (Tarjan)
    [Fact]
    public void Spof_FindsArticulationPointsAndBridges()
    {
        var spof = Svc(SampleTopology.Create()).FindSinglePointsOfFailure();

        Assert.Equal(new[] { "Core", "SwitchA", "SwitchB" }, spof.ArticulationPointIds);
        Assert.Equal(
            new[] { "Admin-Core", "PC01-SwitchA", "PC02-SwitchA", "PC03-SwitchB" }.OrderBy(x => x, StringComparer.Ordinal),
            spof.BridgeConnectionIds);
        Assert.DoesNotContain(Edge.MakeId("Core", "SwitchA"), spof.BridgeConnectionIds);   // nằm trong chu trình
    }

    [Fact]
    public void Spof_Cycle_HasNoArticulationPointOrBridge()
    {
        var g = new NetworkGraph();
        foreach (var n in new[] { "A", "B", "C" }) g.AddNode(n);
        g.AddEdge("A", "B"); g.AddEdge("B", "C"); g.AddEdge("C", "A");
        var spof = Svc(g).FindSinglePointsOfFailure();
        Assert.Empty(spof.ArticulationPointIds);
        Assert.Empty(spof.BridgeConnectionIds);
    }
}