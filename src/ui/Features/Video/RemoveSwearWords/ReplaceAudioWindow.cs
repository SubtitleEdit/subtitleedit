using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Media;
using Nikse.SubtitleEdit.Features.Main.Layout;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.Logic.Config;
using System;
using static Nikse.SubtitleEdit.Features.Video.RemoveSwearWords.RemoveSwearWordsWindow;

namespace Nikse.SubtitleEdit.Features.Video.RemoveSwearWords;

public sealed class ReplaceAudioWindow : Window
{
    public ReplaceAudioWindow(RemoveSwearWordsViewModel vm)
    {
        UiUtil.InitializeWindow(this, GetType().Name);
        Title = UiUtil.MakeWindowTitle(Se.Language.Waveform.ReplaceAudio);
        Width = 580;
        MinWidth = 500;
        SizeToContent = SizeToContent.Height;
        EditorChrome.ApplyWindow(this, EditorWindowStyles.Dialog);
        DataContext = vm;
        vm.Window = this;

        var l = Se.Language.Video.RemoveSwearWords;
        var item = vm.SelectedItem!;
        var start = TimeSpan.FromSeconds(item.StartSeconds);
        var end = TimeSpan.FromSeconds(item.EndSeconds);
        var range = $@"{start:hh\:mm\:ss\.fff}  →  {end:hh\:mm\:ss\.fff}";
        var text = EditorChrome.MakeTextField(nameof(SwearWordItem.Replacement), l.Replacement);
        text.DataContext = item;
        text.PlaceholderText = l.ReplacementHint;
        text.TextWrapping = TextWrapping.Wrap;
        text.AcceptsReturn = true;
        text.Height = 84;
        text.Bind(IsEnabledProperty, new Binding(nameof(vm.IsIdle)) { Source = vm });

        var track = MakeCombo(vm, nameof(vm.AudioTracks), nameof(vm.SelectedAudioTrack), l.AudioTrack, double.NaN);
        track.Bind(IsVisibleProperty, new Binding(nameof(vm.HasSeveralAudioTracks)));
        var options = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*"), ColumnSpacing = 14,
            RowDefinitions = new RowDefinitions("Auto,Auto"), RowSpacing = 5 };
        options.Add(EditorChrome.MakeDimLabel(l.ClonedVoice, new Thickness(0)), 0, 0);
        options.Add(EditorChrome.MakeDimLabel(l.SpokenLanguage, new Thickness(0)), 0, 1);
        options.Add(MakeCombo(vm, nameof(vm.VoiceEngines), nameof(vm.SelectedVoiceEngine), l.ClonedVoice, double.NaN), 1, 0);
        options.Add(MakeCombo(vm, nameof(vm.Languages), nameof(vm.SelectedLanguage), l.SpokenLanguage, double.NaN), 1, 1);
        var background = SwitchRow(vm, nameof(vm.KeepBackground), l.KeepBackground);
        ToolTip.SetTip(background, l.KeepBackgroundHint);
        var fields = new StackPanel
        {
            Margin = new Thickness(18, 16), Spacing = 10,
            Children = { EditorChrome.MakeDimLabel(range, new Thickness(0)), text, track, options, background },
        };

        var preview = EditorChrome.MakeActionButton(IconNames.PlayCircle, Se.Language.General.Preview, vm.PlayResultCommand);
        preview.BindIsEnabled(vm, nameof(vm.CanReplaceAudio));
        var save = UiUtil.MakeButton(l.SaveVideoDotDotDot, vm.SaveVideoCommand);
        save.BindIsEnabled(vm, nameof(vm.CanReplaceAudio));
        save.Classes.Add("primary");
        var cancel = UiUtil.MakeButtonCancel(vm.CancelCommand);
        var grid = new Grid { RowDefinitions = new RowDefinitions("Auto,Auto,Auto") };
        grid.Add(EditorChrome.MakePanel(fields), 0, 0);
        grid.Add(BuildProgressStrip(this, vm), 1, 0);
        grid.Add(EditorChrome.MakeButtonBar(EditorChrome.MakeStatusText(nameof(vm.StatusText), vm), preview, cancel, save), 2, 0);
        Content = grid;

        Loaded += (_, _) =>
        {
            vm.OnLoaded();
            text.Focus();
        };
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape || (e.Key == Key.F5 && vm.CanReplaceAudio))
            {
                e.Handled = true;
                if (e.Key == Key.Escape)
                {
                    vm.CancelCommand.Execute(null);
                }
                else
                {
                    vm.PlayResultCommand.Execute(null);
                }
            }
        };
        Closing += (_, _) => vm.Dispose();
    }
}
