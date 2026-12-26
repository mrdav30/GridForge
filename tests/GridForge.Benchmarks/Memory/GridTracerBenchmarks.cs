using System;
using BenchmarkDotNet.Attributes;
using FixedMathSharp;
using GridForge.Configuration;
using GridForge.Grids;
using GridForge.Grids.Topology;
using GridForge.Utility;
using SwiftCollections;

namespace GridForge.Benchmarks;

[MemoryDiagnoser]
[Config(typeof(InProcessShortRunConfig))]
public class GridTracerBenchmarks
{
    private GridWorld _world;
    private Vector3d _coverageMin;
    private Vector3d _coverageMax;
    private Vector3d _lineStart;
    private Vector3d _lineEnd;
    private Vector2d _coverageMin2d;
    private Vector2d _coverageMax2d;
    private Vector2d _lineStart2d;
    private Vector2d _lineEnd2d;
    private readonly (Vector3d Min, Vector3d Max)[] _smallBounds = new (Vector3d, Vector3d)[1024];
    private SwiftList<Voxel> _coverageResults;
    private GridTraceScratch _coverageScratch;
    private SwiftList<GridTraceInterval> _intervalResults;
    private GridTraceIntervalScratch _intervalScratch;

    [IterationSetup(Target = nameof(GetCoveredVoxels_ColdPools))]
    public void SetupCoverageColdIteration()
    {
        InitializeScenario(clearAllPools: true);
    }

    [IterationSetup(Target = nameof(GetCoveredVoxels_WarmPools))]
    public void SetupCoverageWarmIteration()
    {
        InitializeScenario(clearAllPools: false);
    }

    [IterationSetup(Target = nameof(GetCoveredVoxels2D_ColdPools))]
    public void SetupCoverage2DColdIteration()
    {
        InitializeScenario(clearAllPools: true);
    }

    [IterationSetup(Target = nameof(GetCoveredVoxels2D_WarmPools))]
    public void SetupCoverage2DWarmIteration()
    {
        InitializeScenario(clearAllPools: false);
    }

    [IterationSetup(Target = nameof(TraceLine_ColdPools))]
    public void SetupTraceColdIteration()
    {
        InitializeScenario(clearAllPools: true);
    }

    [IterationSetup(Target = nameof(TraceLine_WarmPools))]
    public void SetupTraceWarmIteration()
    {
        InitializeScenario(clearAllPools: false);
    }

    [IterationSetup(Target = nameof(TraceLine2D_ColdPools))]
    public void SetupTrace2DColdIteration()
    {
        InitializeScenario(clearAllPools: true);
    }

    [IterationSetup(Target = nameof(TraceLine2D_WarmPools))]
    public void SetupTrace2DWarmIteration()
    {
        InitializeScenario(clearAllPools: false);
    }

    [IterationSetup(Target = nameof(GetCoveredVoxelsInto_SmallBounds))]
    public void SetupSmallBoundsIteration()
    {
        _world = BenchmarkEnvironment.PrepareWorld();
        var grid = new GridConfiguration(Vector3d.Zero, new Vector3d(66, 4, 66),
            topologyMetrics: GridTopologyMetrics.Rectangular((Fixed64)2));
        if (!_world.TryAddGrid(grid, out _))
            throw new InvalidOperationException("Unable to allocate the bounds benchmark grid.");

        // Alternate cell centers and faces along Z. Half a unit of padding
        // produces equal numbers of 2 x 3 x 3 and 2 x 3 x 2 footprints.
        Fixed64 radius = Fixed64.FromFraction(1, 32);
        var extent = new Vector3d(radius, radius, radius);
        for (int i = 0; i < _smallBounds.Length; i++)
        {
            int x = 3 + 2 * (i % 32);
            int z = 2 + 2 * (i / 32) + (i & 1);
            var center = new Vector3d(x, 2, z);
            _smallBounds[i] = (center - extent, center + extent);
        }

        _coverageResults = new SwiftList<Voxel>();
        _coverageScratch = new GridTraceScratch();
        if (GetCoveredVoxelsInto_SmallBounds() != _smallBounds.Length * 15)
            throw new InvalidOperationException("Unexpected small bounds coverage.");
    }

    [IterationSetup(Target = nameof(GetCoveredVoxelsInto_LargeDomain))]
    public void SetupLargeDomainCoverageIteration()
    {
        InitializeScenario(clearAllPools: false);
        _coverageResults = new SwiftList<Voxel>();
        _coverageScratch = new GridTraceScratch();
        ExecuteLargeDomainCoverage();
    }

    [IterationSetup(Target = nameof(TraceIntervalsInto_ExactOrdered))]
    public void SetupExactIntervalTraceIteration()
    {
        InitializeScenario(clearAllPools: false);
        _intervalResults = new SwiftList<GridTraceInterval>(1024);
        _intervalScratch = new GridTraceIntervalScratch(8, 1024);
        ExecuteExactIntervalTrace();
    }

    [IterationCleanup]
    public void CleanupIteration()
    {
        BenchmarkEnvironment.ResetWorld();
    }

    [Benchmark(Description = "GetCoveredVoxels with cold pools")]
    [BenchmarkCategory("Memory", "Pooling", "GridTracerCoverage")]
    public int GetCoveredVoxels_ColdPools()
    {
        return ExecuteCoveredVoxelTrace();
    }

    [Benchmark(Description = "GetCoveredVoxels with warm pools")]
    [BenchmarkCategory("Memory", "Pooling", "GridTracerCoverage")]
    public int GetCoveredVoxels_WarmPools()
    {
        return ExecuteCoveredVoxelTrace();
    }

