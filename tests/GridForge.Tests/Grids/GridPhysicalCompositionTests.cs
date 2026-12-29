using System;
using System.Collections.Generic;
using FixedMathSharp;
using FixedMathSharp.Geometry;
using GridForge.Blockers;
using GridForge.Configuration;
using GridForge.Diagnostics;
using GridForge.Grids.Storage;
using GridForge.Grids.Topology;
using GridForge.Spatial;
using SwiftCollections;
using Xunit;

namespace GridForge.Grids.Tests;

[Collection("GridForgeCollection")]
public sealed class GridPhysicalCompositionTests
{
    [Fact]
    public void VisibilityCapturesTheSourceStampWhileTheRegistrationIsLive()
    {
        using var world = GridWorldTestFactory.CreateWorld();
        var configuration = new GridConfiguration(Vector3d.Zero, Vector3d.Zero);
        Assert.True(world.TryAddGrid(configuration, out ushort slot));
        VoxelGrid bank = world.ActiveGrids[slot];
        Assert.True(bank.TryGetVoxel(default(VoxelIndex), out Voxel cell));
        WorldVoxelIndex address = cell.WorldIndex;
        Assert.Equal(GridCellVisibility.Visible, world.GetCellVisibility(address, 32, out _, out ulong first));
        Assert.Equal(world.ChangeSequence, first);
        Assert.True(bank.TryAddObstacle(cell, world.AllocateObstacleToken()));
        ulong changed = world.ChangeSequence;
        Assert.True(changed > first);
        Assert.True(world.TryRegisterGrid(new GridRegistrationDefinition(configuration, "deck", 1), out _));
        Assert.Equal(GridCellVisibility.Masked, world.GetCellVisibility(address, 32, out _, out ulong masked));
        Assert.Equal(changed, masked);
        Assert.Equal(GridCellVisibility.ProbeLimitReached, world.GetCellVisibility(address, 0, out _, out ulong unobserved));
        Assert.Equal(0UL, unobserved);
        Assert.True(world.TryRemoveGrid(slot));
        Assert.Equal(GridCellVisibility.Stale, world.GetCellVisibility(address, 32, out _, out ulong retired));
        Assert.Equal(0UL, retired);
    }

    [Fact]
    public void RegionalOverlapHintBoundsExceptionalSlotsAndTreeWork()
    {
        using GridWorld world = GridWorldTestFactory.CreateWorld();
        var local = new GridConfiguration(Vector3d.Zero, Vector3d.Zero);
        Assert.True(world.TryAddGrid(local, out _));
        var remote = new GridConfiguration(Vector3d.Right * 800, Vector3d.Right * 800);
        Assert.True(world.TryAddGrid(remote, out _));
        Assert.True(world.TryRegisterGrid(new GridRegistrationDefinition(remote, "remote-mask", 1), out _));
        for (int i = 0; i < 128; i++)
        {
            Vector3d point = Vector3d.Right * (100 + 3 * i);
            Assert.True(world.TryAddGrid(new GridConfiguration(point, point), out _));
        }
        Assert.False(world.MayHaveOverlapInBounds(Vector3d.Zero, Vector3d.Zero));
        // Many separate leaves are inside this window. Admission may conservatively
        // request exact work even though their interiors are pairwise disjoint.
        Assert.True(world.MayHaveOverlapInBounds(Vector3d.Zero, Vector3d.Right * 600));

        var odd = new GridConfiguration(Vector3d.Right * 20, Vector3d.Right * 20,
            topologyMetrics: GridTopologyMetrics.Rectangular(Fixed64.FromRaw(3)));
        ushort last = 0;
        for (int i = 0; i <= GridSpatialIndex.RegionalOverlapProbeLimit; i++)
            Assert.True(world.TryRegisterGrid(new GridRegistrationDefinition(odd, $"odd-{i}"), out last));
        Assert.True(world.MayHaveOverlapInBounds(Vector3d.Zero, Vector3d.Zero));
        Assert.True(world.TryRemoveGrid(last));
        Assert.True(world.MayHaveOverlapInBounds(Vector3d.Zero, Vector3d.Zero));
        world.Reset();
        Assert.False(world.MayHaveOverlapInBounds(Vector3d.Zero, Vector3d.Zero));
    }

