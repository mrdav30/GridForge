using System;
using System.Collections.Generic;
using BenchmarkDotNet.Attributes;
using FixedMathSharp;
using GridForge.Configuration;
using GridForge.Grids;
using GridForge.Grids.Storage;
using GridForge.Grids.Topology;
using GridForge.Spatial;
using GridForge.Utility;
using SwiftCollections;

namespace GridForge.Benchmarks;

[MemoryDiagnoser]
[Config(typeof(InProcessShortRunConfig))]
public class HexBoundsBenchmarks
{
    [Params(HexOrientation.PointyTop, HexOrientation.FlatTop)]
    public HexOrientation Orientation { get; set; }

    [Params(1, 4, 16)]
    public int Layers { get; set; }

    // One selects dense storage. Larger strides leave holes in every block.
    [Params(1, 8, 64)]
    public int Stride { get; set; }

    private GridWorld _world;
    private SwiftList<Voxel> _results;
    private GridTraceScratch _scratch;
    private (Vector3d Min, Vector3d Max)[] _small;
    private (Vector3d Min, Vector3d Max)[] _wide;

    [GlobalSetup]
    public void Setup()
    {
        _world = BenchmarkEnvironment.PrepareWorld();
        var config = new GridConfiguration(Vector3d.Zero, Position(108, 15, 60),
            topologyKind: GridTopologyKind.HexPrism, topologyMetrics: GridTopologyMetrics.Hex(Fixed64.One, Fixed64.One, Orientation),
            layout: new GridLayout(new GridDimensions(4), Stride == 1 ? GridStorageKind.Dense : GridStorageKind.Sparse, sparseBlockSize: Stride == 1 ? null : 4));
        bool created = Stride == 1
            ? _world.TryAddGrid(config, out _)
            : _world.TryAddGrid(config, SparseAddresses(), out _);
        if (!created)
            throw new InvalidOperationException("Failed to create the hex grid.");

        _results = new SwiftList<Voxel>();
        _scratch = new GridTraceScratch();
        _small = Bounds(256, 1);
        _wide = Bounds(4, 32);
        if (MovingBounds() == 0 || WideBounds() == 0)
            throw new InvalidOperationException("Both batches must include configured voxels.");
    }

    [GlobalCleanup]
    public void Cleanup() => BenchmarkEnvironment.ResetWorld();

    [Benchmark(OperationsPerInvoke = 256)]
    public int MovingBounds() => Trace(_small);

    [Benchmark(OperationsPerInvoke = 4)]
    public int WideBounds() => Trace(_wide);

    private int Trace((Vector3d Min, Vector3d Max)[] batch)
    {
        int total = 0;
        foreach (var bounds in batch)
        {
            GridTracer.Resident.GetCoveredVoxelsInto(_world, bounds.Min, bounds.Max, _results, _scratch);
            total += _results.Count;
        }

        return total;
    }

    private VoxelIndex[] SparseAddresses()
    {
        var addresses = new List<VoxelIndex>();
        for (int q = 0; q < 40; q++)
        {
            for (int layer = 0; layer < 16; layer++)
            {
                for (int r = 0; r < 40; r++)
                {
                    if ((q + 3 * layer + 5 * r) % Stride == 0)
                        addresses.Add(new VoxelIndex(q, layer, r));
                }
            }
        }

        return addresses.ToArray();
    }

    private (Vector3d, Vector3d)[] Bounds(int count, int side)
    {
        var batch = new (Vector3d, Vector3d)[count];
        var extent = new Vector3d(Fixed64.Half * side, Fixed64.Zero, Fixed64.Half * side);
        for (int i = 0; i < count; i++)
        {
            Vector3d center = Position(32 + i % 16 * 2, 0, 10 + i / 16 * 2);
            batch[i] = (center - extent, center + extent + Vector3d.Up * (Layers - 1));
        }

        return batch;
    }

    private Vector3d Position(int x, int y, int z) =>
        Orientation == HexOrientation.FlatTop ? new Vector3d(z, y, x) : new Vector3d(x, y, z);
}
