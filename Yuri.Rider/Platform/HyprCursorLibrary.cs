using System.Runtime.InteropServices;
using System.Text;
using Avalonia;

namespace Yuri.Rider.Platform;

/// <summary>
/// hyprcursor, the library Hyprland draws its cursor with, and the cairo calls that read the images it renders. The
/// libraries are loaded when an instance is created and called through function pointers: the app needs no build-time
/// reference to them, stays trimming and NativeAOT safe, and starts where they are not installed.
/// </summary>
internal sealed unsafe class HyprCursorLibrary : IDisposable {
    /// <summary>hyprcursor's SCursorImageData: one rendered frame of a shape.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct ImageData {
        /// <summary>The cairo image surface holding the pixels.</summary>
        public nint Surface;

        /// <summary>The nominal size the frame was rendered for.</summary>
        public int Size;

        /// <summary>How long the frame shows, in ms (0 when the shape is not animated).</summary>
        public int Delay;

        /// <summary>The hotspot's x, in pixels from the left of the image.</summary>
        public int HotspotX;

        /// <summary>The hotspot's y, in pixels from the top of the image.</summary>
        public int HotspotY;
    }

    /// <summary>The library names tried for hyprcursor, most recent soname first.</summary>
    private static readonly string[] HyprCursorNames = ["libhyprcursor.so.1", "libhyprcursor.so.0", "libhyprcursor.so", "hyprcursor"];

    /// <summary>The library names tried for cairo (hyprcursor renders into cairo surfaces).</summary>
    private static readonly string[] CairoNames = ["libcairo.so.2", "libcairo.so", "cairo"];

    /// <summary>cairo's CAIRO_FORMAT_ARGB32: premultiplied, native-endian ARGB, which is BGRA in memory here.</summary>
    private const int CairoFormatArgb32 = 0;

    private nint _hyprCursor;
    private nint _cairo;

    private delegate* unmanaged[Cdecl]<byte*, nint> _managerCreate;
    private delegate* unmanaged[Cdecl]<nint, void> _managerFree;
    private delegate* unmanaged[Cdecl]<nint, int> _managerIsValid;
    private delegate* unmanaged[Cdecl]<nint, uint, int> _loadThemeStyle;
    private delegate* unmanaged[Cdecl]<nint, byte*, uint, int*, nint> _getCursorImageData;
    private delegate* unmanaged[Cdecl]<nint, int, void> _imageDataFree;
    private delegate* unmanaged[Cdecl]<nint, void> _surfaceFlush;
    private delegate* unmanaged[Cdecl]<nint, int> _getFormat;
    private delegate* unmanaged[Cdecl]<nint, int> _getWidth;
    private delegate* unmanaged[Cdecl]<nint, int> _getHeight;
    private delegate* unmanaged[Cdecl]<nint, int> _getStride;
    private delegate* unmanaged[Cdecl]<nint, nint> _getData;

    /// <summary>Whether hyprcursor and cairo were found and export every function used here.</summary>
    public bool IsLoaded { get; }

    /// <summary>Loads the libraries. Read <see cref="IsLoaded" /> before using the instance.</summary>
    public HyprCursorLibrary()
    {
        IsLoaded = Load();
    }

    /// <summary>
    /// Loads the cursor theme <paramref name="theme" />: null lets hyprcursor choose, as it does for Hyprland (the
    /// <c>HYPRCURSOR_THEME</c> environment variable, else the first theme it finds). Returns zero when no theme loads.
    /// </summary>
    public nint CreateManager(string? theme)
    {
        if (!IsLoaded) {
            return 0;
        }

        nint manager;
        if (theme is null) {
            manager = _managerCreate(null);
        } else {
            byte[] name = Encoding.UTF8.GetBytes(theme + '\0');
            fixed (byte* pointer = name) {
                manager = _managerCreate(pointer);
            }
        }

        if (manager == 0) {
            return 0;
        }

        if (_managerIsValid(manager) != 0) {
            return manager;
        }

        _managerFree(manager);
        return 0;
    }

    /// <summary>Frees a manager of <see cref="CreateManager" />.</summary>
    public void FreeManager(nint manager)
    {
        if (IsLoaded && manager != 0) {
            _managerFree(manager);
        }
    }

    /// <summary>
    /// Renders the first frame of <paramref name="shape" /> at <paramref name="size" /> pixels into premultiplied BGRA
    /// rows of <paramref name="stride" /> bytes. Returns false when the shape cannot be rendered; the other values are
    /// default then.
    /// </summary>
    public bool TryRender(nint manager, string shape, uint size, out byte[] pixels, out int stride, out PixelSize imageSize,
        out PixelPoint hotSpot)
    {
        pixels = [];
        stride = 0;
        imageSize = default;
        hotSpot = default;
        if (!IsLoaded) {
            return false;
        }

        // One style (one size) serves every shape, so it stays loaded for the manager's lifetime.
        if (_loadThemeStyle(manager, size) == 0) {
            return false;
        }

        byte[] name = Encoding.UTF8.GetBytes(shape + '\0');
        nint frames;
        int count;
        fixed (byte* pointer = name) {
            frames = _getCursorImageData(manager, pointer, size, &count);
        }

        if (frames == 0 || count < 1) {
            return false;
        }

        ImageData image = *(ImageData*)Marshal.ReadIntPtr(frames);
        nint surface = image.Surface;
        int width = surface != 0 ? _getWidth(surface) : 0;
        int height = surface != 0 ? _getHeight(surface) : 0;
        int rowStride = surface != 0 ? _getStride(surface) : 0;
        bool usable = surface != 0 && _getFormat(surface) == CairoFormatArgb32 && width > 0 && height > 0 &&
                      rowStride >= width * 4;
        if (usable) {
            // The pixels are copied out before the frames are given back to hyprcursor.
            _surfaceFlush(surface);
            byte[] buffer = new byte[rowStride * height];
            fixed (byte* target = buffer) {
                Buffer.MemoryCopy((void*)_getData(surface), target, buffer.Length, buffer.Length);
            }

            pixels = buffer;
            stride = rowStride;
            imageSize = new PixelSize(width, height);
            hotSpot = new PixelPoint(image.HotspotX, image.HotspotY);
        }

        _imageDataFree(frames, count);
        return usable;
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_hyprCursor != 0) {
            NativeLibrary.Free(_hyprCursor);
            _hyprCursor = 0;
        }

        if (_cairo != 0) {
            NativeLibrary.Free(_cairo);
            _cairo = 0;
        }
    }

    /// <summary>Loads both libraries and looks up every function; false when one of them is missing.</summary>
    private bool Load()
    {
        _hyprCursor = LoadFirst(HyprCursorNames);
        _cairo = LoadFirst(CairoNames);
        return _hyprCursor != 0 && _cairo != 0
               && TryGet(_hyprCursor, "hyprcursor_manager_create", out _managerCreate)
               && TryGet(_hyprCursor, "hyprcursor_manager_free", out _managerFree)
               && TryGet(_hyprCursor, "hyprcursor_manager_valid", out _managerIsValid)
               && TryGet(_hyprCursor, "hyprcursor_load_theme_style", out _loadThemeStyle)
               && TryGet(_hyprCursor, "hyprcursor_get_cursor_image_data", out _getCursorImageData)
               && TryGet(_hyprCursor, "hyprcursor_cursor_image_data_free", out _imageDataFree)
               && TryGet(_cairo, "cairo_surface_flush", out _surfaceFlush)
               && TryGet(_cairo, "cairo_image_surface_get_format", out _getFormat)
               && TryGet(_cairo, "cairo_image_surface_get_width", out _getWidth)
               && TryGet(_cairo, "cairo_image_surface_get_height", out _getHeight)
               && TryGet(_cairo, "cairo_image_surface_get_stride", out _getStride)
               && TryGet(_cairo, "cairo_image_surface_get_data", out _getData);
    }

    /// <summary>The first library of <paramref name="names" /> that loads, or zero.</summary>
    private static nint LoadFirst(string[] names)
    {
        foreach (string name in names) {
            if (NativeLibrary.TryLoad(name, out nint handle)) {
                return handle;
            }
        }

        return 0;
    }

    // Function pointer types cannot be type arguments, so the lookup is written once per signature.

    /// <summary>Looks up an exported function; false when the library does not export it.</summary>
    private static bool TryGet(nint library, string name, out delegate* unmanaged[Cdecl]<byte*, nint> function)
    {
        function = NativeLibrary.TryGetExport(library, name, out nint address)
            ? (delegate* unmanaged[Cdecl]<byte*, nint>)address
            : null;
        return function != null;
    }

    /// <summary>Looks up an exported function; false when the library does not export it.</summary>
    private static bool TryGet(nint library, string name, out delegate* unmanaged[Cdecl]<nint, void> function)
    {
        function = NativeLibrary.TryGetExport(library, name, out nint address)
            ? (delegate* unmanaged[Cdecl]<nint, void>)address
            : null;
        return function != null;
    }

    /// <summary>Looks up an exported function; false when the library does not export it.</summary>
    private static bool TryGet(nint library, string name, out delegate* unmanaged[Cdecl]<nint, int> function)
    {
        function = NativeLibrary.TryGetExport(library, name, out nint address)
            ? (delegate* unmanaged[Cdecl]<nint, int>)address
            : null;
        return function != null;
    }

    /// <summary>Looks up an exported function; false when the library does not export it.</summary>
    private static bool TryGet(nint library, string name, out delegate* unmanaged[Cdecl]<nint, nint> function)
    {
        function = NativeLibrary.TryGetExport(library, name, out nint address)
            ? (delegate* unmanaged[Cdecl]<nint, nint>)address
            : null;
        return function != null;
    }

    /// <summary>Looks up an exported function; false when the library does not export it.</summary>
    private static bool TryGet(nint library, string name, out delegate* unmanaged[Cdecl]<nint, uint, int> function)
    {
        function = NativeLibrary.TryGetExport(library, name, out nint address)
            ? (delegate* unmanaged[Cdecl]<nint, uint, int>)address
            : null;
        return function != null;
    }

    /// <summary>Looks up an exported function; false when the library does not export it.</summary>
    private static bool TryGet(nint library, string name, out delegate* unmanaged[Cdecl]<nint, int, void> function)
    {
        function = NativeLibrary.TryGetExport(library, name, out nint address)
            ? (delegate* unmanaged[Cdecl]<nint, int, void>)address
            : null;
        return function != null;
    }

    /// <summary>Looks up an exported function; false when the library does not export it.</summary>
    private static bool TryGet(nint library, string name, out delegate* unmanaged[Cdecl]<nint, byte*, uint, int*, nint> function)
    {
        function = NativeLibrary.TryGetExport(library, name, out nint address)
            ? (delegate* unmanaged[Cdecl]<nint, byte*, uint, int*, nint>)address
            : null;
        return function != null;
    }
}
