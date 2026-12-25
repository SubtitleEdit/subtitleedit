using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;
using Nikse.SubtitleEdit;
using Nikse.SubtitleEdit.Controls.VideoPlayer;
using Nikse.SubtitleEdit.Features.Main;
using Nikse.SubtitleEdit.Features.Main.Layout;
using Nikse.SubtitleEdit.Features.Main.Layout.Dubbing;
using Nikse.SubtitleEdit.Features.Video.TextToSpeech;
using Nikse.SubtitleEdit.Features.Video.TextToSpeech.ActorVoices;
using Nikse.SubtitleEdit.Features.Video.TextToSpeech.Engines;
using Nikse.SubtitleEdit.Features.Video.TextToSpeech.Voices;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.Logic.Config;

namespace UITests.Features.Main;

/// <summary>
/// Layout 14 is the dubbing layout: a script view with each line's voicing status, speaker and
/// play/re-voice buttons, beside the video and the grid. <see cref="DubbingSession"/> holds a clip
/// per line and voices lines one at a time.
/// </summary>
public class DubbingLayoutTests
{
    [Fact]
    public async Task Voicing_MakesAClip_AndEditingTheTextMakesItStale()
    {
        using var _ = new SettingsScope("Video.TextToSpeech.LastActorVoiceMappings");
        Se.Settings.Video.TextToSpeech.LastActorVoiceMappings = new();
        var (session, generated) = MakeSession();
        var line = Line(1, "Did you hear that?", 1, 3);

        Assert.Equal(DubStatus.NotVoiced, session.GetStatus(line));
        Assert.True(session.NeedsVoicing(line));

        session.Enqueue([line]);
        await WaitUntilIdle(session);

        Assert.Equal(DubStatus.Voiced, session.GetStatus(line));
        Assert.False(session.NeedsVoicing(line));
        Assert.Equal(["Did you hear that?"], generated);
        Assert.True(File.Exists(session.GetClip(line)!.FileName));

        // Tags and line breaks are not spoken, so they don't make the clip stale.
        line.Text = "<i>Did you hear that?</i>";
        Assert.Equal(DubStatus.Voiced, session.GetStatus(line));

        line.Text = "Did you hear it?";
        Assert.Equal(DubStatus.Stale, session.GetStatus(line));
        Assert.True(session.NeedsVoicing(line));

        session.Enqueue([line]);
        await WaitUntilIdle(session);
        Assert.Equal(DubStatus.Voiced, session.GetStatus(line));
        Assert.Equal("Did you hear it?", generated[^1]);
    }

    [Fact]
    public async Task Approve_TogglesOnAVoicedLine_AndAnEditTakesItBackToStale()
    {
        using var _ = new SettingsScope("Video.TextToSpeech.LastActorVoiceMappings");
        Se.Settings.Video.TextToSpeech.LastActorVoiceMappings = new();
        var (session, _) = MakeSession();
        var line = Line(1, "Hello.", 1, 3);

        session.ToggleApproved(line); // nothing to approve yet
        Assert.Equal(DubStatus.NotVoiced, session.GetStatus(line));

        session.Enqueue([line]);
        await WaitUntilIdle(session);
        session.ToggleApproved(line);
        Assert.Equal(DubStatus.Approved, session.GetStatus(line));
        session.ToggleApproved(line);
        Assert.Equal(DubStatus.Voiced, session.GetStatus(line));

        session.ToggleApproved(line);
        line.Text = "Hello there.";
        Assert.Equal(DubStatus.Stale, session.GetStatus(line));
    }

