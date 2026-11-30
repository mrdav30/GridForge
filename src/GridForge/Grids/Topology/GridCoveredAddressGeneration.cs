//=======================================================================
// GridCoveredAddressGeneration.cs
//=======================================================================
// MIT License, Copyright (c) 2024-present David Oravsky (mrdav30)
// See LICENSE file in the project root for full license information.
//=======================================================================

using System;
using GridForge.Configuration;

namespace GridForge.Grids.Topology;

/// <summary>
/// Identifies an eligible grid generation within the world that produced it. Retain the world token with this descriptor across calls.
/// </summary>
public readonly struct GridCoveredAddressGeneration : IComparable<GridCoveredAddressGeneration>
{
    /// <summary>The normalized geometry key.</summary>
    /// <value>The normalized geometry key.</value>
    public GridConfigurationKey ConfigurationKey { get; }

    /// <summary>The recyclable world-local grid slot.</summary>
    /// <value>The recyclable world-local grid slot.</value>
    public ushort GridIndex { get; }

    /// <summary>The exact world-local grid allocation identity.</summary>
    /// <value>The exact world-local grid allocation identity.</value>
    public long GridSpawnToken { get; }

    /// <summary>The last committed sequence applied to this grid generation.</summary>
    /// <value>The last committed sequence applied to this grid generation.</value>
    public ulong GridLastChangeSequence { get; }

    /// <summary>Initializes an exact eligible grid-generation identity.</summary>
    /// <param name="configurationKey">The normalized geometry key.</param>
    /// <param name="gridIndex">The recyclable world-local grid slot.</param>
    /// <param name="gridSpawnToken">The exact world-local grid allocation identity.</param>
    /// <param name="gridLastChangeSequence">The last committed sequence applied to this grid generation.</param>
    public GridCoveredAddressGeneration(
        GridConfigurationKey configurationKey,
        ushort gridIndex,
        long gridSpawnToken,
        ulong gridLastChangeSequence)
    {
        ConfigurationKey = configurationKey;
        GridIndex = gridIndex;
        GridSpawnToken = gridSpawnToken;
        GridLastChangeSequence = gridLastChangeSequence;
    }

    /// <summary>
    /// Compares normalized geometry, then live slot. Eligible inputs must be strictly ascending by this order.
    /// </summary>
    /// <param name="other">The value to compare.</param>
    /// <returns>Zero when both geometry and slot match. Generation and revision are validated separately.</returns>
    public int CompareTo(GridCoveredAddressGeneration other) =>
        GridConfigurationKey.CompareRegistrations(ConfigurationKey, GridIndex, other.ConfigurationKey, other.GridIndex);
}
