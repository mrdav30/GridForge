//=======================================================================
// ScanCellOwner.cs
//=======================================================================
// MIT License, Copyright (c) 2024-present David Oravsky (mrdav30)
// See LICENSE file in the project root for full license information.
//=======================================================================

using System.Threading;

namespace GridForge.Grids;

/// <summary>Shares grid identity and the occupant lock across one grid's scan cells.</summary>
/// <remarks>Reuse follows the grid unless a detached sparse cell still needs the original
/// identity for its removal callbacks.</remarks>
internal sealed class ScanCellOwner
{
    internal GridWorld? World { get; private set; }
    internal long WorldToken { get; private set; }
    internal long GridToken { get; private set; }
    internal volatile bool AcceptsPartitions;
    private int _pendingReleases;

    internal void Initialize(GridWorld world, long gridToken)
    {
        World = world;
        WorldToken = world.SpawnToken;
        GridToken = gridToken;
        AcceptsPartitions = true;
    }

    // Reserve before dropping the world change lock on the final sparse removal.
    // Its last hook may itself unload the grid and rent it in another world.
    internal void BeginRelease() => Interlocked.Increment(ref _pendingReleases);
    internal void EndRelease() => Interlocked.Decrement(ref _pendingReleases);

    internal ScanCellOwner ForReuse()
    {
        if (Volatile.Read(ref _pendingReleases) != 0)
            return new ScanCellOwner();

        World = null;
        return this;
    }
}