    [Fact]
    public async Task ASpeakerVoice_StalesOnlyThatSpeakersLines()
    {
        var (session, _) = MakeSession();
        var anna = Line(1, "Hello.", 1, 3, "Anna");
        var tom = Line(2, "Hi.", 4, 6, "Tom");

        session.Enqueue([anna, tom]);
        await WaitUntilIdle(session);

        var engine = session.Engines[0];
        session.SetActorVoice("Anna", new DubVoice(engine, FakeEngine.Voices[1], null));
        Assert.Equal(DubStatus.Stale, session.GetStatus(anna));
        Assert.Equal(DubStatus.Voiced, session.GetStatus(tom));
        Assert.Equal("voice-b", session.GetVoice(anna)!.Voice.Name);

        // A voice-design instruction makes another clip too.
        session.SetActorVoice("Tom", new DubVoice(engine, FakeEngine.Voices[0], null, Instruction: "whispering"));
        Assert.Equal(DubStatus.Stale, session.GetStatus(tom));

        session.SetActorVoice("Anna", null);
        session.SetActorVoice("Tom", null);
        Assert.Equal(DubStatus.Voiced, session.GetStatus(anna));
        Assert.Equal(DubStatus.Voiced, session.GetStatus(tom));
    }

    [Fact]
    public async Task TheCast_TakesEngineVoiceModelAndInstructionPerSpeaker_AndUnknownEnginesFallBack()
    {
        var (session, _) = MakeSession();
        var other = new FakeEngine("Other TTS");
        session.Engines.Add(other);
        var anna = Line(1, "Hello.", 1, 3, "Anna");
        var tom = Line(2, "Hi.", 4, 6, "Tom");
        var lea = Line(3, "Hey.", 7, 8, "Lea");

        await session.ApplyCastAsync(["Anna", "Tom", "Lea"],
        [
            new ActorVoiceMapping { Actor = " anna ", EngineName = "Other TTS", VoiceName = "voice-b", Model = "big", Instruction = " calm " },
            new ActorVoiceMapping { Actor = "Tom", EngineName = "Gone TTS", VoiceName = "voice-a" },
            new ActorVoiceMapping { Actor = "Lea", EngineName = FakeEngine.EngineName, VoiceName = "no-such-voice" },
        ]);

        var annaVoice = session.GetVoice(anna)!;
        Assert.Same(other, annaVoice.Engine);
        Assert.Equal("voice-b", annaVoice.Voice.Name);
        Assert.Equal("big", annaVoice.Model);
        Assert.Equal("calm", annaVoice.Instruction);
        Assert.Same(session.DefaultVoice, session.GetVoice(tom));
        Assert.Same(session.DefaultVoice, session.GetVoice(lea));

        // A cast without Anna takes her voice back to the default.
        await session.ApplyCastAsync(["Anna"], []);
        Assert.Same(session.DefaultVoice, session.GetVoice(anna));
    }

    [Fact]
    public async Task Restore_TakesTheSavedDubbingVoiceAndTheRememberedCast()
    {
        using var _ = new SettingsScope("Video.TextToSpeech.DubbingEngine", "Video.TextToSpeech.DubbingVoice", "Video.TextToSpeech.LastActorVoiceMappings");
        Se.Settings.Video.TextToSpeech.DubbingEngine = FakeEngine.EngineName;
        Se.Settings.Video.TextToSpeech.DubbingVoice = "voice-b";
        Se.Settings.Video.TextToSpeech.LastActorVoiceMappings =
            [new ActorVoiceMapping { Actor = "Anna", EngineName = FakeEngine.EngineName, VoiceName = "voice-a" }];
        var session = new DubbingSession { Engines = [new FakeEngine()] };

        Assert.True(await session.TryRestoreFromSettingsAsync(["Anna"]));
        Assert.Equal("voice-b", session.DefaultVoice!.Voice.Name);
        Assert.Equal("voice-a", session.GetVoice(Line(1, "Hi.", 1, 2, "Anna"))!.Voice.Name);
    }

    [Fact]
    public async Task AClipLongerThanTheRoomBeforeTheNextLine_IsReportedAsTooLong()
    {
        using var _ = new SettingsScope("Video.TextToSpeech.LastActorVoiceMappings");
        Se.Settings.Video.TextToSpeech.LastActorVoiceMappings = new();
        var (session, _) = MakeSession(clipSeconds: 3.0);
        var first = Line(1, "A long line that takes a while to say.", 1, 2.5);
        var second = Line(2, "Next.", 3, 5);

        session.Enqueue([first, second]);
        await WaitUntilIdle(session);

        Assert.Equal(1.0, session.GetOverrunSeconds(first, second)!.Value, 3); // 3 s clip, 2 s to the next start
        Assert.Equal(1.0, session.GetOverrunSeconds(second, null)!.Value, 3); // the last line: its own 2 s

        second.StartTime = TimeSpan.FromSeconds(4.5);
        Assert.Null(session.GetOverrunSeconds(first, second));
    }

