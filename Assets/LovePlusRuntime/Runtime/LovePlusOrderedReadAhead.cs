using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace LovePlus.Models
{
    /// <summary>Read-only preparation; consumers retain their order and calling context.</summary>
    public static class LovePlusOrderedReadAhead
    {
        public static async Task RunAsync<T, TData>(IReadOnlyList<T> items,
            Func<T, TData> read, Func<T, TData, Task> consume, CancellationToken token)
        {
            if (items == null) throw new ArgumentNullException(nameof(items));
            if (read == null) throw new ArgumentNullException(nameof(read));
            if (consume == null) throw new ArgumentNullException(nameof(consume));
            token.ThrowIfCancellationRequested();
            if (items.Count == 0) return;
            using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(token);
            Task<TData> StartRead(int index)
            {
                var item = items[index];
                return Task.Run(() => read(item), cancellation.Token);
            }
            var pending = StartRead(0);
            try
            {
                for (var index = 0; index < items.Count; index++)
                {
                    var data = await pending;
                    pending = null;
                    token.ThrowIfCancellationRequested();
                    // At most one future item, never concurrent Unity imports.
                    if (index + 1 < items.Count) pending = StartRead(index + 1);
                    await consume(items[index], data);
                    token.ThrowIfCancellationRequested();
                }
            }
            finally
            {
                cancellation.Cancel();
                if (pending != null)
                {
                    // A synchronous file read already in flight cannot be
                    // canceled. Drain it before releasing operation ownership;
                    // observe its error without replacing the original failure.
                    try { await pending; }
                    catch { }
                }
            }
        }
    }
}
