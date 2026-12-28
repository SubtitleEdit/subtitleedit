using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.SubtitleFormats;
using System.Collections.Generic;
using System.Text;

namespace Nikse.SubtitleEdit.Core.Interfaces
{
    public interface IFixCallbacks
    {
        bool AllowFix(Paragraph p, string action);
        void AddFixToListView(Paragraph p, string action, string before, string after);
        void AddFixToListView(Paragraph p, string action, string before, string after, bool isChecked);
        void LogStatus(string sender, string message);
        void LogStatus(string sender, string message, bool isImportant);
        void UpdateFixStatus(int fixes, string message);
        bool IsName(string candidate);
        HashSet<string> GetAbbreviations();
        void AddToTotalErrors(int count);
        void AddToDeleteIndices(int index);
        SubtitleFormat Format { get; }
        Encoding Encoding { get; }
        // Capture before FixHyphensInDialog rewrites the evidence. Standalone rules can infer it on demand.
        bool? OriginalDialogWithoutSpace => null;
        string Language { get; }
    }
}
