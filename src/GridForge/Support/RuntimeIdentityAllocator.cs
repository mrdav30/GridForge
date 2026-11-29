//=======================================================================
// RuntimeIdentityAllocator.cs
//=======================================================================
// MIT License, Copyright (c) 2024-present David Oravsky (mrdav30)
// See LICENSE file in the project root for full license information.
//=======================================================================

using System;
using System.Threading;

namespace GridForge;

internal static class RuntimeIdentityAllocator
{
    internal static long Allocate(ref long counter)
    {
        long current;
        long next;
        do
        {
            current = Volatile.Read(ref counter);
            if (current < 0 || current == long.MaxValue)
                throw new InvalidOperationException("Runtime identity allocator exhausted.");

            next = current + 1;
        } while (Interlocked.CompareExchange(ref counter, next, current) != current);
        return next;
    }
}
