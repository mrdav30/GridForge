//=======================================================================
// GridChangePublication.cs
//=======================================================================
// MIT License, Copyright (c) 2024-present David Oravsky (mrdav30)
// See LICENSE file in the project root for full license information.
//=======================================================================

using System;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;

namespace GridForge.Grids;

// Lives on the publisher's stack. A failed diagnostic sink must not interrupt
// delivery to other subscribers or leave a queued stamp without a publisher.
internal struct GridChangePublication
{
    private ExceptionDispatchInfo? _firstFailure;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void Notify<TEvent, TId>(Action<TEvent>? handlers, TEvent info, string category, TId id,
        string description, [CallerMemberName] string method = "", [CallerFilePath] string file = "")
    {
        if (handlers != null)
            NotifyHandlers(handlers, info, category, id, description, method, file);
    }

    private void NotifyHandlers<TEvent, TId>(Action<TEvent> handlers, TEvent info, string category, TId id,
        string description, string method, string file)
    {
#if NET10_0_OR_GREATER
        foreach (var handler in Delegate.EnumerateInvocationList(handlers))
#else
        foreach (Action<TEvent> handler in handlers.GetInvocationList())
#endif
        {
            try
            {
                handler(info);
            }
            catch (Exception ex)
            {
                Report(category, id, description, ex, method, file);
            }
        }
    }

    internal void Report<TId>(string category, TId id, string description, Exception ex,
        [CallerMemberName] string method = "", [CallerFilePath] string file = "")
    {
        try
        {
            GridForgeLogger.Channel.Error($"[{category} {id}] {description}: {ex.Message}", method: method, filePath: file);
        }
        catch (Exception failure)
        {
            _firstFailure ??= ExceptionDispatchInfo.Capture(failure);
        }
    }

    internal readonly void ThrowIfFailed() => _firstFailure?.Throw();
}
