//=======================================================================
// IPlanarWalkerMove.cs
//=======================================================================
// MIT License, Copyright (c) 2024-present David Oravsky (mrdav30)
// See LICENSE file in the project root for full license information.
//=======================================================================

using FixedMathSharp.Random;
using GridForge.Spatial;

namespace GridForge.Generation;

internal interface IPlanarWalkerMove
{
    DeterministicRandom CreateRandom();

    // Consume one work unit and return the proposed address.
    VoxelIndex Next(VoxelIndex position, ref DeterministicRandom random);
}
