using Avalonia.Controls;
using Nikse.SubtitleEdit.Logic.Config;
using System.Threading.Tasks;

namespace Nikse.SubtitleEdit.Features.Shared;

/// <summary>
/// The question a "Clear" action asks before it empties a list.
/// </summary>
public static class ClearListPrompt
{
    /// <summary>
    /// Asks before removing <paramref name="count"/> items (when "prompt before delete" is on).
    /// True = go ahead.
    /// </summary>
    public static async Task<bool> ConfirmAsync(Window? window, int count)
    {
        if (count == 0)
        {
            return false;
        }

        if (window == null || !Se.Settings.General.PromptBeforeDelete)
        {
            return true;
        }

        var answer = await MessageBox.Show(
            window,
            Se.Language.General.Clear,
            string.Format(Se.Language.General.DeleteXItemsQuestion, count),
            MessageBoxButtons.YesNoCancel,
            MessageBoxIcon.Question);
        return answer == MessageBoxResult.Yes;
    }
}
