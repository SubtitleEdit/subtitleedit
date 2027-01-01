using System;
using System.Runtime.InteropServices;

namespace Nikse.SubtitleEdit.Features.Main.Layout;

/// <summary>
/// Stops AppKit from adding its own "Enter Full Screen" item to the menu bar. SE's Window
/// menu already has a translated one; AppKit does not recognize it and keeps appending
/// its English item next to it, over and over during a long session.
/// </summary>
internal static partial class MacFullScreenMenuInterop
{
    private const string LibObjC = "/usr/lib/libobjc.A.dylib";

    [LibraryImport(LibObjC)]
    private static partial IntPtr objc_autoreleasePoolPush();

    [LibraryImport(LibObjC)]
    private static partial void objc_autoreleasePoolPop(IntPtr pool);

    [LibraryImport(LibObjC, StringMarshalling = StringMarshalling.Utf8)]
    private static partial IntPtr objc_getClass(string name);

    [LibraryImport(LibObjC, StringMarshalling = StringMarshalling.Utf8)]
    private static partial IntPtr sel_registerName(string name);

    [LibraryImport(LibObjC, EntryPoint = "objc_msgSend")]
    private static partial IntPtr Send(IntPtr receiver, IntPtr sel);

    [LibraryImport(LibObjC, EntryPoint = "objc_msgSend")]
    private static partial void SendPtr(IntPtr receiver, IntPtr sel, IntPtr arg);

    [LibraryImport(LibObjC, EntryPoint = "objc_msgSend")]
    private static partial IntPtr SendPtrPtr(IntPtr receiver, IntPtr sel, IntPtr arg1, IntPtr arg2);

    [LibraryImport(LibObjC, EntryPoint = "objc_msgSend")]
    private static partial IntPtr SendBool(IntPtr receiver, IntPtr sel, sbyte arg);

    [LibraryImport(LibObjC, StringMarshalling = StringMarshalling.Utf8, EntryPoint = "objc_msgSend")]
    private static partial IntPtr SendUtf8(IntPtr receiver, IntPtr sel, string arg);

    /// <summary>
    /// Call before Avalonia starts NSApplication. The value goes in the registration domain,
    /// so nothing is written to disk and a user's own "defaults write" still wins.
    /// </summary>
    public static void DisableAutomaticFullScreenMenuItem()
    {
        if (!OperatingSystem.IsMacOS())
        {
            return;
        }

        try
        {
            NativeLibrary.Load("/System/Library/Frameworks/Foundation.framework/Foundation");

            // AppKit's event loop is not running yet, so provide our own autorelease pool.
            var pool = objc_autoreleasePoolPush();
            try
            {
                var key = SendUtf8(objc_getClass("NSString"), sel_registerName("stringWithUTF8String:"), "NSFullScreenMenuItemEverywhere");
                var no = SendBool(objc_getClass("NSNumber"), sel_registerName("numberWithBool:"), 0);
                var values = SendPtrPtr(objc_getClass("NSDictionary"), sel_registerName("dictionaryWithObject:forKey:"), no, key);
                var defaults = Send(objc_getClass("NSUserDefaults"), sel_registerName("standardUserDefaults"));
                SendPtr(defaults, sel_registerName("registerDefaults:"), values);
            }
            finally
            {
                objc_autoreleasePoolPop(pool);
            }
        }
        catch
        {
            // Cosmetic only - never keep the app from starting.
        }
    }
}
