//=======================================================================
// GridConfiguration.cs
//=======================================================================
// MIT License, Copyright (c) 2024-present David Oravsky (mrdav30)
// See LICENSE file in the project root for full license information.
//=======================================================================

using System;
using System.Text.Json.Serialization;
using FixedMathSharp;
using GridForge.Grids.Topology;
using GridForge.Spatial;
using MemoryPack;
using SwiftCollections.Utility;

namespace GridForge.Configuration;

/// <summary>
/// Describes the bounds, topology and layout of a grid before registration.
/// </summary>
/// <remarks>Construction orders both corners, resolves default rectangular metrics and uses
/// <see cref="GridLayout.Default"/> when layout is omitted. Hex grids require explicit metrics.
/// Default struct values bypass construction and fail normalization. JSON uses the normalizing
/// constructor. Standard MemoryPack restores recorded fields. Validate restored data before use.</remarks>
[Serializable]
[MemoryPackable(GenerateType.VersionTolerant)]
public readonly partial struct GridConfiguration
{
    #region Properties

    /// <summary>
    /// The minimum boundary of the grid in world coordinates.
    /// </summary>
    [JsonInclude]
    [MemoryPackOrder(0)]
    public readonly Vector3d BoundsMin;

    /// <summary>
    /// The maximum boundary of the grid in world coordinates.
    /// </summary>
    [JsonInclude]
    [MemoryPackOrder(1)]
    public readonly Vector3d BoundsMax;

    /// <summary>
    /// The cell topology used by this grid. Rectangular-prism grids interpret
    /// <see cref="VoxelIndex"/> as local X/Y/Z coordinates; hex-prism grids
    /// interpret it as axial Q, vertical layer, and axial R.
    /// </summary>
    [JsonInclude]
    [MemoryPackOrder(3)]
    public readonly GridTopologyKind TopologyKind;

    /// <summary>
    /// The deterministic cell geometry used by this grid's topology.
    /// Rectangular-prism metrics define cell width, layer height, and length.
    /// Hex-prism metrics define horizontal radius, layer height, and orientation.
    /// </summary>
    [JsonInclude]
    [MemoryPackOrder(4)]
    public readonly GridTopologyMetrics TopologyMetrics;

    /// <summary>
    /// The storage and scan settings used for this grid.
    /// </summary>
    // Retire former sizing and storage slots 2, 5, 6 and 7.
    [JsonInclude]
    [JsonIgnore(Condition = JsonIgnoreCondition.Never)]
    [MemoryPackOrder(8)]
    public readonly GridLayout Layout;

    /// <summary>
    /// The center point of the grid's bounding volume.
    /// </summary>
    /// <value>The center point of the grid's bounding volume.</value>
    [JsonIgnore]
    [MemoryPackIgnore]
    public readonly Vector3d GridCenter => Vector3d.Midpoint(BoundsMin, BoundsMax);

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of <see cref="GridConfiguration"/> with the specified bounds, topology and layout.
    /// Ensures that <see cref="BoundsMin"/> is always less than or equal to <see cref="BoundsMax"/>.
    /// </summary>
    /// <param name="boundsMin">The first world-space bounds corner. Each component is ordered with boundsMax; supplied values are not mutated.</param>
    /// <param name="boundsMax">The opposite world-space bounds corner, ordered per component with boundsMin.</param>
    /// <param name="topologyKind">The topology kind used by the grid. Defaults to rectangular-prism.</param>
    /// <param name="topologyMetrics">Cell geometry in world units. Default resolves unit rectangular metrics. Hex configurations require explicit positive radius and layer height; nondefault values are stored until validation.</param>
    public GridConfiguration(
        Vector3d boundsMin,
        Vector3d boundsMax,
        GridTopologyKind topologyKind = GridTopologyKind.RectangularPrism,
        GridTopologyMetrics topologyMetrics = default)
        : this(boundsMin, boundsMax, GridLayout.Default, topologyKind, topologyMetrics) { }

    /// <summary>Creates a grid with an explicit storage and scan layout.</summary>
    /// <param name="boundsMin">First world-space corner.</param>
    /// <param name="boundsMax">Opposite world-space corner.</param>
    /// <param name="layout">Storage and scan settings, validated at normalization.</param>
    /// <param name="topologyKind">The topology of the grid.</param>
    /// <param name="topologyMetrics">Cell geometry in world units.</param>
    /// <exception cref="ArgumentNullException">The explicit layout is missing.</exception>
    [JsonConstructor]
    public GridConfiguration(
        Vector3d boundsMin,
        Vector3d boundsMax,
        GridLayout layout,
        GridTopologyKind topologyKind = GridTopologyKind.RectangularPrism,
        GridTopologyMetrics topologyMetrics = default)
        : this(layout ?? throw new ArgumentNullException(nameof(layout)), Vector3d.Min(boundsMin, boundsMax), Vector3d.Max(boundsMin, boundsMax),
            topologyKind, topologyMetrics == default ? GridTopologyMetrics.Normalize(topologyKind, topologyMetrics) : topologyMetrics)
    {
        if (boundsMin > boundsMax)
            GridForgeLogger.Channel.Warn($"GridMin was greater than GridMax, auto-correcting values.");
    }

    // Binary restoration preserves missing layout and unordered corners until admission.
    [MemoryPackConstructor]
    private GridConfiguration(GridLayout layout, Vector3d boundsMin, Vector3d boundsMax,
        GridTopologyKind topologyKind, GridTopologyMetrics topologyMetrics)
    {
        BoundsMin = boundsMin;
        BoundsMax = boundsMax;
        TopologyKind = topologyKind;
        TopologyMetrics = topologyMetrics;
        Layout = layout;
    }

    #endregion

    /// <summary>
    /// Creates an exact identity key for this configuration's current bounds.
    /// </summary>
    /// <remarks>Use <see cref="TryNormalize"/> before deriving a normalized bounds key.</remarks>
    /// <returns>An exact copy of the current bounds as a key, without additional snapping.</returns>
    public readonly BoundsKey ToBoundsKey() => new(BoundsMin, BoundsMax);

    /// <summary>
    /// Creates an exact identity key for this configuration's current bounds and topology.
    /// </summary>
    /// <remarks>Use the descriptor from <see cref="TryNormalize"/> for a normalized geometry key. Multiple named registrations can share that key.</remarks>
    /// <returns>An exact bounds/topology key. Layout is excluded.</returns>
    public readonly GridConfigurationKey ToGridKey() =>
        new(BoundsMin, BoundsMax, TopologyKind, TopologyMetrics);

    /// <summary>
    /// Validates and normalizes this configuration without registering a live grid.
    /// </summary>
    /// <param name="descriptor">
    /// The normalized configuration, exact binding key, dimensions, and local-index validator.
    /// </param>
    /// <returns>
    /// True when the topology, dimensions and layout are supported; otherwise false and
    /// <paramref name="descriptor"/> is default.
    /// </returns>
    /// <remarks>
    /// The normalized address count must fit a positive Int32. On rectangular axes
    /// and the vertical hex axis, both outward-snapped cell centers and their
    /// difference must fit Fixed64. Complete cell prisms have separate geometry limits.
    /// Hex horizontal admission checks the quantized basis, inverse axial range,
    /// farthest center offset and its translation into the world frame.
    /// Hex orientation enum values are not exhaustively validated here.
    /// No grid is registered or physical voxels materialized.
    /// </remarks>
    public readonly bool TryNormalize(out NormalizedGridConfiguration descriptor)
    {
        descriptor = default;
        if (Layout == null || !GridTopologyFactory.TryCreate(this, out IGridTopology? topology))
            return false;

        // Binary restoration can bypass the constructor's component-wise ordering.
        GridDimensions dimensions = topology!.NormalizeConfiguration(
            Vector3d.Min(BoundsMin, BoundsMax),
            Vector3d.Max(BoundsMin, BoundsMax),
            out Vector3d boundsMin,
            out Vector3d boundsMax);

        if (dimensions.X <= 0 || dimensions.Y <= 0 || dimensions.Z <= 0)
        {
            GridForgeLogger.Channel.Warn($"Grid dimensions must define a positive voxel address space.");
            return false;
        }

        long layerSize = (long)dimensions.X * dimensions.Y;
        if (layerSize > int.MaxValue || layerSize * dimensions.Z > int.MaxValue)
        {
            GridForgeLogger.Channel.Warn($"Grid dimensions exceed the supported int voxel address space.");
            return false;
        }

        if (!Layout.IsValid(dimensions))
            return false;

        GridConfiguration normalizedConfiguration = new(boundsMin, boundsMax, Layout, TopologyKind, TopologyMetrics);
        descriptor = new NormalizedGridConfiguration(normalizedConfiguration, topology, dimensions);
        return true;
    }

    /// <summary>Computes a hash of the equality components.</summary>
    /// <returns>A hash for lookup; collisions are possible and equality remains authoritative.</returns>
    public override readonly int GetHashCode()
    {
        int hash = SwiftHashTools.CombineHashCodes(BoundsMin.GetHashCode(), BoundsMax.GetHashCode());
        hash = SwiftHashTools.CombineHashCodes(hash, TopologyKind.GetHashCode());
        return SwiftHashTools.CombineHashCodes(hash, TopologyMetrics.GetHashCode());
    }
}
