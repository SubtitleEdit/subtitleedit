using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.Logic.Config;

namespace Nikse.SubtitleEdit.Features.Options.Settings;

public class SettingsWindow : Window
{
    private readonly SettingsViewModel _vm;

    public SettingsWindow(SettingsViewModel vm)
    {
        _vm = vm;
        UiUtil.InitializeWindow(this, GetType().Name);
        Title = Se.Language.General.Settings;
        Width = 900;
        Height = 695;
        MinWidth = 720;
        MinHeight = 500;
        CanResize = true;
        SettingsChrome.Apply(this);

        vm.Window = this;
        var page = new SettingsPage(vm);
        Content = page;

        // Without an explicit Activate/Focus the dialog can open with keyboard focus left in the
        // main window (reproducible in undocked mode with floating topmost tool windows, #13185).
        Opened += (_, _) =>
        {
            Activate();
            Dispatcher.UIThread.Post(() => page.FocusSearchBox(), DispatcherPriority.Input);
        };

        AddHandler(KeyDownEvent, (_, e) => vm.OnPreviewKeyDown(e), RoutingStrategies.Tunnel);
        Activated += (_, _) => FileTypeAssociationsManager.LoadFileTypeAssociations(vm.FileTypeAssociations, preserveEdits: true);
        Loaded += vm.Onloaded;
        Closing += vm.OnClosing;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        _vm.OnKeyDown(e);
    }
}