    [Fact]
    public async Task AFailedLine_KeepsTheError_AndLinesWithNothingToSayAreSkipped()
    {
        using var _ = new SettingsScope("Video.TextToSpeech.LastActorVoiceMappings");
        Se.Settings.Video.TextToSpeech.LastActorVoiceMappings = new();
        var (session, generated) = MakeSession();
        session.Generator = (text, _, _, _) => text == "Boom."
            ? throw new InvalidOperationException("engine fell over")
            : Task.FromResult<string?>(WriteClip(text));
        var boom = Line(1, "Boom.", 1, 2);
        var silent = Line(2, "{\\an8}", 3, 4);
        var fine = Line(3, "Fine.", 5, 6);

        session.Enqueue([boom, silent, fine]);
        Assert.Equal(DubStatus.NotVoiced, session.GetStatus(silent));
        await WaitUntilIdle(session);

        Assert.Equal(DubStatus.Failed, session.GetStatus(boom));
        Assert.Equal("engine fell over", session.GetError(boom));
        Assert.True(session.NeedsVoicing(boom));
        Assert.False(session.NeedsVoicing(silent));
        Assert.Equal(DubStatus.Voiced, session.GetStatus(fine));
        Assert.Empty(generated);
    }

    [Fact]
    public async Task Progress_CountsTheRun_AndANewRunStartsFromZero()
    {
        using var _ = new SettingsScope("Video.TextToSpeech.LastActorVoiceMappings");
        Se.Settings.Video.TextToSpeech.LastActorVoiceMappings = new();
        var (session, _) = MakeSession();
        var gates = new Dictionary<string, TaskCompletionSource>();
        session.Generator = async (text, _, _, _) =>
        {
            var gate = new TaskCompletionSource();
            lock (gates)
            {
                gates[text] = gate;
            }

            await gate.Task;
            return WriteClip(text);
        };
        var busyChanges = 0;
        session.BusyChanged += () => busyChanges++;
        var lines = new[] { Line(1, "One.", 1, 2), Line(2, "Two.", 3, 4), Line(3, "Three.", 5, 6) };

        session.Enqueue(lines);
        await WaitFor(() => ReferenceEquals(session.GeneratingLine, lines[0]));
        Assert.Equal(3, session.BatchTotal);
        Assert.Equal(0, session.BatchDone);
        Assert.Equal(0, session.GetProgress(DateTime.UtcNow));
        Assert.True(session.GeneratingElapsed(DateTime.UtcNow.AddSeconds(5)) >= TimeSpan.FromSeconds(5));

        gates["One."].SetResult();
        await WaitFor(() => ReferenceEquals(session.GeneratingLine, lines[1]));
        Assert.Equal(1, session.BatchDone);
        // The line being generated counts in part, guessed from how long the first one took, but never as done.
        var later = session.GetProgress(DateTime.UtcNow.AddHours(1));
        Assert.InRange(later, 1.0 / 3 + 0.3, 2.0 / 3);

        session.Stop(); // drops "Three." and cancels "Two."
        Assert.Equal(2, session.BatchTotal);
        gates["Two."].SetResult();
        await WaitUntilIdle(session);
        Assert.Equal(2, session.BatchDone);
        Assert.Equal(2, busyChanges); // started, finished

        session.Enqueue([lines[2]]);
        await WaitFor(() => ReferenceEquals(session.GeneratingLine, lines[2]));
        Assert.Equal(1, session.BatchTotal);
        Assert.Equal(0, session.BatchDone);
        gates["Three."].SetResult();
        await WaitUntilIdle(session);
    }

