using Avalonia.Controls;
using System;
using System.Runtime.InteropServices;

namespace Nikse.SubtitleEdit.Features.Main.Layout;

internal static partial class MacWindowsMenuInterop
{
    [LibraryImport(LibObjC, EntryPoint = "objc_msgSend")]
    private static partial IntPtr SendPtrPtrPtr(IntPtr receiver, IntPtr sel, IntPtr first, IntPtr second);

    [LibraryImport(LibObjC, EntryPoint = "objc_msgSend")]
    private static partial IntPtr SendFont(IntPtr receiver, IntPtr sel, double size, double weight);

    [LibraryImport(LibObjC, EntryPoint = "objc_msgSend")]
    private static partial double SendDouble(IntPtr receiver, IntPtr sel);

    [LibraryImport(LibObjC, EntryPoint = "objc_msgSend")]
    private static partial void SendVoidPtr(IntPtr receiver, IntPtr sel, IntPtr value);

    // NativeMenuItem has no FontWeight. Set only the AppKit attributed title, leaving
    // Avalonia in charge of the title, shortcut, checkmark and action. Never cache native
    // pointers across openings: each window installs its own menu and can rebuild it.
    internal static void EmphasizeCommands(string[] path, NativeMenuItem[] previous, NativeMenuItem[] top)
    {
        if (!OperatingSystem.IsMacOS())
        {
            return;
        }

        var app = SendPtr(objc_getClass("NSApplication"), SelSharedApplication);
        var menu = SendPtr(app, SelMainMenu);
        var nsString = objc_getClass("NSString");
        var byTitle = sel_registerName("itemWithTitle:");
        var setTitle = sel_registerName("setAttributedTitle:");
        IntPtr Find(string? title) => string.IsNullOrEmpty(title) ? IntPtr.Zero :
            SendPtrPtr(menu, byTitle, SendPtrUtf8(nsString, SelStringWithUtf8, title));

        foreach (var title in path)
        {
            menu = SendPtr(Find(title), SelSubmenu);
            if (menu == IntPtr.Zero)
            {
                return;
            }
        }

        foreach (var item in previous)
        {
            SendVoidPtr(Find(item.Header), setTitle, IntPtr.Zero);
        }

        if (top.Length == 0)
        {
            return;
        }

        var size = SendDouble(SendPtr(menu, sel_registerName("font")), sel_registerName("pointSize"));
        var font = SendFont(objc_getClass("NSFont"), sel_registerName("systemFontOfSize:weight:"), size, 0.3); // NSFontWeightSemibold
        var attributes = SendPtrPtrPtr(objc_getClass("NSDictionary"), sel_registerName("dictionaryWithObject:forKey:"),
            font, SendPtrUtf8(nsString, SelStringWithUtf8, "NSFont"));
        foreach (var item in top)
        {
            var native = Find(item.Header);
            if (native == IntPtr.Zero)
            {
                continue;
            }

            var allocated = SendPtr(objc_getClass("NSAttributedString"), sel_registerName("alloc"));
            var title = SendPtrPtrPtr(allocated, sel_registerName("initWithString:attributes:"), SendPtr(native, SelTitle), attributes);
            SendVoidPtr(native, setTitle, title);
            SendPtr(title, sel_registerName("autorelease"));
        }
    }
}
