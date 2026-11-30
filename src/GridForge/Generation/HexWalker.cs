//=======================================================================
// HexWalker.cs
//=======================================================================
// MIT License, Copyright (c) 2024-present David Oravsky (mrdav30)
// See LICENSE file in the project root for full license information.
//=======================================================================

using System;
using FixedMathSharp.Random;
using GridForge.Spatial;

namespace GridForge.Generation;

/// <summary>Generates a connected floor on layer zero of an axial hex grid.</summary>
/// <remarks>Q and R map to the X and Z fields of a local voxel index. Pointy-top and flat-top
/// grids use the same recipe. Adjacent sectors must agree on the seed, version, signed sector addresses
/// and tangent extent, request the same shared boundary, and align on a common normalized hex lattice.</remarks>
public static class HexWalker
{
    private const ulong QEdgeFeature = 4;
    private const ulong REdgeFeature = 5;

    /// <summary>The version of this hex recipe's key derivation, connectors and direction order.</summary>
    /// <value>The hex walker recipe version supplied by the running library.</value>
    public static int AlgorithmVersion => 1;

    /// <summary>Carves the selected exits and walks from the start to reach an exact unique-cell target.</summary>
    /// <param name="worldSeed">World seed shared by adjacent regions, including zero.</param>
    /// <param name="sectorQ">Durable signed Q sector address.</param>
    /// <param name="sectorR">Durable signed R sector address.</param>
    /// <param name="width">Positive Q extent in cells. Width times length must fit an Int32.</param>
    /// <param name="length">Positive R extent in cells.</param>
    /// <param name="start">In-bounds local address on layer zero. The start counts as one free cell.</param>
    /// <param name="targetCells">Exact number of distinct cells including the start and required connectors.</param>
    /// <param name="maxSteps">Nonnegative shared limit on connector moves and raw interior random words.</param>
    /// <param name="exits">Requested axial boundaries. Each outward neighbor address must fit a signed Int64.</param>
    /// <param name="floor">On success, caller-owned distinct cells sorted by Q, then R. Empty on failure.</param>
    /// <param name="steps">Connector moves plus interior words consumed, including rejected words, boundary
    /// attempts and revisits. Zero on invalid settings or oversized connectors. Exactly the budget on exhaustion.</param>
    /// <returns>The generation outcome. Only <see cref="WalkerStatus.Complete"/> provides a publishable floor.</returns>
    public static WalkerStatus Generate(ulong worldSeed, long sectorQ, long sectorR, int width, int length,
        VoxelIndex start, int targetCells, int maxSteps, HexWalkerExits exits, out VoxelIndex[] floor, out int steps)
    {
        if (!PlanarWalker.IsValidDomain(width, length, start, targetCells) || maxSteps < 0 || !AreValidExits(exits, sectorQ, sectorR))
        {
            floor = Array.Empty<VoxelIndex>();
            steps = 0;
            return WalkerStatus.InvalidSettings;
        }

        ulong localSeed = AddressSeed(worldSeed, sectorQ, sectorR);
        Span<VoxelIndex> endpoints = stackalloc VoxelIndex[4];
        int count = 0;
        if ((exits & HexWalkerExits.QNegative) != 0)
            endpoints[count++] = new VoxelIndex(0, 0, Tangent(AddressSeed(worldSeed, sectorQ - 1, sectorR), QEdgeFeature, length));
        if ((exits & HexWalkerExits.QPositive) != 0)
            endpoints[count++] = new VoxelIndex(width - 1, 0, Tangent(localSeed, QEdgeFeature, length));
        if ((exits & HexWalkerExits.RNegative) != 0)
            endpoints[count++] = new VoxelIndex(Tangent(AddressSeed(worldSeed, sectorQ, sectorR - 1), REdgeFeature, width), 0, 0);
        if ((exits & HexWalkerExits.RPositive) != 0)
            endpoints[count++] = new VoxelIndex(Tangent(localSeed, REdgeFeature, width), 0, length - 1);

        ReadOnlySpan<VoxelIndex> required = endpoints.Slice(0, count);
        int corridorCells = CountCorridors(start, required, out long connectorMoves);
        if (PlanarWalker.GetInitialFailure(corridorCells, targetCells, maxSteps) is WalkerStatus failure)
        {
            floor = Array.Empty<VoxelIndex>();
            steps = 0;
            return failure;
        }

        HexWalkerMove move = new HexWalkerMove(localSeed);
        return PlanarWalker.Generate(width, length, start, targetCells, maxSteps, required,
            corridorCells, connectorMoves, move, out floor, out steps);
    }

    private static ulong AddressSeed(ulong seed, long q, long r) =>
        DeterministicRandom.FromWorldFeature(seed, unchecked((ulong)q), unchecked((ulong)r)).NextU64();

    private static int Tangent(ulong addressSeed, ulong feature, int extent) =>
        (int)(DeterministicRandom.FromWorldFeature(addressSeed, feature).NextU64() % (uint)extent);

    private static bool AreValidExits(HexWalkerExits exits, long q, long r) =>
        (exits & ~(HexWalkerExits.QNegative | HexWalkerExits.QPositive | HexWalkerExits.RNegative | HexWalkerExits.RPositive)) == 0
        && (q != long.MinValue || (exits & HexWalkerExits.QNegative) == 0)
        && (q != long.MaxValue || (exits & HexWalkerExits.QPositive) == 0)
        && (r != long.MinValue || (exits & HexWalkerExits.RNegative) == 0)
        && (r != long.MaxValue || (exits & HexWalkerExits.RPositive) == 0);

    private static int CountCorridors(VoxelIndex start, ReadOnlySpan<VoxelIndex> exits, out long moves)
    {
        // All R legs share the start column. At each exit row, count only the new
        // portion of its Q arm, including when multiple boundaries meet at a corner.
        int minR = start.z, maxR = start.z, armCells = 0;
        moves = 0;
        for (int i = 0; i < exits.Length; i++)
        {
            VoxelIndex exit = exits[i];
            minR = Math.Min(minR, exit.z);
            maxR = Math.Max(maxR, exit.z);
            moves += (long)Math.Abs(exit.x - start.x) + Math.Abs(exit.z - start.z);
            int minQ = start.x, maxQ = start.x;
            for (int j = 0; j < i; j++)
            {
                if (exits[j].z == exit.z)
                {
                    minQ = Math.Min(minQ, exits[j].x);
                    maxQ = Math.Max(maxQ, exits[j].x);
                }
            }
            armCells += Math.Max(0, minQ - exit.x) + Math.Max(0, exit.x - maxQ);
        }
        return maxR - minR + 1 + armCells;
    }
}
