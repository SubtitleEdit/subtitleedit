using CommunityToolkit.Mvvm.ComponentModel;
using Nikse.SubtitleEdit.Logic.NetflixQualityCheck;

namespace Nikse.SubtitleEdit.Features.Tools.FixNetflixErrors;

public partial class FixNetflixErrorsItem : ObservableObject
{
    [ObservableProperty] private bool _apply;
    public int Index { get; set; }
    public int? IndexDisplay { get; set; }
    public string Before { get; set; }
    public string After { get; set; }
    public string Reason { get; set; }
    public NetflixQualityController.Record Record { get; set; }
    public INetflixQualityChecker? Checker { get; set; }
    public bool CanBeFixed { get; set; }

    public FixNetflixErrorsItem(bool canBeFixed, int index, string before, string after, NetflixQualityController.Record record, INetflixQualityChecker? checker = null)
    {
        Apply = canBeFixed;
        Index = index;
        IndexDisplay = index >= 0 ? index + 1 : null;
        Before = before;
        After = after;
        Record = record;
        Checker = checker;
        Reason = record.Comment;
        CanBeFixed = canBeFixed;
    }
}