    [Fact]
    public async Task SetApprovedAndDeleteClips_WorkOnSeveralLines_AndSkipLinesWithoutAClip()
    {
        using var _ = new SettingsScope("Video.TextToSpeech.LastActorVoiceMappings");
        Se.Settings.Video.TextToSpeech.LastActorVoiceMappings = new();
        var (session, _) = MakeSession();
        var one = Line(1, "One.", 1, 2);
        var two = Line(2, "Two.", 3, 4);
        var never = Line(3, "Never voiced.", 5, 6);
        session.Enqueue([one, two]);
        await WaitUntilIdle(session);

        session.SetApproved([one, two, never], true);
        Assert.Equal(DubStatus.Approved, session.GetStatus(one));
        Assert.Equal(DubStatus.Approved, session.GetStatus(two));
        Assert.Equal(DubStatus.NotVoiced, session.GetStatus(never));
        session.SetApproved([two], false);
        Assert.Equal(DubStatus.Voiced, session.GetStatus(two));

        var file = session.GetClip(one)!.FileName;
        session.DeleteClips([one, never]);
        Assert.Equal(DubStatus.NotVoiced, session.GetStatus(one));
        Assert.False(File.Exists(file));
        Assert.Equal(DubStatus.Voiced, session.GetStatus(two));
    }

    [AvaloniaFact]
    public void TheContextMenu_FitsTheSelection()
    {
        using var layoutScope = new MainLayoutScope();
        var (window, vm) = CreateMainViewModel();
        try
        {
            vm.Subtitles.Add(Line(1, "Hello.", 1, 2, "Anna"));
            vm.Subtitles.Add(Line(2, "{\\an8}", 3, 4));
            var session = DubbingSession.For(vm);

            // Nothing selected: only the whole-run items.
            var headers = DubbingPanel.BuildContextMenuItems(vm, session, window, []).OfType<MenuItem>().Select(m => (string)m.Header!).ToList();
            Assert.Equal([Se.Language.Main.DubbingVoiceNewAndChanged, Se.Language.Main.DubbingVoiceDotDotDot], headers);

            // Two lines selected: one has something to say, nothing is voiced yet.
            var items = DubbingPanel.BuildContextMenuItems(vm, session, window, [vm.Subtitles[0], vm.Subtitles[1]]).OfType<MenuItem>().ToList();
            MenuItem Item(string header) => items.Single(m => (string)m.Header! == header);
            Assert.True(Item(Se.Language.Main.DubbingMenuPlayOriginal).IsEnabled);
            Assert.False(Item(Se.Language.Main.DubbingMenuPlayDub).IsEnabled);
            Assert.True(Item(string.Format(Se.Language.Main.DubbingMenuVoiceXLines, 1)).IsEnabled);
            Assert.False(Item(Se.Language.Main.DubbingMenuApprove).IsEnabled);
            Assert.False(Item(Se.Language.Main.DubbingMenuDeleteDub).IsEnabled);
            Assert.True(Item(Se.Language.Main.DubbingMenuCopyScript).IsEnabled);
            Assert.All(items, m => Assert.NotNull(m.Icon));
            Assert.DoesNotContain(items, m => (string)m.Header! == Se.Language.Main.DubbingStop);
        }
        finally
        {
            CloseWindow(window, vm);
        }
    }

    [Fact]
    public void CopyScript_PutsTheSpeakerFirst_AndSkipsLinesWithNothingToSay()
    {
        var lines = new[] { Line(1, "<i>Hello</i>\nthere.", 1, 2, " Anna "), Line(2, "{\\an8}", 3, 4), Line(3, "Hi.", 5, 6) };
        Assert.Equal("Anna: " + DubbingSession.GetSpeakableText(lines[0]) + Environment.NewLine + "Hi.", DubbingPanel.FormatScript(lines));
    }

    [Fact]
    public void WithoutAVoice_NothingIsQueued()
    {
        var session = new DubbingSession();
        var line = Line(1, "Hello.", 1, 2);
        session.Enqueue([line]);
        Assert.False(session.IsBusy);
        Assert.Equal(DubStatus.NotVoiced, session.GetStatus(line));
    }

    [Fact]
    public void SpeakerColors_AreStableAndIgnoreCase()
    {
        Assert.Equal(SpeakerPalette.GetIndex("Anna"), SpeakerPalette.GetIndex("ANNA"));
        Assert.InRange(SpeakerPalette.GetIndex("Narrator"), 0, 5);
    }

