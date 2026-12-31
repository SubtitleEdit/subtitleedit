using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.OpenGL;
using Avalonia.OpenGL.Controls;
using Avalonia.Threading;
using Nikse.SubtitleEdit.Logic.Config;
using System;
using System.Runtime.InteropServices;

namespace Nikse.SubtitleEdit.Logic.VideoPlayers.LibMpvDynamic;

public class LibMpvDynamicOpenGlControl : OpenGlControlBase
{
    public LibMpvDynamicPlayer? _mpvPlayer;
    private bool _isInitialized;
    private string _rendererInfo = string.Empty;

    // OpenGL delegates for clearing framebuffer
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void GlClearDelegate(uint mask);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void GlClearColorDelegate(float r, float g, float b, float a);

    private GlClearDelegate? _glClear;
    private GlClearColorDelegate? _glClearColor;
    private const uint GL_COLOR_BUFFER_BIT = 0x00004000;

    public LibMpvDynamicOpenGlControl(LibMpvDynamicPlayer videoPlayerInstanceMpv)
    {
        _mpvPlayer = videoPlayerInstanceMpv;
        ClipToBounds = true;
        Cursor = new Cursor(StandardCursorType.Arrow);
    }

    public LibMpvDynamicPlayer? Player => _mpvPlayer;

    protected override void OnOpenGlInit(GlInterface gl)
    {
        base.OnOpenGlInit(gl);

        string? renderer = null;
        string? vendor = null;
        string? version = null;

        try
        {
            renderer = gl.Renderer;
            vendor = gl.Vendor;
            version = gl.Version;
            var session = OperatingSystem.IsLinux()
                ? Environment.GetEnvironmentVariable("XDG_SESSION_TYPE") ?? "unknown"
                : null;
            _rendererInfo = OpenGlRendererInfo.Describe(vendor, renderer, version, session);
            if (_mpvPlayer != null)
            {
                _mpvPlayer.OpenGlDiagnostics = _rendererInfo;
            }

            var message = $"libmpv OpenGL: {_rendererInfo}";
            Se.WriteToolsLog(message);
            if (OperatingSystem.IsLinux())
            {
                Console.Error.WriteLine(message);
            }
        }
        catch (Exception ex)
        {
            // Diagnostics must not prevent Avalonia's one-time player initialization.
            System.Diagnostics.Debug.WriteLine(ex);
        }

        ResolveGlFunctions(gl);

        if (!_isInitialized)
        {
            // An exception escaping here faults Avalonia's one-time initialization for good:
            // every later RequestNextFrameRendering is ignored, the mpv core never comes up and
            // each video open is parked forever with no picture. Log it instead of losing it.
            try
            {
                // Set up the GetProcAddress delegate for OpenGL
                _mpvPlayer?.InitializeWithOpenGL((ctx, name) =>
                {
                    try
                    {
                        return gl.GetProcAddress(name);
                    }
                    catch
                    {
                        return IntPtr.Zero;
                    }
                }, renderer);

                // Subscribe to render requests
                if (_mpvPlayer != null)
                {
                    _mpvPlayer.RequestRender += OnMpvRequestRender;
                    _mpvPlayer.PlayerSubName = OpenGlRendererInfo.GetPlayerSubName(renderer);
                    OpenGlRendererInfo.LogIfSoftwareRenderer("libmpv", vendor, renderer, version);
                }

                _isInitialized = true;
            }
            catch (Exception exception)
            {
                Se.LogError(exception, $"LibMpvDynamicOpenGlControl OnOpenGlInit: {_rendererInfo}");
            }
        }
    }

    /// <summary>
    /// Asks Avalonia for a frame, which is what runs <see cref="OnOpenGlInit"/> - and with it
    /// brings the mpv core up - the first time. A no-op once initialized.
    /// </summary>
    public void RequestInitialization()
    {
        if (!_isInitialized)
        {
            RequestNextFrameRendering();
        }
    }

    private void ResolveGlFunctions(GlInterface gl)
    {
        var clearPtr = gl.GetProcAddress("glClear");
        var clearColorPtr = gl.GetProcAddress("glClearColor");

        if (clearPtr != IntPtr.Zero)
        {
            _glClear = Marshal.GetDelegateForFunctionPointer<GlClearDelegate>(clearPtr);
        }

        if (clearColorPtr != IntPtr.Zero)
        {
            _glClearColor = Marshal.GetDelegateForFunctionPointer<GlClearColorDelegate>(clearColorPtr);
        }
    }

    private void OnMpvRequestRender()
    {
        // Request a redraw on the UI thread
        Dispatcher.UIThread.Post(RequestNextFrameRendering, DispatcherPriority.Render);
    }

    protected override void OnOpenGlRender(GlInterface gl, int fb)
    {
        // Always clear the framebuffer first to remove stale video frames
        _glClearColor?.Invoke(0f, 0f, 0f, 0f);
        _glClear?.Invoke(GL_COLOR_BUFFER_BIT);

        if (!_isInitialized || _mpvPlayer == null)
        {
            System.Diagnostics.Debug.WriteLine("Render: Not initialized or no player");
            return;
        }

        // If no file is loaded, keep the black screen and don't render
        if (string.IsNullOrEmpty(_mpvPlayer.FileName))
        {
            System.Diagnostics.Debug.WriteLine("Render: No file loaded - showing black");
            return;
        }

        var scaling = TopLevel.GetTopLevel(this)?.RenderScaling ?? 1.0;
        var size = Bounds.Size * scaling;
        var width = (int)size.Width;
        var height = (int)size.Height;

        if (width <= 0 || height <= 0)
        {
            return;
        }

        try
        {
            // Render mpv content to the framebuffer
            _mpvPlayer.RenderToFramebuffer(fb, width, height, flipY: true);
        }
        catch (Exception ex)
        {
            // Keep the message stable across resizes so the error log can throttle repeated failures.
            Se.LogError(ex, $"LibMpvDynamicOpenGlControl OnOpenGlRender: {_rendererInfo}");
        }
    }

    protected override void OnOpenGlLost()
    {
        Se.LogError($"libmpv OpenGL context lost: {_rendererInfo}");
        base.OnOpenGlLost();
    }

    protected override void OnOpenGlDeinit(GlInterface gl)
    {
        // This is the only place mpv's OpenGL render context may be freed: it runs on the render
        // thread with the GL context current, and mpv_render_context_free deletes the GPU objects
        // mpv allocated in it. But a deinit is not the same as being discarded - Avalonia also
        // deinits on a plain reparent, and layout 12 reparents the live control on purpose to keep
        // playback going - so this only completes a teardown the owner already asked for. Without
        // a pending dispose nothing happens here, exactly as before (issue #13048).
        _mpvPlayer?.FreeRenderContextIfDisposePending();

        base.OnOpenGlDeinit(gl);
    }

    public async void LoadFile(string path)
    {
        if (_mpvPlayer == null)
        {
            return;
        }

        try
        {
            await _mpvPlayer.LoadFile(path);
        }
        catch (Exception exception)
        {
            // The load task was previously discarded, hiding open failures entirely.
            Se.LogError(exception, $"mpv failed to load video file: {path}");
        }
    }

    public void TogglePlayPause()
    {
        _mpvPlayer?.PlayOrPause();
    }

    public void Unload()
    {
        _mpvPlayer?.CloseFile();
    }
}
