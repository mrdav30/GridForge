//=======================================================================
// PlanarWalker.cs
//=======================================================================
// MIT License, Copyright (c) 2024-present David Oravsky (mrdav30)
// See LICENSE file in the project root for full license information.
//=======================================================================

using System;
using FixedMathSharp.Random;
using GridForge.Spatial;
using SwiftCollections;

namespace GridForge.Generation;

internal static class PlanarWalker
{
    private const int MaxBitmapCells = 1024;

    internal static bool IsValidDomain(int width, int length, VoxelIndex start, int targetCells)
    {
        long area = (long)width * length;
        return width > 0 && length > 0 && area <= int.MaxValue && targetCells > 0 && targetCells <= area
            && start.y == 0 && (uint)start.x < (uint)width && (uint)start.z < (uint)length;
    }

    // Decide zero-work failures before either recipe prepares its traversal scratch.
    internal static WalkerStatus? GetInitialFailure(int corridorCells, int targetCells, int maxSteps)
    {
        if (corridorCells > targetCells)
            return WalkerStatus.ExitDoesNotFit;
        if (maxSteps == 0 && targetCells > 1)
            return WalkerStatus.WorkLimitReached;
        return null;
    }

    internal static WalkerStatus Generate<TMove>(int width, int length, VoxelIndex start, int targetCells,
        int maxSteps, ReadOnlySpan<VoxelIndex> exits, int corridorCells, long connectorMoves, TMove move,
        out VoxelIndex[] floor, out int steps) where TMove : struct, IPlanarWalkerMove
    {
        floor = Array.Empty<VoxelIndex>();
        steps = 0;

        // Make even a default origin an explicitly constructed physical address.
        VoxelIndex origin = new VoxelIndex(start.x, 0, start.z);
        int area = width * length;
        if (area <= MaxBitmapCells)
        {
            Span<ulong> words = stackalloc ulong[(area + 63) / 64];
            words.Clear();
            return GenerateFloor(new BitmapFloor(length), words, width, length, origin, targetCells,
                maxSteps, exits, move, ref floor, ref steps);
        }

        if (connectorMoves + (targetCells - corridorCells) > maxSteps)
        {
            UnrecordedVisits visits = default;
            TryCarve(ref visits, Span<ulong>.Empty, width, length, origin, targetCells, maxSteps,
                exits, move, ref steps);
            return WalkerStatus.WorkLimitReached;
        }
        return GenerateFloor(new SparseFloor(), Span<ulong>.Empty, width, length, origin, targetCells,
            maxSteps, exits, move, ref floor, ref steps);
    }

    private static WalkerStatus GenerateFloor<TFloor, TMove>(TFloor carved, Span<ulong> words,
        int width, int length, VoxelIndex origin, int targetCells, int maxSteps,
        ReadOnlySpan<VoxelIndex> exits, TMove move, ref VoxelIndex[] floor, ref int steps)
        where TFloor : struct, ICarvedFloor where TMove : struct, IPlanarWalkerMove
    {
        if (!TryCarve(ref carved, words, width, length, origin, targetCells, maxSteps, exits, move, ref steps))
            return WalkerStatus.WorkLimitReached;

        floor = carved.ToSortedArray(words);
        return WalkerStatus.Complete;
    }

    private static bool TryCarve<TVisits, TMove>(ref TVisits carved, Span<ulong> words, int width,
        int length, VoxelIndex origin, int targetCells, int maxSteps, ReadOnlySpan<VoxelIndex> exits,
        TMove move, ref int steps) where TVisits : struct, IWalkerVisits where TMove : struct, IPlanarWalkerMove
    {
        carved.Add(origin, words);
        foreach (VoxelIndex exit in exits)
        {
            if (!CarveExit(ref carved, words, origin, exit, maxSteps, ref steps))
                return false;
        }

        if (carved.Count == targetCells)
            return true;
        if (steps == maxSteps)
            return false;

        DeterministicRandom random = move.CreateRandom();
        VoxelIndex position = origin;
        do
        {
            steps++;
            VoxelIndex next = move.Next(position, ref random);
            if ((uint)next.x < (uint)width && (uint)next.z < (uint)length)
            {
                position = next;
                carved.Add(position, words);
            }
        } while (carved.Count < targetCells && steps < maxSteps);
        return carved.Count == targetCells;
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
