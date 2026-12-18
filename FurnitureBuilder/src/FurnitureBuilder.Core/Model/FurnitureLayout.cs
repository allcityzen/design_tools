using FurnitureBuilder.Core.Geometry;

namespace FurnitureBuilder.Core.Model;

/// <summary>
/// Lays out the parts of a furniture item in inches. X runs across the width, Y from the front (Y = 0) to the back,
/// Z up from the floor (Z = 0). The Rhino side scales and moves the result to where it is placed.
/// </summary>
public static class FurnitureLayout
{
    public static IReadOnlyList<Part> Build(FurnitureSpec spec) => spec.Kind switch
    {
        FurnitureKind.Table => Table(spec),
        FurnitureKind.Chair => Chair(spec),
        FurnitureKind.Desk => Desk(spec),
        FurnitureKind.Freeform => Freeform(spec),
        FurnitureKind.Stool => Stool(spec),
        FurnitureKind.Shelf => Shelf(spec),
        FurnitureKind.Frame => Frame(spec),
        _ => [],
    };

    private static BoxPart Box(string name, PartRole role, double x, double y, double z, double sx, double sy, double sz) =>
        new(name, role, new Vec3(x, y, z), new Vec3(sx, sy, sz));

    /// <summary>Four square legs from the floor to <paramref name="height"/>, set in from the edges by <paramref name="inset"/>.</summary>
    private static IEnumerable<Part> Legs(double w, double d, double leg, double inset, double height, double backHeight = -1)
    {
        var xs = new[] { inset, w - inset - leg };
        var ys = new[] { inset, d - inset - leg };
        string[] names = ["Leg front left", "Leg front right", "Leg back left", "Leg back right"];
        var i = 0;
        foreach (var y in ys)
            foreach (var x in xs)
            {
                var back = y > inset;
                var h = back && backHeight > 0 ? backHeight : height;
                yield return Box(names[i++], PartRole.Leg, x, y, 0, leg, leg, h);
            }
    }

    private static List<Part> Table(FurnitureSpec s)
    {
        double w = s.Get("width"), d = s.Get("depth"), h = s.Get("height"), t = s.Get("top");
        double leg = Math.Min(s.Get("leg"), Math.Min(w, d) / 3);
        double inset = Math.Min(s.Get("inset"), Math.Min(w, d) / 2 - leg);
        double apron = Math.Min(s.Get("apron"), h - t - 1);
        var parts = new List<Part> { Box("Top", PartRole.Top, 0, 0, h - t, w, d, t) };
        parts.AddRange(Legs(w, d, leg, inset, h - t));
        if (apron > 0)
        {
            var at = Math.Max(0.5, leg * 0.35);
            var z = h - t - apron;
            var x0 = inset + leg;
            var x1 = w - inset - leg;
            var y0 = inset + leg;
            var y1 = d - inset - leg;
            var setBack = (leg - at) / 2;
            parts.Add(Box("Apron front", PartRole.Apron, x0, inset + setBack, z, x1 - x0, at, apron));
            parts.Add(Box("Apron back", PartRole.Apron, x0, d - inset - leg + setBack, z, x1 - x0, at, apron));
            parts.Add(Box("Apron left", PartRole.Apron, inset + setBack, y0, z, at, y1 - y0, apron));
            parts.Add(Box("Apron right", PartRole.Apron, w - inset - leg + setBack, y0, z, at, y1 - y0, apron));
        }
        return parts;
    }

    private static List<Part> Chair(FurnitureSpec s)
    {
        double w = s.Get("width"), d = s.Get("depth"), sh = s.Get("seatHeight"), st = s.Get("seat");
        double bh = s.Get("backHeight"), bt = s.Get("backThickness");
        double leg = Math.Min(s.Get("leg"), Math.Min(w, d) / 3);
        var parts = new List<Part> { Box("Seat", PartRole.Seat, 0, 0, sh - st, w, d, st) };
        parts.AddRange(Legs(w, d, leg, 0, sh - st, sh + bh));
        // The back panel spans between the back posts, starting a little above the seat.
        var gap = Math.Min(3, bh / 4);
        var backT = Math.Min(bt, leg);
        parts.Add(Box("Back", PartRole.Back, leg, d - leg / 2 - backT / 2, sh + gap, w - 2 * leg, backT, bh - gap));
        return parts;
    }

    private static List<Part> Desk(FurnitureSpec s)
    {
        double w = s.Get("width"), d = s.Get("depth"), h = s.Get("height"), t = s.Get("top");
        double p = Math.Min(s.Get("panel"), w / 4), m = Math.Min(s.Get("modesty"), h - t - 1);
        var parts = new List<Part>
        {
            Box("Top", PartRole.Top, 0, 0, h - t, w, d, t),
            Box("End left", PartRole.Side, 0, 0, 0, p, d, h - t),
            Box("End right", PartRole.Side, w - p, 0, 0, p, d, h - t),
        };
        if (m > 0) parts.Add(Box("Modesty panel", PartRole.Panel, p, d - Math.Min(4, d / 4) - p, h - t - m, w - 2 * p, p, m));
        return parts;
    }

