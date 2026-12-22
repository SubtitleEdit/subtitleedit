using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.UiLogic.Export;
using System.Collections.Generic;

namespace Nikse.SubtitleEdit.Features.Files.ExportImageBased;

public class ExportContentAlignmentDisplay
{
    public ExportContentAlignment ContentAlignment { get; set; }
    public string DisplayName { get; set; }

    public ExportContentAlignmentDisplay(ExportContentAlignment exportAlignment, string displayName)
    {
        ContentAlignment = exportAlignment;
        DisplayName = displayName;
    }

    public override string ToString()
    {
        return DisplayName;
    }   

    public static List<ExportContentAlignmentDisplay> GetAlignments()
    {
        return new List<ExportContentAlignmentDisplay>
        {
            new ExportContentAlignmentDisplay(ExportContentAlignment.Left, Se.Language.General.Left),
            new ExportContentAlignmentDisplay(ExportContentAlignment.Center, Se.Language.General.Center),
            new ExportContentAlignmentDisplay(ExportContentAlignment.Right, Se.Language.General.Right),
            new ExportContentAlignmentDisplay(ExportContentAlignment.FromAlignment, "From alignment"),
            new ExportContentAlignmentDisplay(ExportContentAlignment.LeftDialogOnly, "Left (dialog only)"),
        };
    }
}