    [Fact]
    public void RegionalHintRejectsDistantExceptionalGridWhenOrdinaryCellsAreDisjoint()
    {
        using GridWorld world = GridWorldTestFactory.CreateWorld();
        Assert.True(world.TryAddGrid(new GridConfiguration(Vector3d.Zero, Vector3d.Zero), out _));
        Vector3d far = Vector3d.Right * 20;
        var odd = new GridConfiguration(far, far, topologyMetrics: GridTopologyMetrics.Rectangular(Fixed64.FromRaw(3)));
        Assert.True(world.TryAddGrid(odd, out _));
        Assert.True(world.MayHaveOverlappingRegistrations);
        Assert.False(world.MayHaveOverlapInBounds(Vector3d.Zero, Vector3d.Zero));
        Assert.True(world.MayHaveOverlapInBounds(far, far));
    }

    [Theory]
    [InlineData(1, true)]
    [InlineData(3, true)]
    [InlineData(4, false)]
    public void RegionalOverlapHintChargesBothBvhVisitsAndLeafComparisons(int budget, bool expected)
    {
        var index = new GridSpatialIndex(2);
        var left = new SwiftCollections.Query.FixedBoundVolume(Vector3d.Zero, Vector3d.One);
        var right = new SwiftCollections.Query.FixedBoundVolume(Vector3d.One, Vector3d.One * 2);
        Assert.True(index.Insert(0, left));
        Assert.True(index.Insert(1, right));
        Assert.Equal(expected, index.MayHaveContactOverlap(new SwiftCollections.Query.FixedBoundVolume(
            Vector3d.Zero, Vector3d.One * 2), budget));
    }

    [Fact]
    public void ClosedPickRanksGridThenAddressBeforePresence()
    {
        using GridWorld world = GridWorldTestFactory.CreateWorld();
        var row = new GridConfiguration(Vector3d.Zero, Vector3d.Right * 2);
        var sparse = new GridConfiguration(Vector3d.Zero, Vector3d.Right * 2, layout: new GridLayout(GridStorageKind.Sparse));
        Assert.True(world.TryAddGrid(row, out ushort bank));
        Vector3d midpoint = Vector3d.Right * Fixed64.FromFraction(3, 2);
        Assert.Equal(GridPhysicalPickStatus.Present, world.PickPhysicalCell(midpoint, out _, out Voxel lower));
        Assert.Equal(new VoxelIndex(1, 0, 0), lower.Index);
        Assert.Equal(GridPhysicalPickStatus.Present, world.PickPhysicalCell(-Vector3d.Right * Fixed64.Half, out _, out _));
        Assert.False(world.MayHaveOverlappingRegistrations);
        var overlay = new GridRegistrationDefinition(sparse, "overlay", 1);
        Assert.True(world.TryRegisterGrid(overlay, new[] { new VoxelIndex(2, 0, 0) }, out ushort slot));
        Assert.True(world.MayHaveOverlappingRegistrations);
        Assert.Equal(GridPhysicalPickStatus.Missing, world.PickPhysicalCell(midpoint, out VoxelGrid winner, out Voxel hole));
        Assert.Equal(slot, winner.GridIndex);
        Assert.Null(hole);
        Assert.Equal(GridPhysicalPickStatus.Present, world.PickPhysicalCell(Vector3d.Right * 2, out winner, out _));
        Assert.Equal(slot, winner.GridIndex);
        Assert.Equal(GridCellVisibility.Masked, world.GetCellVisibility(lower.WorldIndex, 16, out int probes));
        Assert.Equal(GridCellVisibility.ProbeLimitReached, world.GetCellVisibility(lower.WorldIndex, probes - 1, out int used));
        Assert.Equal(probes - 1, used);
        var cursor = new GridEffectiveBoundaryContactCursor();
        var generation = new GridCoveredAddressGeneration(sparse.ToGridKey(), slot, winner.SpawnToken, winner.LastChangeSequence);
        Assert.False(world.TryBeginEffectiveBoundaryContacts(sparse.ToGridKey(), cursor));
        Assert.True(world.TryBeginEffectiveBoundaryContacts(generation, world.SpawnToken, cursor));
        Assert.False(world.TryBeginEffectiveBoundaryContacts(generation, world.SpawnToken + 1, cursor));
        Assert.True(world.TryRemoveGrid(slot));
        Assert.False(world.TryBeginEffectiveBoundaryContacts(generation, world.SpawnToken, cursor));
        Assert.False(world.MayHaveOverlappingRegistrations);
        Assert.Equal(GridCellVisibility.Visible, world.GetCellVisibility(lower.WorldIndex, 16, out _));
        Assert.Equal(GridPhysicalPickStatus.Present, world.PickPhysicalCell(midpoint, out winner, out _));
        Assert.Equal(bank, winner.GridIndex);
        Assert.True(world.TryRemoveGrid(bank));
        Assert.True(world.TryRegisterGrid(overlay, out _));
        Assert.Equal(GridPhysicalPickStatus.Missing, world.PickPhysicalCell(midpoint, out _, out _));
    }