    [Fact]
    public void MigrateLayoutNumber_MovesTheOldQualityControlLayout14ToLayout1WithItsPanels()
    {
        var general = new SeGeneral { LayoutNumber = 14, LayoutMigrationVersion = 2 };
        var appearance = new SeAppearance { ShowErrorsAndBookmarksPanel = false };
        var waveform = new SeWaveform { ShowTimelineTracks = false };
        Se.MigrateLayoutNumber(general, appearance, waveform);
        Assert.Equal(1, general.LayoutNumber);
        Assert.True(appearance.ShowErrorsAndBookmarksPanel);
        Assert.True(waveform.ShowTimelineTracks);

        // A 14 picked after the migration is the dubbing layout and stays.
        general.LayoutNumber = 14;
        Se.MigrateLayoutNumber(general, appearance, waveform);
        Assert.Equal(14, general.LayoutNumber);
    }

    [AvaloniaFact]
    public void TheSpeakerLine_ShowsTheActor_ThenTheEngineAndVoiceInAnotherColor()
    {
        var engine = new FakeEngine();
        var voice = new DubVoice(engine, FakeEngine.Voices[1], null);
        var speaker = new TextBlock();

        Assert.Equal("Tom · " + FakeEngine.EngineName + ": voice-b", DubbingPanel.SetSpeakerLine(speaker, " Tom ", voice));
        var runs = speaker.Inlines!.OfType<Avalonia.Controls.Documents.Run>().ToList();
        Assert.Equal(["Tom", " · " + FakeEngine.EngineName + ": voice-b"], runs.Select(r => r.Text));
        Assert.NotEqual(runs[0].Foreground, runs[1].Foreground);

        // Updating the line replaces the runs; without an actor only the voice shows.
        Assert.Equal(FakeEngine.EngineName + ": voice-b", DubbingPanel.SetSpeakerLine(speaker, null, voice));
        Assert.Equal([FakeEngine.EngineName + ": voice-b"], speaker.Inlines!.OfType<Avalonia.Controls.Documents.Run>().Select(r => r.Text));
        Assert.Equal(string.Empty, DubbingPanel.SetSpeakerLine(speaker, "", null));
        Assert.Empty(speaker.Inlines!);
    }

