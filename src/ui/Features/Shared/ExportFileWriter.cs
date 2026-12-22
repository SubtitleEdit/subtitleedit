using Avalonia.Controls;
using Nikse.SubtitleEdit.Logic.Config;
using System;
using System.Threading.Tasks;

namespace Nikse.SubtitleEdit.Features.Shared;

/// <summary>
/// Writes a file the user picked in a save dialog. An exception out of an async command only
/// reaches the global handler, which logs it - so a locked file, a read-only folder or a full disk
/// looked like a finished export. Failures are shown here instead.
/// </summary>
public static class ExportFileWriter
{
    /// <summary>
    /// Runs <paramref name="write"/>. On failure the error is logged and shown, and false is
    /// returned, so the caller can skip its "file saved" message.
    /// </summary>
    public static async Task<bool> TryWriteAsync(Window? owner, string fileName, Func<Task> write)
    {
        try
        {
            await write();
            return true;
        }
        catch (Exception exception)
        {
            Se.LogError(exception, "Could not save file " + fileName);
            if (owner != null)
            {
                await MessageBox.Show(
                    owner,
                    Se.Language.General.Error,
                    string.Format(Se.Language.General.CouldNotSaveFileXErrorY, fileName, exception.Message),
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }

            return false;
        }
    }
}
