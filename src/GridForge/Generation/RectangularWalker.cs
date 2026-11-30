//=======================================================================
// RectangularWalker.cs
//=======================================================================
// MIT License, Copyright (c) 2024-present David Oravsky (mrdav30)
// See LICENSE file in the project root for full license information.
//=======================================================================

using System;
using System.Runtime.CompilerServices;
using FixedMathSharp.Random;
using GridForge.Spatial;

namespace GridForge.Generation;

/// <summary>Generates a connected rectangular XZ floor with a bounded cardinal walk.</summary>
/// <remarks>Generation uses grid-local indices. The host chooses the world placement, cell metrics,
/// and which completed floors to register. Adjacent X sectors must agree on seed, recipe version,
/// Z extent, Z alignment and the shared opening.</remarks>
public static class RectangularWalker
{
    /// <summary>The version of the stream keys, connector rules and movement order used by this recipe.</summary>
    /// <value>The recipe version supplied by the running library.</value>
    public static int AlgorithmVersion => 1;

    /// <summary>Carves required exits from the start, then walks from the start until the unique floor target is met.</summary>
    /// <param name="worldSeed">Seed shared by the regions, including zero.</param>
    /// <param name="sectorX">Durable signed X address of this region, independent of its resident grid slot.</param>
    /// <param name="width">Positive local X extent in cells. Width times length must fit an Int32.</param>
    /// <param name="length">Positive local Z extent in cells.</param>
    /// <param name="start">In-bounds starting cell on local layer zero. The start counts toward the target and costs no moves.</param>
    /// <param name="targetCells">Exact number of unique floor cells, from one through the domain area, including exit corridors.</param>
    /// <param name="maxSteps">Nonnegative shared budget for connector moves and walker attempts. Revisits and rejected boundary moves consume a step.</param>
    /// <param name="exits">Required west and/or east openings. Each corresponding neighbor key must fit a signed Int64.</param>
    /// <param name="floor">On completion, a caller-owned array of distinct cells in <see cref="VoxelIndex.CompareTo(VoxelIndex)"/> order. Empty on failure.</param>
    /// <param name="steps">Number of attempted moves. Zero on invalid settings or an oversized required corridor, and exactly the budget if exhausted.</param>
    /// <returns>The outcome of generation. Only <see cref="WalkerStatus.Complete"/> provides a floor for publication.</returns>
    public static WalkerStatus Generate(ulong worldSeed, long sectorX, int width, int length,
        VoxelIndex start, int targetCells, int maxSteps, WalkerExits exits, out VoxelIndex[] floor, out int steps)
    {
        if (!PlanarWalker.IsValidDomain(width, length, start, targetCells) || maxSteps < 0 || !AreValidExits(exits, sectorX))
        {
            floor = Array.Empty<VoxelIndex>();
            steps = 0;
            return WalkerStatus.InvalidSettings;
        }

        VoxelIndex west = start;
        VoxelIndex east = start;
        if ((exits & WalkerExits.West) != 0)
            west = new VoxelIndex(0, 0, ExitRow(worldSeed, sectorX - 1, length));
        if ((exits & WalkerExits.East) != 0)
            east = new VoxelIndex(width - 1, 0, ExitRow(worldSeed, sectorX, length));
        // Both connectors share the start column; their horizontal arms never overlap.
        int firstRow = Math.Min(start.z, Math.Min(west.z, east.z));
        int lastRow = Math.Max(start.z, Math.Max(west.z, east.z));
        int corridorCells = lastRow - firstRow + 1 + (east.x - west.x);
        if (PlanarWalker.GetInitialFailure(corridorCells, targetCells, maxSteps) is WalkerStatus failure)
        {
            floor = Array.Empty<VoxelIndex>();
            steps = 0;
            return failure;
        }

        long connectorMoves = (long)Math.Abs(west.z - start.z) + Math.Abs(east.z - start.z) + (east.x - west.x);
        ReadOnlySpan<VoxelIndex> endpoints = stackalloc VoxelIndex[] { west, east };
        CardinalMove move = new CardinalMove(worldSeed, sectorX);
        return PlanarWalker.Generate(width, length, start, targetCells, maxSteps, endpoints,
            corridorCells, connectorMoves, move, out floor, out steps);
    }

    private static bool AreValidExits(WalkerExits exits, long sectorX) =>
        (exits & ~(WalkerExits.West | WalkerExits.East)) == 0
        && (sectorX != long.MinValue || (exits & WalkerExits.West) == 0)
        && (sectorX != long.MaxValue || (exits & WalkerExits.East) == 0);

    private static int ExitRow(ulong seed, long lowerSector, int length)
    {
        DeterministicRandom edge = DeterministicRandom.FromWorldFeature(seed, 2, unchecked((ulong)lowerSector));
        // One word per shared edge, including lengths which are not powers of two.
        return (int)(edge.NextU64() % (uint)length);
    }

    private readonly struct CardinalMove : IPlanarWalkerMove
    {
        private readonly ulong _seed;
        private readonly long _sectorX;

        public CardinalMove(ulong seed, long sectorX)
        {
            _seed = seed;
            _sectorX = sectorX;
        }

        public DeterministicRandom CreateRandom() => DeterministicRandom.FromWorldFeature(_seed, 1, unchecked((ulong)_sectorX));

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public VoxelIndex Next(VoxelIndex position, ref DeterministicRandom random)
        {
            switch (random.Next(4))
            {
                case 0: position.x--; break;
                case 1: position.x++; break;
                case 2: position.z--; break;
                default: position.z++; break;
            }
            return position;
        }
    }
}
