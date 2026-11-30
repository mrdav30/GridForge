//=======================================================================
// GridRegistrationDefinition.cs
//=======================================================================
// MIT License, Copyright (c) 2024-present David Oravsky (mrdav30)
// See LICENSE file in the project root for full license information.
//=======================================================================

using System;
using System.Globalization;
using System.Text.Json.Serialization;
using MemoryPack;

namespace GridForge.Configuration;

/// <summary>Immutable authored settings for one named world registration.</summary>
/// <remarks>Use the original <see cref="GridConfiguration"/> reader for legacy payloads, then wrap that
/// configuration in this definition. No live world identity is serialized. Admission validates the
/// schema, normalizes the geometry, and resolves an omitted name using the versioned naming convention.</remarks>
[Serializable]
[MemoryPackable]
public readonly partial struct GridRegistrationDefinition
{
    /// <summary>The schema version of the authored definition.</summary>
    /// <value>One for the supported schema; zero for an uninitialized definition.</value>
    public int Version { get; }

    /// <summary>The geometry, storage and scan settings to normalize when registering.</summary>
    /// <value>The authored configuration before world admission and snapping.</value>
    public GridConfiguration Configuration { get; }

    /// <summary>The requested case-sensitive name, or null to derive a name from normalized geometry and priority.</summary>
    /// <value>The original name, including any surrounding whitespace, or null for a derived name.</value>
    public string? Name { get; }

    /// <summary>The priority for automatic selection. Larger values win and equal values use the lower live slot.</summary>
    /// <value>A signed Int32. The default is zero.</value>
    public int Priority { get; }

    /// <summary>Creates a version-one registration definition.</summary>
    /// <param name="configuration">The authored grid configuration.</param>
    /// <param name="name">The optional ordinal name. Registration rejects empty or whitespace-only explicit names.</param>
    /// <param name="priority">The immutable signed selection priority.</param>
    public GridRegistrationDefinition(GridConfiguration configuration, string? name = null, int priority = 0)
        : this(1, configuration, name, priority) { }

    /// <summary>Restores a definition with its recorded schema version.</summary>
    /// <param name="version">The source schema. Registration accepts version one.</param>
    /// <param name="configuration">The authored grid configuration.</param>
    /// <param name="name">The optional requested name, preserved verbatim.</param>
    /// <param name="priority">The immutable signed selection priority.</param>
    [JsonConstructor]
    [MemoryPackConstructor]
    public GridRegistrationDefinition(int version, GridConfiguration configuration, string? name = null, int priority = 0)
    {
        Version = version;
        Configuration = configuration;
        Name = name;
        Priority = priority;
    }

    internal string ResolveName(in GridConfigurationKey key)
    {
        if (Name != null)
            return Name;

        ReadOnlySpan<long> fields = stackalloc long[]
        {
            key.BoundsMin.X.m_rawValue, key.BoundsMin.Y.m_rawValue, key.BoundsMin.Z.m_rawValue,
            key.BoundsMax.X.m_rawValue, key.BoundsMax.Y.m_rawValue, key.BoundsMax.Z.m_rawValue,
            (int)key.TopologyKind, key.TopologyMetrics.CellRadius.m_rawValue, key.TopologyMetrics.CellWidth.m_rawValue,
            key.TopologyMetrics.LayerHeight.m_rawValue, key.TopologyMetrics.CellLength.m_rawValue,
            (int)key.TopologyMetrics.HexOrientation, Priority
        };
        // A signed Int64 needs at most 20 decimal characters plus the separator.
        Span<char> buffer = stackalloc char[3 + fields.Length * 21];
        "gf1".AsSpan().CopyTo(buffer);
        int offset = 3;
        foreach (long field in fields)
        {
            buffer[offset++] = '/';
            field.TryFormat(buffer[offset..], out int written, provider: CultureInfo.InvariantCulture);
            offset += written;
        }
        return new string(buffer[..offset]);
    }
}
