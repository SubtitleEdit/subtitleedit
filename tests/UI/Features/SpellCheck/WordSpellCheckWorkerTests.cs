using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Nikse.SubtitleEdit.Features.Main;
using Nikse.SubtitleEdit.Features.SpellCheck;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.Logic.Ocr;
using Nikse.SubtitleEdit.UiLogic.SpellCheck;
using System.Collections.Concurrent;

namespace UITests.Features.SpellCheck;

public class WordSpellCheckWorkerTests : TestWithFreshSettings
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    private sealed class BlockingWord : IWordSpellChecker, IDisposable
    {
        public WordSpellCheckLanguage? CurrentLanguage { get; set; }
        public ConcurrentQueue<Thread> Calls { get; } = new();
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Closed { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public ManualResetEventSlim Resume { get; } = new();
        public int Suggestions { get; private set; }
        public ApartmentState Apartment { get; private set; }

        public bool Initialize()
        {
            Calls.Enqueue(Thread.CurrentThread);
            Apartment = Thread.CurrentThread.GetApartmentState();
            return true;
        }

        public List<WordSpellCheckLanguage> GetInstalledLanguages()
        {
            Calls.Enqueue(Thread.CurrentThread);
            return [new("English", 1033), new("French", 1036)];
        }

        public bool DoSpell(string word)
        {
            Calls.Enqueue(Thread.CurrentThread);
            Started.TrySetResult();
            if (!Resume.Wait(Timeout))
            {
                throw new TimeoutException();
            }

            return false;
        }

        public List<string> GetSuggestions(string word)
        {
            Calls.Enqueue(Thread.CurrentThread);
            Suggestions++;
            return [CurrentLanguage!.Name];
        }

        public void Dispose()
        {
            Calls.Enqueue(Thread.CurrentThread);
            Closed.TrySetResult();
        }
    }

    private sealed class Manager : SpellCheckManager
    {
        public void AddReplacement() => ChangeAllDictionary["typoo"] = "corrected";
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task WordSessionKeepsUiResponsiveAndOwnsAutomationUntilClose(bool closeWhileBlocked)
    {
        var ui = Thread.CurrentThread;
        var word = new BlockingWord();
        var manager = new Manager { WordSpellChecker = word };
        var vm = new SpellCheckViewModel(manager, new StubWindowService(), new StubFileHelper(), new BluRayHelper(), new OcrImageSourceHolder());
        var line = new SubtitleLineViewModel { Text = "typoo blorpp" };
        Thread? changedOn = null;
        manager.OnWordChanged += (_, _) => changedOn = Thread.CurrentThread;
        var window = new SpellCheckWindow(vm);
        try
        {
            vm.Initialize([line], 0, null!, null);
            window.Show();
            await word.Started.Task.WaitAsync(Timeout);
            Assert.True(Dispatcher.UIThread.CheckAccess());
            Assert.True(vm.IsChecking);
            Assert.False(vm.TextBoxWordNotFound.IsEffectivelyEnabled);
            Assert.NotSame(ui, word.Calls.First());
            if (OperatingSystem.IsWindows())
            {
                Assert.Equal(ApartmentState.STA, word.Apartment);
            }

            manager.AddReplacement();
            if (closeWhileBlocked)
            {
                window.Close();
                Assert.False(word.Closed.Task.IsCompleted);
                word.Resume.Set();
                await word.Closed.Task.WaitAsync(Timeout);
                Assert.Null(changedOn);
                Assert.Equal("typoo blorpp", line.Text);
                Assert.Equal(0, word.Suggestions);
            }
            else
            {
                word.Resume.Set();
                await WaitUntilIdle(vm);
                Assert.Same(ui, changedOn);
                Assert.Equal("corrected blorpp", line.Text);
                Assert.Equal("blorpp", vm.WordNotFoundOriginal);
                var other = vm.Dictionaries.Single(d => d != vm.SelectedDictionary);
                vm.SelectedDictionary = other;
                await WaitUntilIdle(vm);
                Assert.Equal(other.Name, vm.SelectedSuggestion);
                Assert.Equal(2, word.Suggestions);
            }
        }
        finally
        {
            word.Resume.Set();
            if (window.IsVisible)
            {
                window.Close();
            }
        }

        await word.Closed.Task.WaitAsync(Timeout);
        Assert.All(word.Calls, thread => Assert.Same(word.Calls.First(), thread));
    }

    private static async Task WaitUntilIdle(SpellCheckViewModel vm)
    {
        using var timeout = new CancellationTokenSource(Timeout);
        while (vm.IsChecking)
        {
            await Task.Delay(10, timeout.Token);
        }
    }
}
