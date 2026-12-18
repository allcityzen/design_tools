using Eto.Drawing;
using Eto.Forms;
using Rhino;
using Rhino.Display;

namespace FurnitureBuilder.Rhino.UI;

/// <summary>
/// Where the builder window opens (same rule as the stair plug-in): with Rhino's four views showing, the window's top-left corner sits
/// on the Top view's top-left corner, so it covers the plan and leaves the perspective clear; otherwise on the active view's
/// top-left corner. The window is always kept wholly on the screen it lands on.
/// </summary>
internal static class WindowPlacement
{
    /// <summary>Places <paramref name="window"/> before it is shown, and keeps it on screen once its real size is known.</summary>
    public static void AtTopView(Window window, RhinoDoc doc)
    {
        Point? corner;
        try { corner = Corner(doc); }
        catch { corner = null; }
        if (corner is not { } at) return;
        // Taller than the room below the corner: shorten it (down to its least height) before moving it up.
        var planned = Planned(window);
        if (Area(at) is { } area && at.Y + planned.Height > area.Bottom)
        {
            int over = (int)Math.Ceiling(at.Y + planned.Height - area.Bottom);
            int least = Math.Max(window.MinimumSize.Height, 200);
            int cut = Math.Min(over, Math.Max(0, planned.Height - least));
            if (cut > 0 && window.ClientSize.Height > 0)
            {
                window.ClientSize = new Size(window.ClientSize.Width, window.ClientSize.Height - cut);
                planned = new Size(planned.Width, planned.Height - cut);
            }
        }
        window.Location = OnScreen(at, planned);
        void Shown(object? sender, EventArgs e)
        {
            window.Shown -= Shown;
            var fitted = OnScreen(window.Location, window.Size);
            if (fitted != window.Location) window.Location = fitted;
        }
        window.Shown += Shown;
    }

    /// <summary>The top-left corner, in screen coordinates, of the view the window should start on; null when there is none.</summary>
    internal static Point? Corner(RhinoDoc doc)
    {
        var views = doc.Views.GetStandardRhinoViews().Where(v => !v.Floating).ToList();
        var active = doc.Views.ActiveView;
        RhinoView? anchor = null;
        // Four views (or any tiled set) showing, not one maximized: the Top view.
        if (views.Count > 1 && !(active?.Maximized ?? false))
            anchor = views.FirstOrDefault(v => string.Equals(v.ActiveViewport.Name, "Top", StringComparison.OrdinalIgnoreCase));
        anchor ??= active;
        if (anchor == null) return null;
        var r = anchor.ScreenRectangle;
        if (r.Width <= 0 || r.Height <= 0) return null;
        return ToScreen(r.X, r.Y);
    }

    /// <summary>
    /// A view's corner in the window's screen units. Rhino gives a view's place in device pixels (two to a point on a Mac's
    /// retina screen); Eto places windows in points. The right screen is the one whose bounds hold the point once divided
    /// by that screen's pixels per point.
    /// </summary>
    private static Point ToScreen(int px, int py)
    {
        foreach (var screen in Screen.Screens)
        {
            float k = screen.LogicalPixelSize > 0 ? screen.LogicalPixelSize : 1;
            var at = new PointF(px / k, py / k);
            if (screen.Bounds.Contains(at)) return Point.Round(at);
        }
        return new Point(px, py);
    }

    private static Size Planned(Window window)
    {
        var size = window.Size;
        if (size.Width > 0 && size.Height > 0) return size;
        // Not shown yet: the client size plus a title bar.
        var client = window.ClientSize;
        return client.Width > 0 ? new Size(client.Width, client.Height + 28) : new Size(480, 760);
    }

    /// <summary>
    /// <paramref name="at"/> moved as little as needed for a window of <paramref name="size"/> to lie inside the working area
    /// of the screen that holds <paramref name="at"/> (the nearest screen when none does).
    /// </summary>
    internal static Point OnScreen(Point at, Size size)
    {
        if (Area(at) is not { } area) return at;
        float x = Math.Min(at.X, area.Right - size.Width), y = Math.Min(at.Y, area.Bottom - size.Height);
        x = Math.Max(x, area.X);
        y = Math.Max(y, area.Y);
        return new Point((int)Math.Round(x), (int)Math.Round(y));
    }

    /// <summary>The working area of the screen holding <paramref name="at"/>, or the nearest one; null with no screens.</summary>
    private static RectangleF? Area(Point at)
    {
        var areas = Screen.Screens.Select(s => s.WorkingArea).ToList();
        if (areas.Count == 0) return null;
        var area = areas.FirstOrDefault(a => a.Contains(at.X, at.Y), RectangleF.Empty);
        return area.IsEmpty ? areas.OrderBy(a => Distance(a, at)).First() : area;
    }

    private static float Distance(RectangleF a, Point p)
    {
        float dx = Math.Max(Math.Max(a.X - p.X, 0), p.X - a.Right), dy = Math.Max(Math.Max(a.Y - p.Y, 0), p.Y - a.Bottom);
        return dx * dx + dy * dy;
    }
}
