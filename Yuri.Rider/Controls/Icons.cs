using Avalonia.Media;

namespace Yuri.Rider.Controls;

/// <summary>
/// The stroked glyphs of the app's own drawing (the tree draws its rows itself): 24 × 24 outlines, drawn with a pen.
/// Lucide 1.59.0 (ISC license, Copyright (c) Lucide Contributors); each geometry is parsed once and kept. The main
/// menu's and the file tree's heading's are JetBrains Rider 2026.3's new UI (Apache 2.0 license, Copyright JetBrains
/// s.r.o.): 16 × 16 icons, moved into the middle of the 24 × 24 grid (4 px further right and down), so that they draw
/// 16 px large and centered wherever a glyph is shown at 24.
/// </summary>
public static class Icons
{
    private static readonly Dictionary<string, Geometry> s_geometry = new(StringComparer.Ordinal);

    /// <summary>A folder's chevron.</summary>
    public static Geometry ChevronRight => Get("M9 18l6-6-6-6");

    /// <summary>A closed folder.</summary>
    public static Geometry Folder => Get("M20 20a2 2 0 0 0 2-2V8a2 2 0 0 0-2-2h-7.9a2 2 0 0 1-1.69-.9L9.6 3.9A2 2 0 0 0 7.93 3H4a2 2 0 0 0-2 2v13a2 2 0 0 0 2 2Z");

    /// <summary>An open folder.</summary>
    public static Geometry FolderOpen => Get("M6 14l1.5-2.9A2 2 0 0 1 9.24 10H20a2 2 0 0 1 1.94 2.5l-1.54 6a2 2 0 0 1-1.95 1.5H4a2 2 0 0 1-2-2V5a2 2 0 0 1 2-2h3.9a2 2 0 0 1 1.69.9l.81 1.2a2 2 0 0 0 1.67.9H18a2 2 0 0 1 2 2v2");

    /// <summary>A file.</summary>
    public static Geometry File => Get("M6 22a2 2 0 0 1-2-2V4a2 2 0 0 1 2-2h8a2.4 2.4 0 0 1 1.704.706l3.588 3.588A2.4 2.4 0 0 1 20 8v12a2 2 0 0 1-2 2z M14 2v5a1 1 0 0 0 1 1h5");

    /// <summary>A source file.</summary>
    public static Geometry FileCode => Get("M6 22a2 2 0 0 1-2-2V4a2 2 0 0 1 2-2h8a2.4 2.4 0 0 1 1.704.706l3.588 3.588A2.4 2.4 0 0 1 20 8v12a2 2 0 0 1-2 2z M14 2v5a1 1 0 0 0 1 1h5 M10 12.5 8 15l2 2.5 M14 12.5l2 2.5-2 2.5");

    /// <summary>A project or build file.</summary>
    public static Geometry FileCog => Get("M15 8a1 1 0 0 1-1-1V2a2.4 2.4 0 0 1 1.704.706l3.588 3.588A2.4 2.4 0 0 1 20 8z M20 8v12a2 2 0 0 1-2 2h-4.182 M3.305 19.53l.923 -.382 M4 10.592V4a2 2 0 0 1 2-2h8 M4.228 16.852l-.924-.383 M5.852 15.228l-.383-.923 M5.852 20.772l-.383.924 M8.148 15.228l.383 -.923 M8.53 21.696l-.382-.924 M9.773 16.852l.922 -.383 M9.773 19.148l.922.383 M4 18a3 3 0 1 0 6 0a3 3 0 1 0 -6 0z");

    /// <summary>A JSON file.</summary>
    public static Geometry FileJson => Get("M6 22a2 2 0 0 1-2-2V4a2 2 0 0 1 2-2h8a2.4 2.4 0 0 1 1.704.706l3.588 3.588A2.4 2.4 0 0 1 20 8v12a2 2 0 0 1-2 2z M14 2v5a1 1 0 0 0 1 1h5 M10 12a1 1 0 0 0-1 1v1a1 1 0 0 1-1 1 1 1 0 0 1 1 1v1a1 1 0 0 0 1 1 M14 18a1 1 0 0 0 1-1v-1a1 1 0 0 1 1-1 1 1 0 0 1-1-1v-1a1 1 0 0 0-1-1");

