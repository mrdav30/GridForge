using System;
using BenchmarkDotNet.Attributes;
using FixedMathSharp;
using GridForge.Configuration;
using GridForge.Grids;
using GridForge.Spatial;
using GridForge.Utility;
using SwiftCollections;

namespace GridForge.Benchmarks;

/// <summary>Discover resident cell payloads without occupants, then measure reuse on a live cell.</summary>
[MemoryDiagnoser]
public class ScanCellPartitionBenchmarks
{
    private sealed class Payload : ScanCellPartition { }

    private readonly SwiftList<ScanCell> _cells = new();
    private readonly GridScanScratch _scratch = new();
    private readonly Vector3d _end = new(15, 5, 15);
    private GridWorld _world;
    private ScanCell _cell;
    private WorldScanCellIndex _index;
    private Payload _payload;

    [Params(1, 8)]
    public int HorizontalSize { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        _world = new GridWorld();
        var layout = new GridLayout(new GridDimensions(HorizontalSize, 3, HorizontalSize));
        if (!_world.TryAddGrid(new GridConfiguration(Vector3d.Zero, _end, layout), out _))
            throw new InvalidOperationException("Unable to register the grid.");

        GridTracer.GetCoveredScanCellsInto(_world, Vector3d.Zero, _end, _cells, _scratch);
        foreach (ScanCell cell in _cells)
            if (!cell.TryAddPartition(cell.WorldIndex, new Payload()))
                throw new InvalidOperationException("Missing attachment.");

        _cell = _cells[0];
        _index = _cell.WorldIndex;
        int expected = 2 * (16 / HorizontalSize) * (16 / HorizontalSize);
        if (!_cell.TryGetPartition(_index, out _payload) || !Reattach() || TraceAndInspect() != expected)
            throw new InvalidOperationException("Incomplete coverage.");
    }

    [Benchmark]
    public int TraceAndInspect()
    {
        GridTracer.GetCoveredScanCellsInto(_world, Vector3d.Zero, _end, _cells, _scratch);
        int found = 0;
        foreach (ScanCell cell in _cells)
            if (cell.TryGetPartitionBounded(cell.WorldIndex, 1, out _, out Payload entry)
                == GridBoundedVoxelStatus.Completed && entry != null)
                found++;
        return found;
    }

    [Benchmark]
    public bool Reattach() => _cell.TryRemovePartition<Payload>(_index) && _cell.TryAddPartition(_index, _payload);

    [GlobalCleanup]
    public void Cleanup() => _world.Dispose();
}
