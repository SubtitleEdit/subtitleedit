using Avalonia.Controls;
using Avalonia.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.SubtitleFormats;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.Logic.Config;

namespace Nikse.SubtitleEdit.Features.Files.FormatProperties.DvdStudioProProperties;

/// <summary>
/// The "$Name = value" header written at the top of every DVD Studio Pro .STL file (#17396).
/// Shared by all DVD Studio Pro variants, in the main window and in batch convert.
/// </summary>
public partial class DvdStudioProPropertiesViewModel : ObservableObject
{
    [ObservableProperty] private string _header;

    public Window? Window { get; set; }

    public string FormatName { get; private set; } = new DvdStudioPro().Name;

    public bool OkPressed { get; private set; }

    public DvdStudioProPropertiesViewModel()
    {
        Header = string.IsNullOrWhiteSpace(Se.Settings.Formats.DvdStudioProHeader)
            ? SeFormats.DefaultDvdStudioProHeader
            : Se.Settings.Formats.DvdStudioProHeader;
    }

    public void Initialize(string formatName)
    {
        if (!string.IsNullOrEmpty(formatName))
        {
            FormatName = formatName;
        }
    }

    /// <summary>True for the format names of the text based DVD Studio Pro writers that use the header.</summary>
    public static bool IsDvdStudioProFormat(string? formatName)
    {
        return formatName == new DvdStudioPro().Name ||
               formatName == new DvdStudioProSpace().Name ||
               formatName == new DvdStudioProSpaceOne().Name ||
               formatName == new DvdStudioProSpaceOneSemicolon().Name ||
               formatName == new DvdStudioProSpaceGraphic().Name;
    }

    [RelayCommand]
    private void Reset()
    {
        Header = SeFormats.DefaultDvdStudioProHeader;
    }

    [RelayCommand]
    private void Ok()
    {
        var header = string.IsNullOrWhiteSpace(Header) ? SeFormats.DefaultDvdStudioProHeader : Header.Replace("\r\n", "\n").Replace("\n", "\r\n");
        Se.Settings.Formats.DvdStudioProHeader = header;
        Configuration.Settings.SubtitleSettings.DvdStudioProHeader = header;
        Se.SaveSettings();

        OkPressed = true;
        Window?.Close();
    }

    [RelayCommand]
    private void Cancel()
    {
        Window?.Close();
    }

    internal void OnKeyDown(KeyEventArgs e) => UiUtil.CloseOnEscapeOrShowHelp(e, Window, "features/file", "format-properties");
}
