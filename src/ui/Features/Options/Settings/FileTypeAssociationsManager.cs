using Avalonia.Controls;
using Avalonia.Platform;
using Nikse.SubtitleEdit.Features.Shared;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.Logic.Platform.Windows;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace Nikse.SubtitleEdit.Features.Options.Settings;

public static class FileTypeAssociationsManager
{
    public static void LoadFileTypeAssociations(IEnumerable<FileTypeAssociationViewModel> items, bool preserveEdits = false)
    {
        if (OperatingSystem.IsWindows())
        {
            Refresh(items, FileTypeAssociationsHelper.IsDefault, preserveEdits);
        }
    }

    internal static List<string> Refresh(IEnumerable<FileTypeAssociationViewModel> items,
        Func<string, bool> isDefault, bool preserveEdits = false)
    {
        var unresolved = new List<string>();
        foreach (var item in items)
        {
            var edited = item.IsAssociated != item.InitialIsAssociated;
            if (edited && preserveEdits)
            {
                continue;
            }

            var actual = isDefault(item.Extension);
            if (edited && actual != item.IsAssociated)
            {
                unresolved.Add(item.Extension);
            }

            item.InitialIsAssociated = actual;
            item.IsAssociated = actual;
        }

        return unresolved;
    }

    public static async Task SaveFileTypeAssociationsAsync(
        IEnumerable<FileTypeAssociationViewModel> fileTypeAssociations,
        Window? window)
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var items = fileTypeAssociations.ToList();
        if (!items.Any(item => item.IsAssociated != item.InitialIsAssociated))
        {
            return;
        }

        try
        {
            var exePath = Environment.ProcessPath ?? throw new InvalidOperationException("Cannot locate Subtitle Edit.");
            // Resolve Avalonia assets on the UI thread before updating the registry.
            var formats = items.Select(item => (item.Extension, GetIconPath(item))).ToList();
            await FileTypeAssociationsHelper.RegisterAsync(exePath, formats);

            var unresolved = Refresh(items, FileTypeAssociationsHelper.IsDefault);
            if (unresolved.Count > 0)
            {
                await ShowFileAssociationMessageAsync(window,
                    string.Format(Se.Language.Options.Settings.FileAssociationsPendingX, string.Join(", ", unresolved)),
                    openSettings: true, registered: true);
            }
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException)
        {
            Se.LogError(ex, "SaveFileTypeAssociations - Access denied");
            await ShowFileAssociationMessageAsync(
                window,
                Se.Language.Options.Settings.FileAssociationsRestricted,
                openSettings: true);
        }
        catch (Exception ex)
        {
            Se.LogError(ex, "SaveFileTypeAssociations - Unexpected error");
            await ShowFileAssociationMessageAsync(
                window,
                string.Format(Se.Language.General.ErrorX, ex.Message),
                openSettings: false);
        }
    }

    private static string GetIconPath(FileTypeAssociationViewModel item)
    {
        var folder = Path.Combine(Se.DataFolder, "FileTypes");
        if (!Directory.Exists(folder))
        {
            Directory.CreateDirectory(folder);
        }

        var iconFileName = Path.Combine(folder, item.Extension.TrimStart('.') + ".ico");

        if (!File.Exists(iconFileName))
        {
            try
            {
                var uri = new Uri(item.IconPath);
                using var stream = AssetLoader.Open(uri);
                if (stream != null && item.IconPath.EndsWith(".ico", StringComparison.OrdinalIgnoreCase))
                {
                    using var fileStream = new FileStream(iconFileName, FileMode.Create, FileAccess.Write);
                    stream.CopyTo(fileStream);
                }
            }
            catch (Exception ex)
            {
                Se.LogError(ex, "GetIconPath");
            }
        }

        return File.Exists(iconFileName) ? iconFileName : string.Empty;
    }

    private static async Task ShowFileAssociationMessageAsync(
        Window? window,
        string message,
        bool openSettings, bool registered = false)
    {
        if (window == null || window.IsClosing())
        {
            return;
        }

        if (openSettings)
        {
            message += Environment.NewLine + Environment.NewLine + Se.Language.Options.Settings.OpenWindowsFileAssociations;
        }

        var buttons = openSettings ? MessageBoxButtons.YesNo : MessageBoxButtons.OK;
        var result = await MessageBox.Show(
            window,
            Se.Language.Options.Settings.FileTypeAssociations,
            message,
            buttons,
            MessageBoxIcon.Warning);

        if (result == MessageBoxResult.Yes && openSettings)
        {
            try
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                {
                    FileName = registered && OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22621)
                        ? "ms-settings:defaultapps?registeredAppUser=SubtitleEdit5"
                        : "ms-settings:defaultapps",
                    UseShellExecute = true,
                });
            }
            catch (Exception ex)
            {
                Se.LogError(ex, "ShowFileAssociationMessageAsync - OpenWindowsDefaultAppsSettings");
            }
        }
    }
}
