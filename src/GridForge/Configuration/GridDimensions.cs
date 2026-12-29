//=======================================================================
// GridDimensions.cs
//=======================================================================
// MIT License, Copyright (c) 2024-present David Oravsky (mrdav30)
// See LICENSE file in the project root for full license information.
//=======================================================================

using System;
using System.Text.Json.Serialization;
using GridForge.Spatial;
using MemoryPack;

namespace GridForge.Configuration;

/// <summary>Counts along the three local axes of a grid, storage map or scan cell.</summary>
/// <remarks>Hex prisms use Q, layer and R in that order. Grid normalization checks positive counts.</remarks>
[Serializable]
[MemoryPackable]
public readonly partial record struct GridDimensions
{
    /// <summary>Addresses along X or axial Q.</summary>
    public int X { get; }

    /// <summary>Vertical layers.</summary>
    public int Y { get; }

    /// <summary>Addresses along Z or axial R.</summary>
    public int Z { get; }

    /// <summary>Uses the same count on every axis.</summary>
    /// <param name="size">The number of addresses per axis.</param>
    public GridDimensions(int size) : this(size, size, size) { }

    /// <summary>Sets the three positive address counts. Grid normalization validates them.</summary>
    /// <param name="x">X or Q count.</param>
    /// <param name="y">Layer count.</param>
    /// <param name="z">Z or R count.</param>
    [JsonConstructor]
    public GridDimensions(int x, int y, int z) => (X, Y, Z) = (x, y, z);

    // Round up independently. Adding size - 1 before division could overflow.
    internal GridDimensions GroupedBy(GridDimensions size) =>
        new((X - 1) / size.X + 1, (Y - 1) / size.Y + 1, (Z - 1) / size.Z + 1);

    internal bool Contains(int x, int y, int z) =>
        (uint)x < (uint)X && (uint)y < (uint)Y && (uint)z < (uint)Z;

    internal int GetKey(int x, int y, int z) =>
        Contains(x, y, z) ? x + X * (y + Y * z) : -1;

    internal (int x, int y, int z) Project(VoxelIndex index) =>
        (index.x / X, index.y / Y, index.z / Z);
}