    [AvaloniaFact]
    public void Layout14_PutsTheScriptBesideTheVideo_WithTheGridUnderTheVideo()
    {
        using var _ = new SettingsScope("Appearance.ShowErrorsAndBookmarksPanel", "Video.TextToSpeech.LastActorVoiceMappings");
        Se.Settings.Appearance.ShowErrorsAndBookmarksPanel = false;
        Se.Settings.Video.TextToSpeech.LastActorVoiceMappings = new();
        using var layoutScope = new MainLayoutScope();
        var (window, vm) = CreateMainViewModel();
        try
        {
            vm.Subtitles.Add(Line(1, "Hello.", 1, 2, "Anna"));
            vm.Subtitles.Add(Line(2, "Hi.", 3, 4, "Tom"));
            Assert.Equal(14, InitLayout.MakeLayout(vm.MainView!, vm, 14));
            Dispatcher.UIThread.RunJobs();

            var script = ScriptList(window);
            var columns = Assert.IsType<Grid>(script.GetLogicalAncestors().OfType<Grid>().First(g => g.ColumnDefinitions.Count == 3));
            var video = Assert.Single(window.GetLogicalDescendants().OfType<VideoPlayerControl>());
            Assert.Equal(0, Grid.GetColumn(ColumnOf(script, columns)));
            Assert.Equal(2, Grid.GetColumn(ColumnOf(video, columns)));
            Assert.Equal(2, Grid.GetColumn(ColumnOf(vm.SubtitleGrid!, columns)));
            Assert.DoesNotContain(window.GetLogicalDescendants().OfType<ListBox>(), l => AutomationProperties.GetName(l) == Se.Language.Main.QcIssues);

            // No voice yet: no speaker bar, and the summary counts both lines as not voiced.
            var panel = script.GetLogicalAncestors().OfType<Grid>().First(g => g.RowDefinitions.Count == 4);
            DubbingPanel.RunPendingRefresh(panel);
            var speakers = panel.Children.OfType<WrapPanel>().Single();
            Assert.False(speakers.IsVisible);
            Assert.Contains(window.GetLogicalDescendants().OfType<TextBlock>(),
                t => t.Text == string.Format(Se.Language.Main.DubbingSummaryXYZW, 0, 2, 0, 0));

            // With voices, the speaker bar shows who is voiced with what.
            var session = DubbingSession.For(vm);
            var engine = new FakeEngine();
            session.SetDefaultVoice(new DubVoice(engine, FakeEngine.Voices[0], null));
            session.SetActorVoice("Tom", new DubVoice(engine, FakeEngine.Voices[1], null));
            DubbingPanel.RunPendingRefresh(panel);
            Assert.True(speakers.IsVisible);
            var labels = speakers.GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text).ToList();
            Assert.Contains("Anna", labels);
            Assert.Contains(Se.Language.Main.DubbingDefaultVoice, labels);
            Assert.Contains(FakeEngine.EngineName + ": voice-b", labels);

            // Picking a line in the script selects it in the grid.
            script.SelectedItem = vm.Subtitles[1];
            Dispatcher.UIThread.RunJobs();
            Assert.Same(vm.Subtitles[1], vm.SelectedSubtitle);
        }
        finally
        {
            CloseWindow(window, vm);
        }
    }

    [AvaloniaFact]
    public void CtrlClickOnMac_AndRightClick_SelectTheLineAndOpenTheMenu()
    {
        using var _ = new SettingsScope("Appearance.ShowErrorsAndBookmarksPanel", "Video.TextToSpeech.LastActorVoiceMappings");
        Se.Settings.Appearance.ShowErrorsAndBookmarksPanel = false;
        Se.Settings.Video.TextToSpeech.LastActorVoiceMappings = new();
        using var layoutScope = new MainLayoutScope();
        var (window, vm) = CreateMainViewModel();
        try
        {
            vm.Subtitles.Add(Line(1, "Hello.", 1, 2, "Anna"));
            vm.Subtitles.Add(Line(2, "Hi.", 3, 4, "Tom"));
            InitLayout.MakeLayout(vm.MainView!, vm, 14);
            Dispatcher.UIThread.RunJobs();
            var script = ScriptList(window);
            if (!OperatingSystem.IsMacOS())
            {
                DubbingPanel.AttachContextClick(script, isMac: true); // the panel only takes Ctrl+Click on macOS
            }

            script.SelectedItem = vm.Subtitles[0];
            Dispatcher.UIThread.RunJobs();
            var item = Assert.IsType<ListBoxItem>(script.ContainerFromIndex(1));
            var point = Avalonia.VisualExtensions.TranslatePoint(item, new Avalonia.Point(item.Bounds.Width - 20, item.Bounds.Height / 2), window)!.Value;

            window.MouseDown(point, Avalonia.Input.MouseButton.Left, Avalonia.Input.RawInputModifiers.Control);
            window.MouseUp(point, Avalonia.Input.MouseButton.Left, Avalonia.Input.RawInputModifiers.Control);
            Dispatcher.UIThread.RunJobs();

            Assert.Same(vm.Subtitles[1], script.SelectedItem);
            Assert.Single(script.SelectedItems!);
            var flyout = Assert.IsType<MenuFlyout>(script.ContextFlyout);
            Assert.True(flyout.IsOpen);
            Assert.NotEmpty(flyout.Items);
            flyout.Hide();
            Dispatcher.UIThread.RunJobs();

            // A plain right-click opens it as well.
            window.MouseDown(point, Avalonia.Input.MouseButton.Right);
            window.MouseUp(point, Avalonia.Input.MouseButton.Right);
            Dispatcher.UIThread.RunJobs();
            Assert.True(flyout.IsOpen);
            Assert.NotEmpty(flyout.Items);
            flyout.Hide();
        }
        finally
        {
            CloseWindow(window, vm);
        }
    }

    private static ListBox ScriptList(Window window)
    {
        return window.GetLogicalDescendants().OfType<ListBox>().Single(l => AutomationProperties.GetName(l) == Se.Language.Main.DubbingTitle);
    }

    private static Control ColumnOf(Control control, Grid columns)
    {
        return control.GetLogicalAncestors().OfType<Control>().First(c => ReferenceEquals(c.GetLogicalParent(), columns));
    }

    private static SubtitleLineViewModel Line(int number, string text, double start, double end, string actor = "")
    {
        return new SubtitleLineViewModel
        {
            Number = number,
            Text = text,
            Actor = actor,
            StartTime = TimeSpan.FromSeconds(start),
            EndTime = TimeSpan.FromSeconds(end),
        };
    }

    private static (DubbingSession Session, List<string> Generated) MakeSession(double clipSeconds = 1.0)
    {
        var generated = new List<string>();
        var session = new DubbingSession
        {
            MeasureDuration = _ => clipSeconds,
        };
        session.Generator = (text, _, _, _) =>
        {
            generated.Add(text);
            return Task.FromResult<string?>(WriteClip(text));
        };
        var engine = new FakeEngine();
        session.Engines = [engine];
        session.SetDefaultVoice(new DubVoice(engine, FakeEngine.Voices[0], null));
        return (session, generated);
    }

    private static string WriteClip(string text)
    {
        var folder = Path.Combine(Path.GetTempPath(), "se-dub-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        var fileName = Path.Combine(folder, "clip.wav");
        File.WriteAllText(fileName, text);
        return fileName;
    }

    private static async Task WaitFor(Func<bool> condition)
    {
        for (var i = 0; i < 500 && !condition(); i++)
        {
            await Task.Delay(10);
        }

        Assert.True(condition());
    }

    private static async Task WaitUntilIdle(DubbingSession session)
    {
        for (var i = 0; i < 500 && session.IsBusy; i++)
        {
            await Task.Delay(10);
        }

        Assert.False(session.IsBusy);
    }

    private static (Window Window, MainViewModel Vm) CreateMainViewModel()
    {
        var services = new ServiceCollection();
        services.AddSubtitleEditServices();
        Locator.Services = services.BuildServiceProvider();

        var window = new Window { Width = 1400, Height = 900 };
        MainView.NextHostWindow = window;
        var view = new MainView();
        window.Content = view;
        window.Show();
        Dispatcher.UIThread.RunJobs();

        return (window, (MainViewModel)view.DataContext!);
    }

    private static void CloseWindow(Window window, MainViewModel vm)
    {
        foreach (var ownedWindow in window.OwnedWindows.ToArray())
        {
            ownedWindow.Close();
        }

        window.SuppressSaveChangesPromptOnClose(vm);
        if (window.IsVisible)
        {
            window.Close();
        }
    }

    private sealed class FakeEngine(string name = FakeEngine.EngineName) : ITtsEngine
    {
        public const string EngineName = "Fake TTS";
        public static readonly Voice[] Voices = [new Voice("voice-a"), new Voice("voice-b")];

        public string Name => name;
        public string Description => string.Empty;
        public bool HasLanguageParameter => false;
        public bool HasApiKey => false;
        public bool HasRegion => false;
        public bool HasModel => false;
        public bool HasKeyFile => false;
        public bool SupportsVoiceCloning => false;
        public bool SupportsPerLineVoiceCloning => false;
        public Task<bool> IsInstalled(string? region) => Task.FromResult(true);
        public override string ToString() => Name;
        public Task<Voice[]> GetVoices(string languageCode) => Task.FromResult(Voices);
        public Task<string[]> GetRegions() => Task.FromResult(Array.Empty<string>());
        public Task<string[]> GetModels() => Task.FromResult(Array.Empty<string>());
        public Task<TtsLanguage[]> GetLanguages(Voice voice, string? model) => Task.FromResult(Array.Empty<TtsLanguage>());
        public bool IsVoiceInstalled(Voice voice) => true;
        public Task<Voice[]> RefreshVoices(string language, CancellationToken cancellationToken) => Task.FromResult(Voices);
        public Task<TtsResult> Speak(string text, string outputFolder, Voice voice, TtsLanguage? language, string? region, string? model, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
        public bool ImportVoice(string fileName) => false;
    }
}
