using System;
using BenchmarkDotNet.Attributes;
using FixedMathSharp;
using GridForge.Grids.Topology;

namespace GridForge.Benchmarks.Memory;

[MemoryDiagnoser]
public class MixedFootprintContactBenchmarks
{
    private GridCellPrism _hex;
    private GridCellPrism _rectangle;

    // Zero puts the square inside the hex. One clips the square's outer corner.
    [Params(0, 1)]
    public int OffsetXZ { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        if (!GridCellGeometry.TryCreatePrism(GridTopologyKind.HexPrism,
                GridTopologyMetrics.Hex(new Fixed64(2), Fixed64.One, HexOrientation.FlatTop),
                Vector3d.Zero, default, out _hex)
            || !GridCellGeometry.TryCreatePrism(GridTopologyKind.RectangularPrism,
                GridTopologyMetrics.Rectangular(Fixed64.One),
                new Vector3d(OffsetXZ, 0, OffsetXZ), default, out _rectangle))
            throw new InvalidOperationException("Unable to construct the mixed contact fixture.");
    }

    [Benchmark]
    public VoxelContactKind HexToRectangle() => GridCellGeometry.GetContact(_hex, _rectangle).Kind;

    [Benchmark]
    public VoxelContactKind RectangleToHex() => GridCellGeometry.GetContact(_rectangle, _hex).Kind;
}
