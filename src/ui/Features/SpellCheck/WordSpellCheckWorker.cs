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
    private readonly CancellationToken _token;

    public WordSpellCheckWorker(IWordSpellChecker checker)
    {
        _token = _stop.Token;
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
        ThrowIfStopped();
        var completion = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        _queue.Add(() =>
        {
            try
            {
                ThrowIfStopped();
                completion.SetResult(operation());
            }
            catch (Exception) when (_token.IsCancellationRequested)
            {
                completion.SetCanceled(_token);
            }
            catch (Exception ex)
            {
                completion.SetException(ex);
            }
        });

        return completion.Task.WaitAsync(_token);
    }

    public void ThrowIfStopped() => _token.ThrowIfCancellationRequested();

    public void Dispose()
    {
        if (!_token.IsCancellationRequested)
        {
            _stop.Cancel();
            _queue.CompleteAdding();
            _stop.Dispose();
        }
    }
}
