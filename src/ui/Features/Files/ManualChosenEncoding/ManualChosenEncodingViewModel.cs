using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Logic;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Text;

namespace Nikse.SubtitleEdit.Features.Files.ManualChosenEncoding;

public partial class ManualChosenEncodingViewModel : ObservableObject, IClosingCleanup
{
    [ObservableProperty] private string _searchText;
    [ObservableProperty] private ObservableCollection<TextEncoding> _encodings;
    [ObservableProperty] private TextEncoding? _selectedEncoding;
    [ObservableProperty] private string _currentEncodingText;
    [ObservableProperty] private string _previewText;
    [ObservableProperty] private bool _isOkEnabled;

    public Window? Window { get; set; }

    public bool OkPressed { get; private set; }

    private byte[] _fileBuffer;
    private List<TextEncoding> _allEncodings;
    private bool _dirty;
    private volatile bool _isClosing;
    private readonly System.Timers.Timer _timerSearch;

    public ManualChosenEncodingViewModel()
    {
        SearchText = string.Empty;
        _allEncodings = EncodingHelper.GetEncodings();
        Encodings = new ObservableCollection<TextEncoding>(_allEncodings);
        PreviewText = string.Empty;
        CurrentEncodingText = string.Empty;
        _fileBuffer = [];

        _timerSearch = new System.Timers.Timer(500);
        _timerSearch.Elapsed += TimerSearchElapsed;
    }

    private void TimerSearchElapsed(object? sender, System.Timers.ElapsedEventArgs e)
    {
        if (_isClosing)
        {
            return;
        }

        _timerSearch.Stop();
        if (_dirty)
        {
            Dispatcher.UIThread.Invoke(() =>
            {
                _dirty = false;
                UpdateSearchEncodings();
            });
        }

        // Guard the restart: OnClosingCleanup may have disposed the timer while this handler
        // ran, and Start() on a disposed timer throws ObjectDisposedException. (#12739)
        if (!_isClosing)
        {
            _timerSearch.Start();
        }
    }

    public void OnClosingCleanup()
    {
        _isClosing = true;
        _timerSearch.StopAndDispose(TimerSearchElapsed);
    }

    internal void UpdateSearchEncodings()
    {
        if (string.IsNullOrWhiteSpace(SearchText) && Encodings.Count == _allEncodings.Count)
        {
            return;
        }

        Encodings.Clear();
        if (string.IsNullOrWhiteSpace(SearchText))
        {
            Encodings.AddRange(_allEncodings);
            // Clearing the collection nulls the bound SelectedItem, and OK requires a non-null
            // selection - so searching and then clearing the box made OK a silent no-op.
            if (Encodings.Count > 0)
            {
                SelectedEncoding = Encodings[0];
            }

            return;
        }

        foreach (var encoding in _allEncodings)
        {
            // Match the translated UTF-8 label shown in the list as well as the stored name.
            if (encoding.DisplayName.Contains(SearchText, StringComparison.InvariantCultureIgnoreCase) ||
                (EncodingHelper.GetEncodingLabel(encoding.DisplayName)?.Contains(SearchText, StringComparison.InvariantCultureIgnoreCase) ?? false))
            {
                Encodings.Add(encoding);
            }
        }

        if (Encodings.Count > 0)
        {
            SelectedEncoding = Encodings[0];
        }
    }

    [RelayCommand]
    private void Ok()
    {
        OkPressed = true;
        Window?.Close();
    }

    [RelayCommand]
    private void Cancel()
    {
        Window?.Close();
    }

    internal void OnKeyDown(KeyEventArgs e) => UiUtil.CloseOnEscapeOrShowHelp(e, Window, "features/file", "import-subtitle-with-manually-chosen-encoding");

    internal void Initialize(string fileName)
    {
        try
        {
            using var fs = new FileStream(fileName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            var readCount = (int)Math.Min(100000, fs.Length);
            _fileBuffer = new byte[readCount];
            fs.ReadExactly(_fileBuffer, 0, readCount);
            IsOkEnabled = true;
        }
        catch
        {
            _fileBuffer = [];
            IsOkEnabled = false;
        }

        Encoding encoding;
        if (_fileBuffer.Length > 10 && _fileBuffer[0] == 0xef && _fileBuffer[1] == 0xbb && _fileBuffer[2] == 0xbf) // UTF-8 BOM
        {
            SelectedEncoding = Encodings.FirstOrDefault(e => e.DisplayName == TextEncoding.Utf8WithBom);

            _timerSearch.Start();

            Dispatcher.UIThread.Invoke(() =>
            {
                EncodingChanged();
            });

            return;
        }

        encoding = LanguageAutoDetect.GetEncodingFromFile(fileName);
        SelectedEncoding = Encodings.FirstOrDefault(e => e.Encoding.CodePage == encoding.CodePage && e.DisplayName != TextEncoding.Utf8WithBom);
        _timerSearch.Start();

        Dispatcher.UIThread.Invoke(() =>
        {
            EncodingChanged();
        });
    }

    internal void EncodingChanged(object? sender, SelectionChangedEventArgs e)
    {
        EncodingChanged();
    }

    private void EncodingChanged()
    {
        var selected = SelectedEncoding;
        if (selected == null || _fileBuffer.Length == 0)
        {
            CurrentEncodingText = string.Empty;
            PreviewText = string.Empty;
            return;
        }

        PreviewText = selected.Encoding.GetString(_fileBuffer).Replace("\0", " ");
        CurrentEncodingText = EncodingHelper.GetEncodingLabel(selected.DisplayName) ?? string.Empty;
    }

    internal void SearchTextChanged()
    {
        _dirty = true;
    }

    /// <summary>
    /// OK needs both a readable file and a selected encoding. A search that matches nothing
    /// clears the list (and with it the bound selection), which used to leave OK enabled and
    /// silently doing nothing - the caller ignores a null encoding.
    /// </summary>
    partial void OnSelectedEncodingChanged(TextEncoding? value)
    {
        IsOkEnabled = value != null && _fileBuffer.Length > 0;
    }
}