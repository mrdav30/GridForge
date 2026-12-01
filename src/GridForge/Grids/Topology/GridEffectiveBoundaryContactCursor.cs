//=======================================================================
// GridEffectiveBoundaryContactCursor.cs
//=======================================================================
// MIT License, Copyright (c) 2024-present David Oravsky (mrdav30)
// See LICENSE file in the project root for full license information.
//=======================================================================

namespace GridForge.Grids.Topology;

/// <summary>Stores reusable progress for priority selection on exact cross-grid contacts.</summary>
/// <remarks>Begin through <see cref="GridWorld.BeginEffectiveBoundaryContacts"/> and advance with
/// the ordinary boundary-contact advance overloads. Discard the run on Stale or UnsupportedGeometry.</remarks>
public sealed class GridEffectiveBoundaryContactCursor : GridBoundaryContactCursor
{
    internal bool Effective;
    internal bool CheckExceptionalPairs;
    internal bool UnsupportedGeometry;
    internal int ExceptionalSlot;
    internal int ExceptionalPeer;
    internal GridCellPrism MaskTargetPrism;
    // Zero resumes the pair traversal. One and two check the source and target in order.
    internal int MaskEndpoint;
    internal GridCellMaskTraversal Mask;
}