    [Benchmark(Description = "GetCoveredVoxels Vector2d with cold pools")]
    [BenchmarkCategory("Memory", "Pooling", "GridTracerCoverage", "Vector2d")]
    public int GetCoveredVoxels2D_ColdPools()
    {
        return ExecuteCoveredVoxelTrace2D();
    }

    [Benchmark(Description = "GetCoveredVoxels Vector2d with warm pools")]
    [BenchmarkCategory("Memory", "Pooling", "GridTracerCoverage", "Vector2d")]
    public int GetCoveredVoxels2D_WarmPools()
    {
        return ExecuteCoveredVoxelTrace2D();
    }

    [Benchmark(Description = "TraceLine with cold pools")]
    [BenchmarkCategory("Memory", "Pooling", "GridTracerLine")]
    public int TraceLine_ColdPools()
    {
        return ExecuteLineTrace();
    }

    [Benchmark(Description = "TraceLine with warm pools")]
    [BenchmarkCategory("Memory", "Pooling", "GridTracerLine")]
    public int TraceLine_WarmPools()
    {
        return ExecuteLineTrace();
    }

    [Benchmark(Description = "TraceLine Vector2d with cold pools")]
    [BenchmarkCategory("Memory", "Pooling", "GridTracerLine", "Vector2d")]
    public int TraceLine2D_ColdPools()
    {
        return ExecuteLineTrace2D();
    }

    [Benchmark(Description = "TraceLine Vector2d with warm pools")]
    [BenchmarkCategory("Memory", "Pooling", "GridTracerLine", "Vector2d")]
    public int TraceLine2D_WarmPools()
    {
        return ExecuteLineTrace2D();
    }

    [Benchmark(Description = "Resident coverage of 1,024 small padded bounds")]
    [BenchmarkCategory("GridTracerCoverage", "SmallBounds")]
    public int GetCoveredVoxelsInto_SmallBounds()
    {
        int total = 0;
        foreach (var (min, max) in _smallBounds)
        {
            GridTracer.Resident.GetCoveredVoxelsInto(
                _world, min, max, _coverageResults, _coverageScratch, Fixed64.Half);
            total += _coverageResults.Count;
        }
        return total;
    }

    [Benchmark(Description = "GetCoveredVoxelsInto across a sparse large domain")]
    [BenchmarkCategory("GridTracerCoverage", "LargeDomain")]
    public int GetCoveredVoxelsInto_LargeDomain()
    {
        return ExecuteLargeDomainCoverage();
    }

    [Benchmark(Description = "TraceIntervalsInto exact ordered dense-grid trace")]
    [BenchmarkCategory("Memory", "GridTracerLine", "Exact", "Interval")]
    public int TraceIntervalsInto_ExactOrdered() => ExecuteExactIntervalTrace();

    private int ExecuteLargeDomainCoverage()
    {
        GridTracer.GetCoveredVoxelsInto(
            _world,
            new Vector3d(-48_000, -48_000, -48_000),
            new Vector3d(48_000, 48_000, 48_000),
            _coverageResults,
            _coverageScratch);
        return _coverageResults.Count;
    }

    private int ExecuteExactIntervalTrace()
    {
        GridTraceIntervalReport report = GridTracer.TraceIntervalsInto(
            _world,
            _lineStart,
            _lineEnd,
            _intervalResults,
            _intervalScratch,
            gridCandidateLimit: 8,
            addressCandidateLimit: 8192,
            outputLimit: 4096,
            candidateWorkLimit: 8200L);
        return report.IntervalCount;
    }

    private void InitializeScenario(bool clearAllPools)
    {
        _world = BenchmarkEnvironment.PrepareWorld(clearAllPools);

        GridConfiguration[] configurations = BenchmarkScenarioFactory.CreateTiledFlatGridConfigurations(
            tilesX: 2,
            tilesZ: 2,
            extent: 63,
            scanCellSize: 8);

        for (int i = 0; i < configurations.Length; i++)
        {
            if (!_world.TryAddGrid(configurations[i], out _))
                throw new InvalidOperationException($"Unable to allocate tracer benchmark grid {i}.");
        }

        _coverageMin = new Vector3d(24, 0, 24);
        _coverageMax = new Vector3d(104, 0, 104);
        _lineStart = new Vector3d(8, 0, 8);
        _lineEnd = new Vector3d(120, 0, 120);
        _coverageMin2d = new Vector2d(24, 24);
        _coverageMax2d = new Vector2d(104, 104);
        _lineStart2d = new Vector2d(8, 8);
        _lineEnd2d = new Vector2d(120, 120);
    }

    private int ExecuteCoveredVoxelTrace()
    {
        int voxelCount = 0;

        foreach (GridVoxelSet covered in GridTracer.GetCoveredVoxels(_world, _coverageMin, _coverageMax))
            voxelCount += covered.Voxels.Count;

        return voxelCount;
    }

    private int ExecuteCoveredVoxelTrace2D()
    {
        int voxelCount = 0;

        foreach (GridVoxelSet covered in GridTracer.GetCoveredVoxels(
            _world,
            _coverageMin2d,
            _coverageMax2d,
            layerY: Fixed64.Zero))
        {
            voxelCount += covered.Voxels.Count;
        }

        return voxelCount;
    }

    private int ExecuteLineTrace()
    {
        int voxelCount = 0;

        foreach (GridVoxelSet traced in GridTracer.TraceLine(_world, _lineStart, _lineEnd, includeEnd: true))
            voxelCount += traced.Voxels.Count;

        return voxelCount;
    }

    private int ExecuteLineTrace2D()
    {
        int voxelCount = 0;

        foreach (GridVoxelSet traced in GridTracer.TraceLine(
            _world,
            _lineStart2d,
            _lineEnd2d,
            includeEnd: true,
            layerY: Fixed64.Zero))
        {
            voxelCount += traced.Voxels.Count;
        }

        return voxelCount;
    }
}