    /// <summary>A text or Markdown file.</summary>
    public static Geometry FileText => Get("M6 22a2 2 0 0 1-2-2V4a2 2 0 0 1 2-2h8a2.4 2.4 0 0 1 1.704.706l3.588 3.588A2.4 2.4 0 0 1 20 8v12a2 2 0 0 1-2 2z M14 2v5a1 1 0 0 0 1 1h5 M10 9H8 M16 13H8 M16 17H8");

    /// <summary>A markup (XAML) file.</summary>
    public static Geometry CodeXml => Get("M18 16l4-4-4-4 M6 8l-4 4 4 4 M14.5 4l-5 16");

    /// <summary>A package or solution.</summary>
    public static Geometry Package => Get("M11 21.73a2 2 0 0 0 2 0l7-4A2 2 0 0 0 21 16V8a2 2 0 0 0-1-1.73l-7-4a2 2 0 0 0-2 0l-7 4A2 2 0 0 0 3 8v8a2 2 0 0 0 1 1.73z M12 22V12 M3.29 7 L12 12 L20.71 7 M7.5 4.27l9 5.15");

    /// <summary>A cross: the close button.</summary>
    public static Geometry X => Get("M18 6 6 18 M6 6l12 12");

    /// <summary>A check mark: a menu row that is checked.</summary>
    public static Geometry Check => Get("M20 6 9 17l-5-5");

    /// <summary>A closed lock: a file the editor shows, but does not let be changed.</summary>
    public static Geometry Lock => Get("M5 11h14a2 2 0 0 1 2 2v7a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2v-7a2 2 0 0 1 2-2z M7 11V7a5 5 0 0 1 10 0v4");

    /// <summary>The main menu: three bars (Views/MainWindow.axaml). Rider's menu.svg, 4.5 px down so its bars sit round the middle.</summary>
    public static Geometry Menu => Get("M6 8H18 M6 12H18 M6 16H18");

    /// <summary>Every folder opened (Rider's expandAll).</summary>
    public static Geometry UnfoldVertical => Get("M8.5 10 12 6.5 15.5 10m-7 4L12 17.5l3.5-3.5");

    /// <summary>Every folder closed (Rider's collapseAll).</summary>
    public static Geometry FoldVertical => Get("M8.5 6.5 12 10l3.5-3.5m-7 11L12 14l3.5 3.5");

    /// <summary>A chevron to the left: Back.</summary>
    public static Geometry ChevronLeft => Get("M15 18l-6-6 6-6");

    /// <summary>A chevron down: the trigger of a dropdown menu or a select.</summary>
    public static Geometry ChevronDown => Get("M6 9l6 6 6-6");

    /// <summary>A dash: the window's minimize button.</summary>
    public static Geometry Minus => Get("M5 12h14");

    /// <summary>A square with round corners: the window's maximize button.</summary>
    public static Geometry Square => Get("M5 3h14a2 2 0 0 1 2 2v14a2 2 0 0 1-2 2h-14a2 2 0 0 1-2-2v-14a2 2 0 0 1 2-2z");

    /// <summary>Two squares, one behind the other: the window's restore button while it is maximized.</summary>
    public static Geometry Copy => Get("M10 8h10a2 2 0 0 1 2 2v10a2 2 0 0 1-2 2h-10a2 2 0 0 1-2-2v-10a2 2 0 0 1 2-2z M4 16c-1.1 0-2-.9-2-2V4c0-1.1.9-2 2-2h10c1.1 0 2 .9 2 2");

    /// <summary>A letter T: the settings' page of the font.</summary>
    public static Geometry Type => Get("M4 7V4h16v3 M9 20h6 M12 4v16");

    /// <summary>Three sliders: the settings' page of what else the editors do.</summary>
    public static Geometry SlidersHorizontal => Get("M21 4H14 M10 4H3 M21 12H12 M8 12H3 M21 20H16 M12 20H3 M14 2V6 M8 10V14 M16 18V22");

    private static Geometry Get(string path)
    {
        if (!s_geometry.TryGetValue(path, out var geometry))
        {
            s_geometry[path] = geometry = StreamGeometry.Parse(path);
        }

        return geometry;
    }
}