    [Fact]
    public void ClosedCornerPickRanksAllLayersBeforeResolvingTheWinningAddress()
    {
        using GridWorld world = GridWorldTestFactory.CreateWorld();
        var unit = new GridConfiguration(Vector3d.Zero, Vector3d.One);
        var sparse = new GridConfiguration(Vector3d.Zero, Vector3d.One, layout: new GridLayout(GridStorageKind.Sparse));
        Assert.True(world.TryAddGrid(unit, out _));
        Assert.True(world.TryRegisterGrid(new GridRegistrationDefinition(sparse, "deck", 2),
            new[] { new VoxelIndex(1, 1, 1) }, out ushort deck));
        Assert.True(world.TryRegisterGrid(new GridRegistrationDefinition(unit, "trim", 2), out _));
        Vector3d corner = Vector3d.One * Fixed64.Half;
        Assert.Equal(GridPhysicalPickStatus.Missing, world.PickPhysicalCell(corner, out VoxelGrid owner, out Voxel voxel));
        Assert.Equal(deck, owner.GridIndex);
        Assert.Null(voxel);

        var coarse = new GridConfiguration(Vector3d.Zero, Vector3d.Zero,
            topologyMetrics: GridTopologyMetrics.Rectangular((Fixed64)2));
        Assert.True(world.TryRegisterGrid(new GridRegistrationDefinition(coarse, "foundation", -1), out _));
        Assert.Equal(GridPhysicalPickStatus.UnsupportedGeometry, world.PickPhysicalCell(corner, out owner, out voxel));
        Assert.Null(owner);
        Assert.Null(voxel);
    }

    [Fact]
    public void HigherPriorityNeighborCanWinTheClosedFaceWithoutMaskingEitherCell()
    {
        using GridWorld world = GridWorldTestFactory.CreateWorld();
        Assert.True(world.TryAddGrid(new GridConfiguration(Vector3d.Zero, Vector3d.Zero), out ushort first));
        Vector3d face = Vector3d.Right * Fixed64.Half;
        Assert.Equal(GridPhysicalPickStatus.Present, world.PickPhysicalCell(face, out VoxelGrid owner, out _));
        Assert.Equal(first, owner.GridIndex);
        ulong composition = world.CompositionChangeSequence;

        var neighbor = new GridConfiguration(Vector3d.Right, Vector3d.Right);
        Assert.True(world.TryRegisterGrid(new GridRegistrationDefinition(neighbor, "neighbor", 1), out ushort second));
        Assert.Equal(composition, world.CompositionChangeSequence);
        Assert.False(world.MayHaveOverlapInBounds(face, face));
        Assert.Equal(GridPhysicalPickStatus.Present, world.PickPhysicalCell(face, out owner, out _));
        Assert.Equal(second, owner.GridIndex);
    }

