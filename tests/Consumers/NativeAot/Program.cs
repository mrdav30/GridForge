using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using FixedMathSharp;
using GridForge.Configuration;
using GridForge.Grids;
using GridForge.Grids.Storage;
using GridForge.Grids.Topology;
using GridForge.Spatial;
using GridForge.Utility;
using SwiftCollections;
#if !GRIDFORGE_DISABLE_MEMORYPACK
using MemoryPack;
#endif

namespace GridForge.Tests.NativeAot;

/// <summary>Replays saved host inputs under NativeAOT to verify grid registration, queries and partition lifetimes.</summary>
internal static partial class Program
{
    // Frozen host inputs. Live grids, pooled results and registration tickets are never persisted.
    private const string DefinitionJson = """{"Version":1,"Configuration":{"BoundsMin":{"X":{"m_rawValue":0},"Y":{"m_rawValue":0},"Z":{"m_rawValue":0}},"BoundsMax":{"X":{"m_rawValue":8589934592},"Y":{"m_rawValue":4294967296},"Z":{"m_rawValue":0}},"TopologyKind":0,"TopologyMetrics":{"CellRadius":{"m_rawValue":0},"CellWidth":{"m_rawValue":4294967296},"LayerHeight":{"m_rawValue":4294967296},"CellLength":{"m_rawValue":4294967296},"HexOrientation":1},"Layout":{"StorageKind":0,"ScanCellDimensions":{"X":8,"Y":8,"Z":8}}},"Name":" A ","Priority":-2147483648}""";
    private const string SparseJson = """{"Version":1,"Configuration":{"BoundsMin":{"X":{"m_rawValue":0},"Y":{"m_rawValue":0},"Z":{"m_rawValue":0}},"BoundsMax":{"X":{"m_rawValue":8589934592},"Y":{"m_rawValue":4294967296},"Z":{"m_rawValue":0}},"TopologyKind":0,"TopologyMetrics":{"CellRadius":{"m_rawValue":0},"CellWidth":{"m_rawValue":4294967296},"LayerHeight":{"m_rawValue":4294967296},"CellLength":{"m_rawValue":4294967296},"HexOrientation":1},"Layout":{"StorageKind":1,"SparseBlockSize":16,"ScanCellDimensions":{"X":8,"Y":3,"Z":5}}},"Name":" A ","Priority":-2147483648}""";
    private const string MetricsJson = """{"CellRadius":{"m_rawValue":0},"CellWidth":{"m_rawValue":4294967296},"LayerHeight":{"m_rawValue":12884901888},"CellLength":{"m_rawValue":17179869184},"HexOrientation":1}""";
    private const string AgentsJson = """[{"GlobalId":"00000001-0000-0000-0000-000000000000","Position":{"X":{"m_rawValue":8589934592},"Y":{"m_rawValue":0},"Z":{"m_rawValue":0}},"OccupantGroupId":2},{"GlobalId":"00000002-0000-0000-0000-000000000000","Position":{"X":{"m_rawValue":0},"Y":{"m_rawValue":0},"Z":{"m_rawValue":0}},"OccupantGroupId":1},{"GlobalId":"00000003-0000-0000-0000-000000000000","Position":{"X":{"m_rawValue":4294967296},"Y":{"m_rawValue":4294967296},"Z":{"m_rawValue":0}},"OccupantGroupId":2}]""";

#if !GRIDFORGE_DISABLE_MEMORYPACK
    private const string DefinitionBinary = "BASEgwALBAEAAAAJGBgABCgAAAAdAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAIAAAAAAAAAAQAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAEAAAAAAAAAAQAAAAAAAAABAAAAAQAAAAAAAAAEAAQIDAAAAAAAAAAAAAAAAAgAAAAIAAAACAAAAPz///8DAAAAIEEgAAAAgA==";
    private const string SparseBinary = "BASEgwALBAEAAAAJGBgABCgAAAAdAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAIAAAAAAAAAAQAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAEAAAAAAAAAAQAAAAAAAAABAAAAAQAAAAAAAAAEAAQIDAEAAAABAAAAEAAAAAgAAAADAAAABQAAAPz///8DAAAAIEEgAAAAgA==";
    private const string MetricsBinary = "AAAAAAAAAAAAAAAAAQAAAAAAAAADAAAAAAAAAAQAAAABAAAAAAAAAA==";
#endif

