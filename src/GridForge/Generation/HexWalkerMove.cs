//=======================================================================
// HexWalkerMove.cs
//=======================================================================
// MIT License, Copyright (c) 2024-present David Oravsky (mrdav30)
// See LICENSE file in the project root for full license information.
//=======================================================================

using System.Runtime.CompilerServices;
using FixedMathSharp.Random;
using GridForge.Spatial;

namespace GridForge.Generation;

internal readonly struct HexWalkerMove : IPlanarWalkerMove
{
    private const ulong InteriorFeature = 3;
    private readonly ulong _addressSeed;

    internal HexWalkerMove(ulong addressSeed) => _addressSeed = addressSeed;

    public DeterministicRandom CreateRandom() => DeterministicRandom.FromWorldFeature(_addressSeed, InteriorFeature);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public VoxelIndex Next(VoxelIndex position, ref DeterministicRandom random) => FromWord(position, random.NextU64());

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static VoxelIndex FromWord(VoxelIndex position, ulong word)
    {
        // 2^64 mod 6 is four. A rejected word spends this attempt at the current cell.
        if (word < 4)
            return position;

        HexDirection direction = HexDirectionUtility.Planar[(int)(word % 6)];
        VoxelIndex offset = HexDirectionUtility.GetOffset(direction);
        position.x += offset.x;
        position.z += offset.z;
        return position;
    }
}
