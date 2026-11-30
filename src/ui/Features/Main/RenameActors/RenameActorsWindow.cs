using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Nikse.SubtitleEdit.Controls.VideoPlayer;
using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Features.Main.Layout;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.Logic.VideoPlayers;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Nikse.SubtitleEdit.Features.Main.RenameActors;

internal sealed class RenameActorsWindow : Window
{
    private readonly ListBox _actors;
    private readonly ListBox _lines;
    private readonly TextBox _name;
    private readonly Button _rename;
    private readonly VideoPlayerControl _player;
    private readonly Button _openVideo;
    private readonly TextBlock _noVideo;
    private readonly Func<string, bool>? _isValidName;
    private bool _videoReady;

    internal RenameActorsWindow(
        IReadOnlyList<SubtitleLineViewModel> subtitles,
        Func<List<string>> getActors,
        Action<string, string?> renameActor,
        string? initialActor,
        string? videoFileName,
        int audioTrackId,
        Func<Window, Task<string>> pickVideo,
        Func<SubtitleLineViewModel, string, bool>? matchesActor = null,
        Func<string, bool>? isValidName = null)
    {
        _isValidName = isValidName;
        matchesActor ??= (line, actor) => line.Actor == actor;

        var language = Se.Language.General;
        UiUtil.InitializeWindow(this, GetType().Name);
        EditorChrome.ApplyWindow(this, EditorWindowStyles.Video);
        Title = language.RenameActors;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Width = 1120;
        Height = 620;
        MinWidth = 800;
        MinHeight = 380;

        _actors = new ListBox();
        AutomationProperties.SetName(_actors, language.Actors);

        _lines = new ListBox
        {
            ItemTemplate = new FuncDataTemplate<SubtitleLineViewModel>((line, _) =>
            {
                if (line == null)
                {
                    return null;
                }

                var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 12 };
                row.Children.Add(new TextBlock { Text = new TimeCode(line.StartTime).ToString() });
                var text = new TextBlock { Text = line.Text, TextWrapping = TextWrapping.Wrap };
                Grid.SetColumn(text, 1);
                row.Children.Add(text);
                return row;
            }),
        };
        _lines.SetValue(ScrollViewer.HorizontalScrollBarVisibilityProperty, ScrollBarVisibility.Disabled);
        AutomationProperties.SetName(_lines, language.Lines);

