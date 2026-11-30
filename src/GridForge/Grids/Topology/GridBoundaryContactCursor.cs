//=======================================================================
// GridBoundaryContactCursor.cs
//=======================================================================
// MIT License, Copyright (c) 2024-present David Oravsky (mrdav30)
// See LICENSE file in the project root for full license information.
//=======================================================================

using GridForge.Configuration;
using GridForge.Spatial;

namespace GridForge.Grids.Topology;

/// <summary>
/// Stores caller-owned scalar progress for a bounded exact boundary-contact query.
/// </summary>
/// <remarks>
/// Create and reuse one instance, begin it through <see cref="GridWorld.BeginBoundaryContacts(GridBoundaryContactCursor)"/>,
/// and advance it through a <c>GridWorld.AdvanceBoundaryContacts(...)</c> overload. The cursor retains no
/// live grid or voxel reference. Discard all results from the run on
/// <see cref="GridBoundaryContactCursorStatus.Stale"/> or <see cref="GridBoundaryContactCursorStatus.UnsupportedGeometry"/>.
/// </remarks>
public partial class GridBoundaryContactCursor
{
    internal long WorldSpawnToken;
    internal uint WorldVersion;
    internal ulong WorldChangeSequence;
    internal int PairSourceSummaryWordIndex;
    internal ulong PairSourceSummaryWord;
    internal int PairSourceWordIndex;
    internal ulong PairSourceWord;
    internal ushort PairSourceGridIndex;
    internal int PairTargetOrdinal;
    internal ushort SourceGridIndex;
    internal ushort TargetGridIndex;
    internal long SourceGridSpawnToken;
    internal long TargetGridSpawnToken;
    internal ulong SourceGridLastChangeSequence;
    internal ulong TargetGridLastChangeSequence;
    internal GridConfigurationKey SourceConfigurationKey;
    internal GridConfigurationKey TargetConfigurationKey;
    internal GridCellPrism SourcePrism;
    internal VoxelIndex SourceMinimum;
    internal VoxelIndex SourceMaximum;
    internal VoxelIndex SourceAddress;
    internal VoxelIndex TargetMinimum;
    internal VoxelIndex TargetMaximum;
    internal VoxelIndex TargetAddress;
    internal VoxelContactManifold PendingContact;
    internal ushort FilterGridIndex;
    internal long FilterGridSpawnToken;
    internal ulong FilterGridLastChangeSequence;
    internal int FilteredPairPhase;
    internal int FilteredPairRowCount;
    internal int FilteredPairRowOrdinal;
    internal ushort PendingFilteredGridIndex;
    internal bool HasPairSource;
    internal bool HasSourceRange;
    internal bool HasPendingContact;
    internal bool IsFiltered;
    internal bool HasFilteredPairRow;
    internal bool HasPendingFilteredPair;
    internal TraversalStage Stage;
    internal GridBoundaryContactCursorStatus CurrentStatus;

    /// <summary>The current query state.</summary>
    /// <value>The current query state.</value>
    public GridBoundaryContactCursorStatus Status => CurrentStatus;

    /// <summary>The cumulative number of pair, address, and effective visibility probes.</summary>
    /// <value>The cumulative number of pair, address, and effective visibility probes.</value>
    public ulong CandidateOrdinal { get; internal set; }

    /// <summary>The exact committed world revision bound by this cursor.</summary>
    /// <value>The exact committed world revision bound by this cursor.</value>
    public GridBoundaryContactRunStamp RunStamp =>
        CurrentStatus == GridBoundaryContactCursorStatus.Stale
            ? default
            : new GridBoundaryContactRunStamp(
                WorldSpawnToken,
                WorldVersion,
                WorldChangeSequence);

    internal void Begin(long worldSpawnToken, uint worldVersion, ulong worldChangeSequence)
    {
        WorldSpawnToken = worldSpawnToken;
        WorldVersion = worldVersion;
        WorldChangeSequence = worldChangeSequence;
        PairSourceSummaryWordIndex = 0;
        PairSourceSummaryWord = 0;
        PairSourceWordIndex = 0;
        PairSourceWord = 0;
        PairTargetOrdinal = 0;
        CandidateOrdinal = 0;
        HasPairSource = false;
        HasSourceRange = false;
        HasPendingContact = false;
        Stage = TraversalStage.Pair;
        CurrentStatus = GridBoundaryContactCursorStatus.More;
        ClearFilterBinding();
        ClearParticipantBinding();
    }

    internal void BeginFiltered(
        long worldSpawnToken,
        uint worldVersion,
        ulong worldChangeSequence,
        ushort gridIndex,
        long gridSpawnToken,
        ulong gridLastChangeSequence)
    {
        Begin(worldSpawnToken, worldVersion, worldChangeSequence);
        FilterGridIndex = gridIndex;
        FilterGridSpawnToken = gridSpawnToken;
        FilterGridLastChangeSequence = gridLastChangeSequence;
        IsFiltered = true;
    }

    internal GridBoundaryContactCursorStatus MarkStale()
    {
        WorldSpawnToken = 0;
        WorldVersion = 0;
        WorldChangeSequence = 0;
        PairSourceSummaryWordIndex = 0;
        PairSourceSummaryWord = 0;
        PairSourceWordIndex = 0;
        PairSourceWord = 0;
        PairTargetOrdinal = 0;
        CandidateOrdinal = 0;
        HasPairSource = false;
        HasSourceRange = false;
        HasPendingContact = false;
        Stage = TraversalStage.Pair;
        CurrentStatus = GridBoundaryContactCursorStatus.Stale;
        ClearFilterBinding();
        ClearParticipantBinding();
        return CurrentStatus;
    }

    internal void ClearPairProgress()
    {
        HasSourceRange = false;
        HasPendingContact = false;
        Stage = TraversalStage.Pair;
        SourcePrism = default;
        TargetMinimum = default;
        TargetMaximum = default;
        TargetAddress = default;
        PendingContact = default;
    }

    private void ClearParticipantBinding()
    {
        SourceGridIndex = 0;
        TargetGridIndex = 0;
        SourceGridSpawnToken = 0;
        TargetGridSpawnToken = 0;
        SourceGridLastChangeSequence = 0;
        TargetGridLastChangeSequence = 0;
        SourceConfigurationKey = default;
        TargetConfigurationKey = default;
        SourcePrism = default;
        SourceMinimum = default;
        SourceMaximum = default;
        SourceAddress = default;
        TargetMinimum = default;
        TargetMaximum = default;
        TargetAddress = default;
        PendingContact = default;
    }

    private void ClearFilterBinding()
    {
        FilterGridIndex = 0;
        FilterGridSpawnToken = 0;
        FilterGridLastChangeSequence = 0;
        FilteredPairPhase = 0;
        FilteredPairRowCount = 0;
        FilteredPairRowOrdinal = 0;
        PendingFilteredGridIndex = 0;
        IsFiltered = false;
        HasFilteredPairRow = false;
        HasPendingFilteredPair = false;
    }
}