    public static void Main(string[] args)
    {
        if (RuntimeFeature.IsDynamicCodeSupported || JsonSerializer.IsReflectionEnabledByDefault)
            throw new InvalidOperationException("Publish the native consumer with JSON reflection disabled.");

        var json = HostJson.Default;
        GridRegistrationDefinition definition;
        GridTopologyMetrics metrics;
        Agent[] agents;
        switch (args)
        {
            case ["save"]:
                definition = Definition();
                metrics = Metrics();
                agents = SaveAgents();
                if (JsonSerializer.Serialize(Sparse(), json.GridRegistrationDefinition) != SparseJson ||
                    JsonSerializer.Serialize(definition, json.GridRegistrationDefinition) != DefinitionJson ||
                    JsonSerializer.Serialize(metrics, json.GridTopologyMetrics) != MetricsJson)
                    throw new InvalidOperationException("JSON snapshot changed.");
                break;

            case ["load"]:
                CheckSparse(JsonSerializer.Deserialize(SparseJson, json.GridRegistrationDefinition));
                definition = JsonSerializer.Deserialize(DefinitionJson, json.GridRegistrationDefinition);
                metrics = JsonSerializer.Deserialize(MetricsJson, json.GridTopologyMetrics);
                agents = JsonSerializer.Deserialize(AgentsJson, json.AgentArray);
                break;

#if !GRIDFORGE_DISABLE_MEMORYPACK
            case ["binary-save"]:
                definition = Definition();
                metrics = Metrics();
                agents = SaveAgents();
                if (Convert.ToBase64String(MemoryPackSerializer.Serialize(Sparse())) != SparseBinary ||
                    Convert.ToBase64String(MemoryPackSerializer.Serialize(definition)) != DefinitionBinary ||
                    Convert.ToBase64String(MemoryPackSerializer.Serialize(metrics)) != MetricsBinary)
                    throw new InvalidOperationException("MemoryPack snapshot changed.");
                break;

            case ["binary-load"]:
                definition = MemoryPackSerializer.Deserialize<GridRegistrationDefinition>(Convert.FromBase64String(DefinitionBinary));
                CheckSparse(MemoryPackSerializer.Deserialize<GridRegistrationDefinition>(Convert.FromBase64String(SparseBinary)));
                metrics = MemoryPackSerializer.Deserialize<GridTopologyMetrics>(Convert.FromBase64String(MetricsBinary));
                agents = JsonSerializer.Deserialize(AgentsJson, json.AgentArray);
                break;
#endif

            default:
                throw new ArgumentException("Unknown operation.");
        }

        if (definition.Version != 1 || definition.Name != " A " || definition.Priority != int.MinValue ||
            !definition.Configuration.Equals(Definition().Configuration) || metrics != Metrics() ||
            metrics.CellWidth != Fixed64.One || agents is null || !agents.SequenceEqual(Agents()))
            throw new InvalidOperationException("Registration, topology or occupant data changed.");

        Replay(definition, agents);
        Replay(definition, agents); // Same host inputs after world disposal and pooled reuse.
        Console.WriteLine($"NativeAOT {args[0]} replay passed.");
    }

    private static GridRegistrationDefinition Definition() =>
        new GridRegistrationDefinition(new GridConfiguration(Vector3d.Zero, new Vector3d(2, 1, 0)), " A ", int.MinValue);

    private static GridRegistrationDefinition Sparse() =>
        new(new GridConfiguration(Vector3d.Zero, new Vector3d(2, 1, 0),
            layout: new GridLayout(new GridDimensions(8, 3, 5), GridStorageKind.Sparse, 16)), " A ", int.MinValue);

    private static void CheckSparse(GridRegistrationDefinition definition)
    {
        using GridWorld world = new();
        if (!definition.Equals(Sparse()) || !world.TryRegisterGrid(definition, out ushort slot) ||
            world.ActiveGrids[slot].SparseBlockSize != 16 || world.ActiveGrids[slot].ScanCellDimensions != new GridDimensions(8, 3, 5))
            throw new InvalidOperationException("Sparse layout changed.");

        // Only the host inputs survive a load. Rebuild typed state for each materialization.
        var grid = world.ActiveGrids[slot];
        var address = new VoxelIndex(0, 0, 0);
        var payload = new Region();
        if (!grid.TryAddVoxel(address, out _) || !grid.TryGetScanCell(address, out var cell) ||
            !cell!.TryAddPartition(cell.WorldIndex, payload))
            throw new InvalidOperationException("Sparse cell attachment failed.");

        var saved = payload.WorldIndex;
        if (!grid.TryRemoveVoxel(address) || payload.IsPartitioned || world.TryGetScanCell(saved, out _) ||
            !grid.TryAddVoxel(address, out _) || !grid.TryGetScanCell(address, out cell) ||
            cell!.TryAddPartition(saved, payload) || !cell.TryAddPartition(cell.WorldIndex, payload) ||
            cell.TryGetPartitionBounded(cell.WorldIndex, 1, out ulong work, out Region found)
                != GridBoundedVoxelStatus.Completed || work != 1 || found != payload ||
            !cell.TryRemovePartition<Region>(cell.WorldIndex))
            throw new InvalidOperationException("Sparse cell ownership changed.");
    }

    private sealed class Region : ScanCellPartition { }

    private static GridTopologyMetrics Metrics() =>
        GridTopologyMetrics.Rectangular(Fixed64.Zero, new Fixed64(3), new Fixed64(4));

    private static Guid Id(int value) => new Guid(value, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0);