    [Fact]
    public void DistantRegistrationsPreserveComposedProofAndAnExceptionalWorldStillFindsAnOpaqueMask()
    {
        using GridWorld world = GridWorldTestFactory.CreateWorld();
        var cell = new GridConfiguration(Vector3d.Zero, Vector3d.Zero);
        Assert.True(world.TryAddGrid(cell, out ushort bank));
        var index = new WorldVoxelIndex(world.SpawnToken, bank, world.ActiveGrids[bank].SpawnToken, default);
        Assert.Equal(0UL, world.CompositionChangeSequence);
        Assert.False(world.MayHaveOverlapInBounds(Vector3d.One, Vector3d.Zero));
        Assert.True(world.TryRegisterGrid(new GridRegistrationDefinition(cell, "cover", 3), out ushort cover));
        ulong stamp = world.ChangeSequence;
        Assert.Equal(stamp, world.CompositionChangeSequence);
        Assert.True(world.MayHaveOverlapInBounds(Vector3d.One, Vector3d.Zero));
        Assert.False(world.MayHaveOverlapInBounds(Vector3d.Right, Vector3d.Right * 2));
        Assert.True(world.TryAddGrid(new GridConfiguration(Vector3d.Right * 8, Vector3d.Right * 8), out ushort far));
        Assert.False(world.MayHaveOverlapInBounds(Vector3d.Right * 8, Vector3d.Right * 8));
        Assert.True(world.TryRemoveGrid(far));
        Assert.Equal(stamp, world.CompositionChangeSequence);
        var farOdd = new GridConfiguration(Vector3d.Right, Vector3d.Right,
            topologyMetrics: GridTopologyMetrics.Rectangular(Fixed64.FromRaw(3)));
        Assert.True(world.TryAddGrid(farOdd, out ushort exceptional));
        Assert.Equal(GridCellVisibility.Masked, world.GetCellVisibility(index, 20, out _));
        Assert.True(world.MayHaveOverlapInBounds(Vector3d.Right, Vector3d.Right));
        Assert.True(world.MayHaveOverlapInBounds(Vector3d.Zero, Vector3d.Zero));
        Assert.True(world.TryRemoveGrid(exceptional));
        Assert.Equal(world.ChangeSequence, world.CompositionChangeSequence);
        Assert.True(world.TryRemoveGrid(cover));
        Assert.Equal(world.ChangeSequence, world.CompositionChangeSequence);
        world.Reset();
        Assert.Equal(world.ChangeSequence, world.CompositionChangeSequence);
    }

    [Fact]
    public void WholeCellVisibilityDistinguishesWorldLifetimeAddressAndBudget()
    {
        using GridWorld world = GridWorldTestFactory.CreateWorld();
        var config = new GridConfiguration(Vector3d.Zero, Vector3d.Zero);
        Assert.True(world.TryAddGrid(config, out ushort slot));
        VoxelGrid grid = world.ActiveGrids[slot];
        var cell = new WorldVoxelIndex(world.SpawnToken, slot, grid.SpawnToken, default);
        Assert.Throws<ArgumentOutOfRangeException>(() => world.GetCellVisibility(cell, -1, out _));
        Assert.Equal(GridCellVisibility.ProbeLimitReached, world.GetCellVisibility(cell, 0, out int used));
        Assert.Equal(0, used);
        Assert.Equal(GridCellVisibility.Stale, world.GetCellVisibility(new WorldVoxelIndex(cell.WorldSpawnToken,
            slot, grid.SpawnToken, new VoxelIndex(1, 0, 0)), 9, out _));
        Assert.Equal(GridCellVisibility.Stale, world.GetCellVisibility(default, 9, out _));
        Assert.True(world.TryRemoveGrid(slot));
        Assert.Equal(GridCellVisibility.Stale, world.GetCellVisibility(cell, 9, out _));
        Assert.True(world.TryAddGrid(config, out ushort reused));
        Assert.Equal(slot, reused);
        Assert.Equal(GridCellVisibility.Stale, world.GetCellVisibility(cell, 9, out _));
    }