    private static List<Part> Stool(FurnitureSpec s)
    {
        double w = s.Get("width"), d = s.Get("depth"), h = s.Get("height"), st = s.Get("seat");
        double leg = Math.Min(s.Get("leg"), Math.Min(w, d) / 3), rung = Math.Min(s.Get("rung"), h - st - leg);
        var parts = new List<Part> { Box("Seat", PartRole.Seat, 0, 0, h - st, w, d, st) };
        parts.AddRange(Legs(w, d, leg, 0, h - st));
        if (rung > 0)
        {
            var r = leg * 0.6;
            var o = (leg - r) / 2;
            parts.Add(Box("Rung front", PartRole.Rung, leg, o, rung, w - 2 * leg, r, r));
            parts.Add(Box("Rung back", PartRole.Rung, leg, d - leg + o, rung, w - 2 * leg, r, r));
            parts.Add(Box("Rung left", PartRole.Rung, o, leg, rung + r, r, d - 2 * leg, r));
            parts.Add(Box("Rung right", PartRole.Rung, w - leg + o, leg, rung + r, r, d - 2 * leg, r));
        }
        return parts;
    }

    private static List<Part> Shelf(FurnitureSpec s)
    {
        double w = s.Get("width"), d = s.Get("depth"), h = s.Get("height"), b = Math.Min(s.Get("board"), w / 6);
        var shelves = (int)s.Get("shelves");
        var hasBack = s.Get("back") >= 0.5;
        var backT = hasBack ? Math.Min(0.25, d / 4) : 0;
        var inner = w - 2 * b;
        var parts = new List<Part>
        {
            Box("Side left", PartRole.Side, 0, 0, 0, b, d, h),
            Box("Side right", PartRole.Side, w - b, 0, 0, b, d, h),
            Box("Top", PartRole.Top, b, 0, h - b, inner, d - backT, b),
            Box("Bottom", PartRole.Shelf, b, 0, 0, inner, d - backT, b),
        };
        var clear = (h - 2 * b - shelves * b) / (shelves + 1);
        for (var i = 1; i <= shelves; i++)
            parts.Add(Box($"Shelf {i}", PartRole.Shelf, b, 0, b + i * clear + (i - 1) * b, inner, d - backT, b));
        if (hasBack) parts.Add(Box("Back", PartRole.Back, b, d - backT, 0, inner, backT, h));
        return parts;
    }

    private static List<Part> Frame(FurnitureSpec s)
    {
        double w = s.Get("width"), h = s.Get("height"), dp = s.Get("depth");
        var m = Math.Min(s.Get("member"), Math.Min(w, h) / 3);
        var parts = new List<Part>
        {
            Box("Stile left", PartRole.Member, 0, 0, 0, m, dp, h),
            Box("Stile right", PartRole.Member, w - m, 0, 0, m, dp, h),
            Box("Rail bottom", PartRole.Member, m, 0, 0, w - 2 * m, dp, m),
            Box("Rail top", PartRole.Member, m, 0, h - m, w - 2 * m, dp, m),
        };
        if (s.Get("infill") >= 0.5)
        {
            var t = Math.Max(0.125, dp * 0.4);
            parts.Add(Box("Infill", PartRole.Panel, m, (dp - t) / 2, m, w - 2 * m, t, h - 2 * m));
        }
        return parts;
    }

    /// <summary>
    /// A waterfall ribbon: up from the floor at the left end, across the top with an optional wave, and back down at
    /// the right end, optionally twisted along its path. Rows follow the path; each row runs across the width.
    /// </summary>
    private static List<Part> Freeform(FurnitureSpec s)
    {
        double len = s.Get("length"), w = s.Get("width"), h = s.Get("height"), t = s.Get("thickness");
        double wave = s.Get("wave"), waves = s.Get("waves"), twist = s.Get("twist") * Math.PI / 180, r = s.Get("bend");
        r = Math.Min(r, Math.Min(h, len / 2) * 0.9);

        // The centre line in the XZ plane, as control points of a cubic curve.
        var path = new List<Vec3>
        {
            new(0, 0, 0), new(0, 0, (h - r) * 0.5), new(0, 0, h - r), new(0, 0, h), new(r, 0, h),
        };
        const int topSamples = 9;
        for (var i = 1; i < topSamples; i++)
        {
            var x = r + (len - 2 * r) * i / topSamples;
            var tt = (x - r) / (len - 2 * r);
            var z = h + (waves > 0 ? wave * Math.Sin(2 * Math.PI * waves * tt) : 0);
            path.Add(new Vec3(x, 0, z));
        }
        path.AddRange([new(len - r, 0, h), new(len, 0, h), new(len, 0, h - r), new(len, 0, (h - r) * 0.5), new(len, 0, 0)]);

        const int across = 4;
        var rows = new List<IReadOnlyList<Vec3>>();
        for (var i = 0; i < path.Count; i++)
        {
            var prev = path[Math.Max(0, i - 1)];
            var next = path[Math.Min(path.Count - 1, i + 1)];
            var tangent = (next - prev).Unit();
            var along = (double)i / (path.Count - 1);
            var angle = twist * (along - 0.5) * 2;
            var row = new List<Vec3>();
            for (var j = 0; j < across; j++)
            {
                var offset = new Vec3(0, w * ((double)j / (across - 1)), 0) - new Vec3(0, w / 2, 0);
                row.Add(path[i] + offset.RotateAbout(tangent, angle) + new Vec3(0, w / 2, 0));
            }
            rows.Add(row);
        }
        return [new SheetPart("Ribbon", PartRole.Ribbon, rows, t)];
    }
}
