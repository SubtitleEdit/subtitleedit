using Avalonia.Controls;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.Logic;

namespace Nikse.SubtitleEdit.Features.Tools.BatchConvert.FunctionViews;

public static class ViewImproveTimeCodes
{
    public static Control Make(BatchConvertViewModel vm)
    {
        return FunctionViewChrome.MakePanel(vm, Se.Language.Tools.BatchConvert.ImproveTimeCodesTitle,
            EditorChrome.MakeHint(Se.Language.Tools.BatchConvert.ImproveTimeCodesInfo));
    }
}
