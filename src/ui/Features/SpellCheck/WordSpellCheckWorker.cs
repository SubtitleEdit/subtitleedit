using Nikse.SubtitleEdit.UiLogic.SpellCheck;
using System;
using System.Collections.Concurrent;
using System.Threading;
using System.Threading.Tasks;

namespace Nikse.SubtitleEdit.Features.SpellCheck;

/// <summary>
/// Owns Word's COM apartment for one dialog. Closing the dialog stops accepting work
/// immediately. Only the owning thread may quit Word, even when a call is still pending.
/// </summary>
internal sealed class WordSpellCheckWorker : IDisposable
{
    private readonly BlockingCollection<Action> _queue = new();
    private readonly CancellationTokenSource _stop = new();

    public WordSpellCheckWorker(IWordSpellChecker checker)
    {
        var thread = new Thread(() =>
        {
            using var owner = checker as IDisposable;
            using var queue = _queue;
            foreach (var action in queue.GetConsumingEnumerable())
            {
                action();
            }
        }) { IsBackground = true, Name = "Microsoft Word spell check" };

        if (OperatingSystem.IsWindows())
        {
            thread.SetApartmentState(ApartmentState.STA);
        }

        thread.Start();
    }

    // Scheduling and disposal are serialized by the UI thread.
    public Task<T> RunAsync<T>(Func<T> operation)
    {
        var token = _stop.Token;
        token.ThrowIfCancellationRequested();
        var completion = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        _queue.Add(() =>
        {
            try
            {
                token.ThrowIfCancellationRequested();
                completion.SetResult(operation());
            }
            catch (Exception ex)
            {
                completion.SetException(ex);
            }
        });

        return completion.Task.WaitAsync(token);
    }

    public void ThrowIfStopped() => _stop.Token.ThrowIfCancellationRequested();

    public void Dispose()
    {
        if (!_stop.IsCancellationRequested)
        {
            _stop.Cancel();
            _queue.CompleteAdding();
        }
    }
}
