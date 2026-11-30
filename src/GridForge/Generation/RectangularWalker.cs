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
    private const int MaxBitmapCells = 1024;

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
        int corridorCells = lastRow - firstRow + 1 + (east.x - west.x);
        if (corridorCells > targetCells)
            return WalkerStatus.ExitDoesNotFit;

        int area = width * length;
        if (area <= MaxBitmapCells)
        {
            Span<ulong> words = stackalloc ulong[(area + 63) / 64];
            words.Clear();
            return GenerateFloor(new BitmapFloor(length), words, worldSeed, sectorX, width, length, origin,
                west, east, targetCells, maxSteps, ref floor, ref steps);
        }

        // Each connector starts at the origin, so both vertical legs charge any shared moves.
        // After the connectors, each additional cell needs at least one more attempt.
        long connectorMoves = (long)Math.Abs(west.z - origin.z) + Math.Abs(east.z - origin.z) + (east.x - west.x);
        if (connectorMoves + (targetCells - corridorCells) > maxSteps)
        {
            UnrecordedVisits visits = default;
            TryCarve(ref visits, Span<ulong>.Empty, worldSeed, sectorX, width, length, origin,
                west, east, targetCells, maxSteps, ref steps);
            return WalkerStatus.WorkLimitReached;
        }
        return GenerateFloor(new SparseFloor(), Span<ulong>.Empty, worldSeed, sectorX, width, length, origin,
            west, east, targetCells, maxSteps, ref floor, ref steps);
    }

    private static WalkerStatus GenerateFloor<TFloor>(TFloor carved, Span<ulong> words, ulong worldSeed,
        long sectorX, int width, int length, VoxelIndex origin, VoxelIndex west, VoxelIndex east,
        int targetCells, int maxSteps, ref VoxelIndex[] floor, ref int steps) where TFloor : struct, ICarvedFloor
    {
        if (!TryCarve(ref carved, words, worldSeed, sectorX, width, length, origin, west, east,
            targetCells, maxSteps, ref steps))
            return WalkerStatus.WorkLimitReached;

        floor = carved.ToSortedArray(words);
        return WalkerStatus.Complete;
    }

    private static bool TryCarve<TVisits>(ref TVisits carved, Span<ulong> words, ulong worldSeed,
        long sectorX, int width, int length, VoxelIndex origin, VoxelIndex west, VoxelIndex east,
        int targetCells, int maxSteps, ref int steps) where TVisits : struct, IWalkerVisits
    {
        carved.Add(origin, words);
        if (!CarveExit(ref carved, words, origin, west, maxSteps, ref steps) ||
            !CarveExit(ref carved, words, origin, east, maxSteps, ref steps))
            return false;

        DeterministicRandom walker = DeterministicRandom.FromWorldFeature(worldSeed, 1, unchecked((ulong)sectorX));
        Walk(ref carved, words, origin, width, length, targetCells, maxSteps, ref walker, ref steps);
        return carved.Count == targetCells;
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

    private static void Walk<TFloor>(ref TFloor carved, Span<ulong> words, VoxelIndex position, int width, int length,
        int targetCells, int maxSteps, ref DeterministicRandom walker, ref int steps) where TFloor : struct, IWalkerVisits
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
                carved.Add(position, words);
            }
        }
    }

    private static int ExitRow(ulong seed, long lowerSector, int length)
    {
        DeterministicRandom edge = DeterministicRandom.FromWorldFeature(seed, 2, unchecked((ulong)lowerSector));
        // One word per shared edge, including lengths which are not powers of two.
        return (int)(edge.NextU64() % (uint)length);
    }

    private static bool CarveExit<TFloor>(ref TFloor carved, Span<ulong> words, VoxelIndex position,
        VoxelIndex exit, int maxSteps, ref int steps) where TFloor : struct, IWalkerVisits
    {
        while (position.z != exit.z && steps < maxSteps)
        {
            position.z += Math.Sign(exit.z - position.z);
            carved.Add(position, words);
            steps++;
        }
        while (position.x != exit.x && steps < maxSteps)
        {
            position.x += Math.Sign(exit.x - position.x);
            carved.Add(position, words);
            steps++;
        }
        return position == exit;
    }

    // The value types specialize the visit operation once for the entire walk.
    // Passing the stack span separately also supports the netstandard2.1 target.
    private interface IWalkerVisits
    {
        int Count { get; }
        void Add(VoxelIndex cell, Span<ulong> words);
    }

    private interface ICarvedFloor : IWalkerVisits
    {
        VoxelIndex[] ToSortedArray(Span<ulong> words);
    }

    // Completion is provably impossible. Count stays below the positive target while
    // the ordinary traversal still charges connector moves and draws random proposals.
    private readonly struct UnrecordedVisits : IWalkerVisits
    {
        public int Count => 0;
        public void Add(VoxelIndex cell, Span<ulong> words) { }
    }

    private readonly struct SparseFloor : ICarvedFloor
    {
        private readonly SwiftHashSet<VoxelIndex> _cells;

        public SparseFloor() => _cells = new SwiftHashSet<VoxelIndex>();

        public int Count => _cells.Count;
        public void Add(VoxelIndex cell, Span<ulong> words) => _cells.Add(cell);

        public VoxelIndex[] ToSortedArray(Span<ulong> words)
        {
            VoxelIndex[] floor = new VoxelIndex[Count];
            _cells.CopyTo(floor, 0);
            Array.Sort(floor);
            return floor;
        }
    }

    private struct BitmapFloor : ICarvedFloor
    {
        private readonly int _length;
        public int Count { get; private set; }

        public BitmapFloor(int length)
        {
            _length = length;
            Count = 0;
        }

        public void Add(VoxelIndex cell, Span<ulong> words)
        {
            // All cells lie on layer zero. X-major addresses follow VoxelIndex.CompareTo.
            int address = cell.x * _length + cell.z;
            ref ulong word = ref words[address >> 6];
            ulong mask = 1UL << (address & 63);
            if ((word & mask) == 0)
            {
                word |= mask;
                Count++;
            }
        }

        public readonly VoxelIndex[] ToSortedArray(Span<ulong> words)
        {
            VoxelIndex[] floor = new VoxelIndex[Count];
            int written = 0;
            for (int i = 0; i < words.Length; i++)
            {
                ulong bits = words[i];
                for (int address = i * 64; bits != 0; address++, bits >>= 1)
                {
                    if ((bits & 1UL) != 0)
                        floor[written++] = new VoxelIndex(address / _length, 0, address % _length);
                }
            }
            return floor;
        }
    }
}