    [Fact]
    public void UnsupportedAndDisjointPointGeometryAreDistinguished()
    {
        using GridWorld world = GridWorldTestFactory.CreateWorld();
        var hex = new GridConfiguration(Vector3d.Zero, Vector3d.Zero, topologyKind: GridTopologyKind.HexPrism,
            topologyMetrics: GridTopologyMetrics.Hex((Fixed64)2, Fixed64.One, HexOrientation.PointyTop));
        Assert.True(world.TryAddGrid(hex, out ushort hexSlot));
        Assert.Equal(GridPhysicalPickStatus.Present, world.PickPhysicalCell(Vector3d.Zero, out _, out _));
        Assert.Equal(GridPhysicalPickStatus.Outside, world.PickPhysicalCell(new Vector3d(1, 0, 2), out _, out _));
        var box = new GridConfiguration(Vector3d.Up, Vector3d.Up);
        Assert.True(world.TryAddGrid(box, out _));
        Assert.False(world.MayHaveOverlappingRegistrations);
        Assert.Equal(GridPhysicalPickStatus.Present, world.PickPhysicalCell(Vector3d.Up * Fixed64.Half, out VoxelGrid winner, out _));
        Assert.Equal(hexSlot, winner.GridIndex);
        Assert.True(world.TryAddGrid(new GridConfiguration(Vector3d.Zero, Vector3d.Zero), out _));
        Assert.Equal(GridPhysicalPickStatus.UnsupportedGeometry, world.PickPhysicalCell(Vector3d.Zero, out winner, out _));
        Assert.Null(winner);
        world.Reset();
        var sparseHex = new GridConfiguration(Vector3d.Zero, Vector3d.Zero,
            topologyKind: GridTopologyKind.HexPrism, topologyMetrics: hex.TopologyMetrics,
            layout: new GridLayout(GridStorageKind.Sparse));
        Assert.True(world.TryAddGrid(sparseHex, out ushort emptyHex));
        Assert.Equal(GridPhysicalPickStatus.Missing, world.PickPhysicalCell(Vector3d.Zero, out winner, out Voxel missing));
        Assert.Equal(emptyHex, winner.GridIndex);
        Assert.Null(missing);
        world.Reset();
        var odd = new GridConfiguration(Vector3d.Zero, Vector3d.Zero, topologyMetrics: GridTopologyMetrics.Rectangular(Fixed64.FromRaw(3)));
        Assert.True(world.TryAddGrid(odd, out ushort slot));
        Assert.Equal(GridPhysicalPickStatus.UnsupportedGeometry, world.PickPhysicalCell(Vector3d.Zero, out _, out _));
        Assert.Equal(GridPhysicalPickStatus.Outside, world.PickPhysicalCell(Vector3d.Right, out _, out _));
        VoxelGrid grid = world.ActiveGrids[slot];
        Assert.Equal(GridCellVisibility.UnsupportedGeometry, world.GetCellVisibility(
            new WorldVoxelIndex(world.SpawnToken, slot, grid.SpawnToken, default), 5, out _));
    }

    [Fact]
    public void AddReturnsTheTicketItAllocatedEvenWhenACallbackReplacesIt()
    {
        using GridWorld world = GridWorldTestFactory.CreateWorld();
        VoxelGrid grid = GridWorldTestFactory.AddGrid(world, Vector3d.Zero, Vector3d.Zero);
        Assert.True(grid.TryGetVoxel(default(VoxelIndex), out Voxel voxel));
        var actor = new TestOccupant(Vector3d.Zero);
        OccupantTicket announced = default;
        OccupantTicket replacement = default;
        void Replace(OccupantEventInfo added)
        {
            GridOccupantManager.OnOccupantAdded -= Replace;
            announced = added.Ticket;
            grid.TryRemoveVoxelOccupant(voxel, actor);
            grid.TryAddVoxelOccupant(voxel, actor, out replacement);
        }
        GridOccupantManager.OnOccupantAdded += Replace;
        try
        {
            Assert.True(grid.TryAddVoxelOccupant(voxel, actor, out OccupantTicket original));
            Assert.Equal(announced, original);
            Assert.NotEqual(replacement, original);
            Assert.False(grid.TryAddVoxelOccupant(voxel, actor, out OccupantTicket rejected));
            Assert.False(rejected.IsValid);
            Assert.False(GridOccupantManager.TryRemoveVoxelOccupant(world, voxel.WorldIndex, actor, original));
            Assert.True(GridOccupantManager.TryRemoveVoxelOccupant(world, voxel.WorldIndex, actor, replacement));
        }
        finally
        {
            GridOccupantManager.OnOccupantAdded -= Replace;
        }
    }