    private static Agent[] Agents() =>
    [
        new Agent(Id(1), new Vector3d(2, 0, 0), 2),
        new Agent(Id(2), Vector3d.Zero, 1),
        new Agent(Id(3), new Vector3d(1, 1, 0), 2)
    ];

    // Occupants belong to the host and use the same JSON contract in both profiles.
    private static Agent[] SaveAgents()
    {
        var agents = Agents();
        if (JsonSerializer.Serialize(agents, HostJson.Default.AgentArray) != AgentsJson)
            throw new InvalidOperationException("Occupant JSON changed.");
        return agents;
    }

    private static void Replay(GridRegistrationDefinition definition, Agent[] agents)
    {
        using var world = new GridWorld();
        if (!world.TryRegisterGrid(definition, out ushort slot) ||
            !world.TryGetNamedGrid(definition.Name, out var grid) ||
            grid.GridIndex != slot || grid.Priority != definition.Priority)
            throw new InvalidOperationException("Named grid registration failed.");

        var below = Fixed64.FromRaw((1L << 32) - 1);
        var outside = Fixed64.FromRaw((2L << 32) + 1);
        if (!grid.TryGetVoxelIndex(new Vector3d(below, Fixed64.Zero, Fixed64.Zero), out var left) ||
            left != new VoxelIndex(0, 0, 0) || !grid.TryGetVoxelIndex(new Vector3d(1, 0, 0), out var right) ||
            right != new VoxelIndex(1, 0, 0) || grid.TryGetVoxelIndex(new Vector3d(outside, Fixed64.Zero, Fixed64.Zero), out _))
            throw new InvalidOperationException("Fixed-point cell boundary changed.");

        foreach (var agent in agents)
            if (!grid.TryAddVoxelOccupant(agent))
                throw new InvalidOperationException("Occupant registration failed.");

        // Occupant 3 is on the upper layer. Only the 3D radius includes it.
        CheckQueries(world, [Id(1), Id(2)], [Id(1), Id(2), Id(3)]);
        if (!grid.TryRemoveVoxelOccupant(agents[0]) ||
            !grid.TryAddVoxelOccupant(new Agent(Id(4), new Vector3d(1, 0, 0), 2)))
            throw new InvalidOperationException("Occupant replacement failed.");
        CheckQueries(world, [Id(2), Id(4)], [Id(3), Id(2), Id(4)]);
    }

    private static void CheckQueries(GridWorld world, Guid[] planar, Guid[] spatial)
    {
        var scan2D = GridScanManager.ScanRadius(world, new Vector2d(1, 0), Fixed64.One);
        if (!scan2D.Select(a => a.GlobalId).SequenceEqual(planar))
            throw new InvalidOperationException("Ordered 2D radius scan changed.");
        var scan3D = GridScanManager.ScanRadius(world, new Vector3d(1, 0, 0), Fixed64.One);
        if (!scan3D.Select(a => a.GlobalId).SequenceEqual(spatial))
            throw new InvalidOperationException("Ordered 3D radius scan changed.");

        var hits = new SwiftList<OccupantHit<Agent>>();
        var scratch = new GridScanScratch();
        GridScanManager.Resident.ScanRadiusHitsInto(world, new Vector2d(1, 0), Fixed64.One, hits, scratch);
        if (!hits.Select(hit => hit.Occupant.GlobalId).SequenceEqual(planar))
            throw new InvalidOperationException("Ordered 2D resident hits changed.");
        GridScanManager.Resident.ScanRadiusHitsInto(world, new Vector3d(1, 0, 0), Fixed64.One, hits, scratch);
        if (!hits.Select(hit => hit.Occupant.GlobalId).SequenceEqual(spatial))
            throw new InvalidOperationException("Ordered 3D resident hits changed.");

        CheckTrace(GridTracer.TraceLine(world, Vector2d.Zero, new Vector2d(2, 0)));
        CheckTrace(GridTracer.TraceLine(world, Vector3d.Zero, new Vector3d(2, 0, 0)));
    }

    private static void CheckTrace(IEnumerable<GridVoxelSet> trace)
    {
        // Read the pooled voxel lists before the outer enumerator releases them.
        int x = 0;
        foreach (var group in trace)
            foreach (var voxel in group.Voxels)
                if (voxel.Index != new VoxelIndex(x++, 0, 0))
                    throw new InvalidOperationException("Voxel traversal order changed.");
        if (x != 3)
            throw new InvalidOperationException("Expected three traced voxels.");
    }

    private sealed record Agent(Guid GlobalId, Vector3d Position, byte OccupantGroupId) : IVoxelOccupant;

    [JsonSourceGenerationOptions(GenerationMode = JsonSourceGenerationMode.Metadata, IncludeFields = true)]
    [JsonSerializable(typeof(Agent[]))]
    [JsonSerializable(typeof(GridRegistrationDefinition))]
    [JsonSerializable(typeof(GridTopologyMetrics))]
    private partial class HostJson : JsonSerializerContext { }
}
