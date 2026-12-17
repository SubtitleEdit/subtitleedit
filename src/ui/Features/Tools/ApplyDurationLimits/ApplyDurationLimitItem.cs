using CommunityToolkit.Mvvm.ComponentModel;

namespace Nikse.SubtitleEdit.Features.Tools.ApplyDurationLimits;

public partial class ApplyDurationLimitItem : ObservableObject
{
    [ObservableProperty] private bool _apply;
    public string Name { get; set; }
    public int Number { get; set; }
    public string Fix { get; set; }
    public int SourceIndex { get; }

    public ApplyDurationLimitItem(bool apply, string name, int number, string fix, int sourceIndex)
    {
        Apply = apply;
        Name = name;
        Number = number;
        Fix = fix;
        SourceIndex = sourceIndex;
    }
}