        _name = new TextBox { PlaceholderText = language.Name };
        AutomationProperties.SetName(_name, language.Name);
        _rename = UiUtil.MakeButton(language.Rename);
        _rename.Classes.Add("primary");
        _rename.Click += (_, _) => RenameSelectedActor();
        _name.TextChanged += (_, _) => UpdateRenameButton();
        _name.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter && _rename.IsEnabled)
            {
                RenameSelectedActor();
                e.Handled = true;
            }
        };

        _player = InitVideoPlayer.MakeVideoPlayer();
        _player.FullScreenIsVisible = false;
        _player.IsVisible = false;
        _noVideo = new TextBlock
        {
            Text = language.NoVideoLoaded,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        _openVideo = UiUtil.MakeButton(language.OpenVideoFile);
        _openVideo.IsEnabled = _player.VideoPlayer is not EmptyVideoPlayer;
        _openVideo.Click += async (_, _) =>
        {
            var fileName = await pickVideo(this);
            if (!string.IsNullOrEmpty(fileName))
            {
                await OpenVideoAsync(fileName, fileName == videoFileName ? audioTrackId : -1);
            }
        };

        var editor = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 8 };
        editor.Add(_name, 0, 0);
        editor.Add(_rename, 0, 1);

        var preview = new Grid();
        preview.Children.Add(_player);
        preview.Children.Add(_noVideo);

        var body = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("170,*,*"),
            RowDefinitions = new RowDefinitions("Auto,*,Auto"),
            ColumnSpacing = 12,
            RowSpacing = 8,
        };
        body.Add(new TextBlock { Text = language.Actors, VerticalAlignment = VerticalAlignment.Center }, 0, 0);
        body.Add(new TextBlock { Text = language.Lines, VerticalAlignment = VerticalAlignment.Center }, 0, 1);
        body.Add(_openVideo, 0, 2);
        body.Add(_actors, 1, 0);
        body.Add(_lines, 1, 1);
        body.Add(preview, 1, 2);
        body.Add(editor, 2, 0, 1, 2);

        var close = UiUtil.MakeButton(language.Close);
        close.IsCancel = true;
        close.Click += (_, _) => Close();
        var layout = new Grid { RowDefinitions = new RowDefinitions("*,Auto"), RowSpacing = 12, Margin = new Thickness(12) };
        layout.Add(body, 0, 0);
        layout.Add(EditorChrome.MakeButtonBar(null, close), 1, 0);
        Content = layout;

        _actors.SelectionChanged += (_, _) =>
        {
            var actor = _actors.SelectedItem as string;
            _name.Text = actor;
            _lines.ItemsSource = actor == null
                ? Array.Empty<SubtitleLineViewModel>()
                : subtitles.Where(line => matchesActor(line, actor)).ToList();
            _lines.SelectedIndex = 0;
            UpdateRenameButton();
        };
        _lines.SelectionChanged += (_, _) => SeekToSelectedLine();
        SelectActor(initialActor);

        Opened += async (_, _) =>
        {
            UiUtil.RestoreWindowPosition(this);
            _actors.Focus();
            if (_openVideo.IsEnabled && !string.IsNullOrEmpty(videoFileName))
            {
                await OpenVideoAsync(videoFileName, audioTrackId);
            }
        };
        Closing += (_, _) => UiUtil.SaveWindowPosition(this);
        Closed += (_, _) => _player.CloseAndDisposePlayer();

        void SelectActor(string? actor)
        {
            var actors = getActors();
            _actors.SelectedIndex = -1;
            _actors.ItemsSource = actors;
            if (actors.Count > 0)
            {
                _actors.SelectedIndex = Math.Max(0, actor == null ? -1 : actors.IndexOf(actor));
            }

            _name.IsEnabled = actors.Count > 0;
            _name.PlaceholderText = actors.Count > 0 ? language.Name : language.NoActorsFound;
            UpdateRenameButton();
        }

        void RenameSelectedActor()
        {
            if (_actors.SelectedItem is not string actor || _name.Text?.Trim() is not { } newName || !CanRename(actor, newName))
            {
                return;
            }

            renameActor(actor, newName);
            SelectActor(newName);
            _name.Focus();
            _name.SelectAll();
        }
    }

    private void UpdateRenameButton()
    {
        _rename.IsEnabled = _actors.SelectedItem is string actor &&
                            _name.Text?.Trim() is { } newName && CanRename(actor, newName);
    }

    private bool CanRename(string actor, string newName) =>
        newName.Length > 0 && newName != actor && (_isValidName?.Invoke(newName) ?? true);

    private async Task OpenVideoAsync(string fileName, int audioTrackId)
    {
        if (_player.IsDisposed)
        {
            return;
        }

        _openVideo.IsEnabled = false;
        _videoReady = false;
        _noVideo.IsVisible = false;
        _player.IsVisible = true;
        try
        {
            var startSeconds = (_lines.SelectedItem as SubtitleLineViewModel)?.StartTime.TotalSeconds ?? 0;
            await _player.Open(fileName, Math.Max(0, startSeconds));
            await _player.WaitForPlayersReadyAsync();
            if (_player.IsDisposed)
            {
                return;
            }

            if (audioTrackId > 0)
            {
                _player.VideoPlayer.SetAudioTrack(audioTrackId);
            }

            _videoReady = true;
            SeekToSelectedLine();
        }
        catch (Exception exception)
        {
            Se.LogError(exception, "Rename actors video preview");
            if (!_player.IsDisposed)
            {
                _player.IsVisible = false;
                _noVideo.IsVisible = true;
            }
        }
        finally
        {
            if (!_player.IsDisposed)
            {
                _openVideo.IsEnabled = true;
            }
        }
    }

    private void SeekToSelectedLine()
    {
        if (_videoReady && _lines.SelectedItem is SubtitleLineViewModel line)
        {
            _player.VideoPlayer.Pause();
            _player.SeekTo(Math.Max(0, line.StartTime.TotalSeconds));
        }
    }
}