    [Fact]
    public void RemovingAnOldOccupancyTicketCannotRetireTheReplacement()
    {
        using GridWorld world = GridWorldTestFactory.CreateWorld();
        VoxelGrid grid = GridWorldTestFactory.AddGrid(world, Vector3d.Zero, Vector3d.Zero);
        Assert.True(grid.TryGetVoxel(default(VoxelIndex), out Voxel voxel));
        var actor = new TestOccupant(Vector3d.Zero);
        Assert.True(grid.TryAddVoxelOccupant(voxel, actor));
        var address = voxel.WorldIndex;
        Assert.True(GridOccupantManager.TryGetOccupancyTicket(world, actor, address, out var old));
        Assert.True(grid.TryRemoveVoxelOccupant(voxel, actor));
        Assert.True(grid.TryAddVoxelOccupant(voxel, actor));
        Assert.True(GridOccupantManager.TryGetOccupancyTicket(world, actor, address, out var replacement));
        Assert.False(GridOccupantManager.TryRemoveVoxelOccupant(null, address, actor, old));
        Assert.False(GridOccupantManager.TryRemoveVoxelOccupant(world, address, actor, default));
        Assert.False(GridOccupantManager.TryRemoveVoxelOccupant(world, default, actor, old));
        Assert.False(GridOccupantManager.TryRemoveVoxelOccupant(world, address, actor, old));
        Assert.True(GridOccupantManager.TryRemoveVoxelOccupant(world, address, actor, replacement));
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public void ReplacementReentryPreservesResidentBlockerOccupantAndDiagnosticIdentity(bool cached, bool deactivate)
    {
        using GridWorld world = GridWorldTestFactory.CreateWorld();
        var row = new GridConfiguration(Vector3d.Zero, Vector3d.Right);
        Assert.True(world.TryRegisterGrid(new GridRegistrationDefinition(row, "base"), out ushort baseSlot));
        VoxelGrid bank = world.ActiveGrids[baseSlot];
        Assert.True(bank.TryGetVoxel(1, 0, 0, out Voxel occupied));
        var actor = new TestOccupant(Vector3d.Right);
        Assert.True(bank.TryAddVoxelOccupant(occupied, actor));
        var blocker = new BoundsBlocker(world, FixedBoundBox.FromMinMax(Vector3d.Zero, Vector3d.Zero), cacheCoveredVoxels: cached);
        blocker.ApplyBlockage();
        var raw = new SwiftList<GridDiagnosticCell>();
        GridDiagnostics.GetCellsInto(world, GridDiagnosticQuery.AllPhysical(), raw);
        GridDiagnosticCell retained = raw[1];
        Assert.True(world.TryRegisterGrid(new GridRegistrationDefinition(row, "old", 1), out ushort old));
        Assert.Equal(1, occupied.OccupantCount);
        Assert.False(world.TryRegisterGrid(new GridRegistrationDefinition(row, "old", 2), out _));
        var observed = new List<string>();
        bool removed = false;
        world.OnChangeCommitted += e =>
        {
            if (e.ChangeKind == GridEventKind.GridAdded && e.Name == "new")
            {
                world.PickPhysicalCell(Vector3d.Zero, out VoxelGrid active, out _);
                observed.Add(active.Name);
                removed = world.TryRemoveGrid(old);
            }
            if (e.ChangeKind == GridEventKind.GridRemoved && e.Name == "old")
            {
                world.PickPhysicalCell(Vector3d.Zero, out VoxelGrid active, out _);
                observed.Add(active.Name);
            }
        };
        Assert.True(world.TryRegisterGrid(new GridRegistrationDefinition(row, "new", 2), out ushort next));
        Assert.True(removed);
        Assert.Equal(new[] { "new", "new" }, observed);
        GridDiagnostics.GetCellsInto(world, GridDiagnosticQuery.AllPhysical(), raw);
        Assert.Equal(4, raw.Count);
        Assert.True(GridDiagnostics.TryResolvePhysicalCell(world, retained, out _, out Voxel exact));
        Assert.Same(occupied, exact);
        Assert.True(world.ActiveGrids[next].TryGetVoxel(0, 0, 0, out Voxel upper));
        Assert.True(upper.IsBlocked);
        Assert.True(world.TryRemoveGrid(next));
        Assert.Equal(GridPhysicalPickStatus.Present, world.PickPhysicalCell(Vector3d.Right, out _, out Voxel revealed));
        Assert.Same(occupied, revealed);
        Assert.True(revealed.IsOccupied);
        Assert.True(bank.TryGetVoxel(0, 0, 0, out Voxel floor));
        Assert.True(floor.IsBlocked);
        blocker.RemoveBlockage();
        Assert.False(floor.IsBlocked);
        world.Reset(deactivate);
        Assert.False(GridDiagnostics.TryResolvePhysicalCell(world, retained, out _, out _));
        Assert.Equal(GridPhysicalPickStatus.Outside, world.PickPhysicalCell(Vector3d.Zero, out _, out _));
    }
}
