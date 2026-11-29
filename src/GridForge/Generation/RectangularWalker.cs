//=======================================================================
// RectangularWalker.cs
//=======================================================================
// MIT License, Copyright (c) 2024-present David Oravsky (mrdav30)
// See LICENSE file in the project root for full license information.
//=======================================================================

using System;
using FixedMathSharp.Random;
using GridForge.Spatial;
using SwiftCollections;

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
        floor = Array.Empty<VoxelIndex>();
        steps = 0;
        if (!IsValidDomain(width, length, start, targetCells) || maxSteps < 0)
            return WalkerStatus.InvalidSettings;

        if (!AreValidExits(exits, sectorX))
            return WalkerStatus.InvalidSettings;

        VoxelIndex origin = new VoxelIndex(start.x, 0, start.z);
        VoxelIndex west = origin;
        VoxelIndex east = origin;
        if ((exits & WalkerExits.West) != 0)
            west = new VoxelIndex(0, 0, ExitRow(worldSeed, sectorX - 1, length));
        if ((exits & WalkerExits.East) != 0)
            east = new VoxelIndex(width - 1, 0, ExitRow(worldSeed, sectorX, length));
        // Both connectors share the start column; their horizontal arms never overlap.
        int firstRow = Math.Min(start.z, Math.Min(west.z, east.z));
        int lastRow = Math.Max(start.z, Math.Max(west.z, east.z));
        if (lastRow - firstRow + 1 + (east.x - west.x) > targetCells)
            return WalkerStatus.ExitDoesNotFit;

        SwiftHashSet<VoxelIndex> carved = new SwiftHashSet<VoxelIndex> { origin };
        if (!CarveExit(carved, origin, west, maxSteps, ref steps) ||
            !CarveExit(carved, origin, east, maxSteps, ref steps))
            return WalkerStatus.WorkLimitReached;

        DeterministicRandom walker = DeterministicRandom.FromWorldFeature(worldSeed, 1, unchecked((ulong)sectorX));
        Walk(carved, origin, width, length, targetCells, maxSteps, ref walker, ref steps);
        if (carved.Count < targetCells)
            return WalkerStatus.WorkLimitReached;

        floor = new VoxelIndex[carved.Count];
        carved.CopyTo(floor, 0);
        Array.Sort(floor);
        return WalkerStatus.Complete;
    }

    private static bool IsValidDomain(int width, int length, VoxelIndex start, int targetCells)
    {
        long area = (long)width * length;
        return width > 0 && length > 0 && area <= int.MaxValue && targetCells > 0 && targetCells <= area
            && start.y == 0 && (uint)start.x < (uint)width && (uint)start.z < (uint)length;
    }

    private static bool AreValidExits(WalkerExits exits, long sectorX) =>
        (exits & ~(WalkerExits.West | WalkerExits.East)) == 0
        && (sectorX != long.MinValue || (exits & WalkerExits.West) == 0)
        && (sectorX != long.MaxValue || (exits & WalkerExits.East) == 0);

    private static void Walk(SwiftHashSet<VoxelIndex> carved, VoxelIndex position, int width, int length,
        int targetCells, int maxSteps, ref DeterministicRandom walker, ref int steps)
    {
        while (carved.Count < targetCells && steps < maxSteps)
        {
            steps++;
            VoxelIndex next = position;
            switch (walker.Next(4))
            {
                case 0: next.x--; break;
                case 1: next.x++; break;
                case 2: next.z--; break;
                default: next.z++; break;
            }
            if ((uint)next.x < (uint)width && (uint)next.z < (uint)length)
            {
                position = next;
                carved.Add(position);
            }
        }
    }

    private static int ExitRow(ulong seed, long lowerSector, int length)
    {
        DeterministicRandom edge = DeterministicRandom.FromWorldFeature(seed, 2, unchecked((ulong)lowerSector));
        // One word per shared edge, including lengths which are not powers of two.
        return (int)(edge.NextU64() % (uint)length);
    }

    private static bool CarveExit(SwiftHashSet<VoxelIndex> carved, VoxelIndex position,
        VoxelIndex exit, int maxSteps, ref int steps)
    {
        while (position.z != exit.z && steps < maxSteps)
        {
            position.z += Math.Sign(exit.z - position.z);
            carved.Add(position);
            steps++;
        }
        while (position.x != exit.x && steps < maxSteps)
        {
            position.x += Math.Sign(exit.x - position.x);
            carved.Add(position);
            steps++;
        }
        return position == exit;
    }
}
