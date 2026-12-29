//=======================================================================
// GridConfiguration.cs
//=======================================================================
// MIT License, Copyright (c) 2024-present David Oravsky (mrdav30)
// See LICENSE file in the project root for full license information.
//=======================================================================

using System;
using System.Text.Json.Serialization;
using FixedMathSharp;
using GridForge.Grids.Storage;
using GridForge.Grids.Topology;
using GridForge.Spatial;
using MemoryPack;
using SwiftCollections.Utility;

namespace GridForge.Configuration;

/// <summary>
/// Defines the configuration parameters for a grid, including boundaries, topology, storage, and scan cell size.
/// Used to describe grid properties before a world normalizes and registers the grid.
/// </summary>
/// <remarks>An explicitly constructed configuration orders bounds per component, replaces nonpositive scan-cell sizes with 8, and resolves default metrics to unit edges for rectangular topology. Hex topology requires explicit positive radius and layer height. <c>default(GridConfiguration)</c> and parameterless struct construction bypass that initialization: scan-cell size and metrics remain zero, and normalization fails. System.Text.Json restoration uses this type's normalizing constructor. Standard MemoryPack restores the recorded field values without normalizing them. In particular, a serialized default value restores with scan-cell size 8 and unit rectangular metrics through JSON, but retains zero fields through MemoryPack. Neither restore path registers a live grid; validate and normalize restored input explicitly.</remarks>
[Serializable]
[MemoryPackable(GenerateType.VersionTolerant)]
public readonly partial struct GridConfiguration
{
    /// <summary>
    /// The default size of each scan cell.
    /// </summary>
    public const int DefaultScanCellSize = 8;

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
    /// The size of each scan cell, determining the granularity of spatial partitioning.
    /// Customizable based on grid density and expected entity distribution.
    /// </summary>
    [JsonInclude]
    [MemoryPackOrder(2)]
    public readonly int ScanCellSize;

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
    /// The physical voxel storage used by this grid. Dense storage materializes every in-bounds voxel;
    /// sparse storage materializes only explicitly configured voxels.
    /// </summary>
    [JsonInclude]
    [MemoryPackOrder(5)]
    public readonly GridStorageKind StorageKind;

    /// <summary>
    /// Optional authored layout, preserved when normalizing or saving this configuration.
    /// </summary>
    /// <value>Null to use the normalized scan cell size for sparse blocks.</value>
    [JsonInclude]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    [MemoryPackOrder(6)]
    public readonly GridLayout? Layout;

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
    /// Initializes a new instance of <see cref="GridConfiguration"/> with specified bounds and scan cell size.
    /// Ensures that <see cref="BoundsMin"/> is always less than or equal to <see cref="BoundsMax"/>.
    /// </summary>
    /// <param name="boundsMin">The first world-space bounds corner. Each component is ordered with boundsMax; supplied values are not mutated.</param>
    /// <param name="boundsMax">The opposite world-space bounds corner, ordered per component with boundsMin.</param>
    /// <param name="scanCellSize">Scan-cell edge length in topology-address units. Nonpositive values become 8.</param>
    /// <param name="topologyKind">The topology kind used by the grid. Defaults to rectangular-prism.</param>
    /// <param name="topologyMetrics">Cell geometry in world units. Default resolves unit rectangular metrics. Hex configurations require explicit positive radius and layer height; nondefault values are stored until validation.</param>
    /// <param name="storageKind">The physical voxel storage kind. Defaults to dense storage.</param>
    /// <param name="layout">Optional sparse block settings. Validated during normalization.</param>
    [JsonConstructor]
    public GridConfiguration(
        Vector3d boundsMin,
        Vector3d boundsMax,
        int scanCellSize = DefaultScanCellSize,
        GridTopologyKind topologyKind = GridTopologyKind.RectangularPrism,
        GridTopologyMetrics topologyMetrics = default,
        GridStorageKind storageKind = GridStorageKind.Dense,
        GridLayout? layout = null)
        : this(layout, Vector3d.Min(boundsMin, boundsMax), Vector3d.Max(boundsMin, boundsMax),
            scanCellSize > 0 ? scanCellSize : DefaultScanCellSize, topologyKind,
            topologyMetrics == default ? GridTopologyMetrics.Normalize(topologyKind, topologyMetrics) : topologyMetrics,
            storageKind)
    {
        if (boundsMin > boundsMax)
            GridForgeLogger.Channel.Warn($"GridMin was greater than GridMax, auto-correcting values.");
    }

    // Binary restoration must preserve uninitialized values and unordered corners until admission.
    [MemoryPackConstructor]
    private GridConfiguration(
        GridLayout? layout,
        Vector3d boundsMin,
        Vector3d boundsMax,
        int scanCellSize,
        GridTopologyKind topologyKind,
        GridTopologyMetrics topologyMetrics,
        GridStorageKind storageKind)
    {
        BoundsMin = boundsMin;
        BoundsMax = boundsMax;
        ScanCellSize = scanCellSize;
        TopologyKind = topologyKind;
        TopologyMetrics = topologyMetrics;
        StorageKind = storageKind;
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
    /// <returns>An exact bounds/topology key. Storage kind, scan-cell size and layout are excluded.</returns>
    public readonly GridConfigurationKey ToGridKey() =>
        new(BoundsMin, BoundsMax, TopologyKind, TopologyMetrics);

    /// <summary>
    /// Validates and normalizes this configuration without registering a live grid.
    /// </summary>
    /// <param name="descriptor">
    /// The normalized configuration, exact binding key, dimensions, and local-index validator.
    /// </param>
    /// <returns>
    /// True when the topology, dimensions and optional layout are supported; otherwise false and
    /// <paramref name="descriptor"/> is default.
    /// </returns>
    /// <remarks>
    /// The normalized address count must fit a positive Int32. On rectangular axes
    /// and the vertical hex axis, both outward-snapped cell centers and their
    /// difference must fit Fixed64. Complete cell prisms have separate geometry limits.
    /// Hex horizontal admission checks the quantized basis, inverse axial range,
    /// farthest center offset and its translation into the world frame.
    /// Storage kind and hex orientation enum values are not exhaustively validated here.
    /// No grid is registered or physical voxels materialized.
    /// </remarks>
    public readonly bool TryNormalize(out NormalizedGridConfiguration descriptor)
    {
        descriptor = default;
        if (!GridTopologyFactory.TryCreate(this, out IGridTopology? topology))
            return false;

        // Binary restoration can bypass the constructor's component-wise ordering.
        GridDimensions dimensions = topology!.NormalizeConfiguration(
            Vector3d.Min(BoundsMin, BoundsMax),
            Vector3d.Max(BoundsMin, BoundsMax),
            out Vector3d boundsMin,
            out Vector3d boundsMax);

        if (dimensions.Width <= 0 || dimensions.Height <= 0 || dimensions.Length <= 0)
        {
            GridForgeLogger.Channel.Warn($"Grid dimensions must define a positive voxel address space.");
            return false;
        }

        long layerSize = (long)dimensions.Width * dimensions.Height;
        if (layerSize > int.MaxValue || layerSize * dimensions.Length > int.MaxValue)
        {
            GridForgeLogger.Channel.Warn($"Grid dimensions exceed the supported int voxel address space.");
            return false;
        }

        GridConfiguration normalizedConfiguration = new GridConfiguration(
            boundsMin, boundsMax, ScanCellSize, TopologyKind, TopologyMetrics, StorageKind, Layout);
        if (Layout != null && !Layout.IsValid(normalizedConfiguration, dimensions))
            return false;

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
