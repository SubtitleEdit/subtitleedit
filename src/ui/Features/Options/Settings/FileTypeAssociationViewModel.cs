using CommunityToolkit.Mvvm.ComponentModel;

namespace Nikse.SubtitleEdit.Features.Options.Settings;

public partial class FileTypeAssociationViewModel : ObservableObject
{
    public string Extension { get; set; } = string.Empty;
    [ObservableProperty] private bool _isAssociated;
    public string IconPath { get; set; } = string.Empty;
    public bool InitialIsAssociated { get; set; }
}
