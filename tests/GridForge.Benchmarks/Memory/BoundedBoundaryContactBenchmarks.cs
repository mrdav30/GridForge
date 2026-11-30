using System;
using BenchmarkDotNet.Attributes;
using FixedMathSharp;
using GridForge.Configuration;
using GridForge.Grids;
using GridForge.Grids.Topology;

namespace GridForge.Benchmarks.Memory;

[MemoryDiagnoser]
public class BoundedBoundaryContactBenchmarks
{
    private GridWorld _world;
    private readonly GridBoundaryContactCursor _resident = new GridBoundaryContactCursor();
    private readonly GridEffectiveBoundaryContactCursor _effective = new GridEffectiveBoundaryContactCursor();
    private readonly VoxelContactManifold[] _output = new VoxelContactManifold[4];

    [Params(false, true)]
    public bool IncludeUnrepresentableGrid { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        _world = BenchmarkEnvironment.PrepareWorld();
        if (!_world.TryAddGrid(new GridConfiguration(Vector3d.Zero, new Vector3d(2, 0, 0)), out _)
            || !_world.TryRegisterGrid(new GridRegistrationDefinition(
                new GridConfiguration(Vector3d.Right, Vector3d.Right), "bridge", 5), out _))
            throw new InvalidOperationException("Unable to register the bank and bridge.");

        for (int i = 0; i < 128; i++)
        {
            var center = new Vector3d(100 + i * 4, 0, 0);
            if (!_world.TryAddGrid(new GridConfiguration(center, center), out _))
                throw new InvalidOperationException("Unable to register a distant grid.");
        }
        if (IncludeUnrepresentableGrid)
        {
            var center = new Vector3d(900, 0, 0);
            var metrics = GridTopologyMetrics.Rectangular(Fixed64.FromRaw(3));
            if (!_world.TryAddGrid(new GridConfiguration(center, center, topologyMetrics: metrics), out _))
                throw new InvalidOperationException("Unable to register the odd-width grid.");
        }
        if (Resident() != 3 || Effective() != 2)
            throw new InvalidOperationException("Unexpected number of bank and bridge contacts.");
    }

    [GlobalCleanup]
    public void Cleanup() => BenchmarkEnvironment.ResetWorld();

    [Benchmark(Baseline = true)]
    public int Resident()
    {
        _world.BeginBoundaryContacts(_resident);
        return Drain(_resident);
    }

    [Benchmark]
    public int Effective()
    {
        _world.BeginEffectiveBoundaryContacts(_effective);
        return Drain(_effective);
    }

    private int Drain(GridBoundaryContactCursor cursor)
    {
        int total = 0;
        do
        {
            _world.AdvanceBoundaryContacts(cursor, _output, 16, _output.Length, out _, out int written);
            total += written;
        } while (cursor.Status == GridBoundaryContactCursorStatus.More);

        if (cursor.Status != GridBoundaryContactCursorStatus.Complete)
            throw new InvalidOperationException("The bounded contact run did not complete.");
        return total;
    }
}
