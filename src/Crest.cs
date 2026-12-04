using System.Drawing;
using System.Drawing.Drawing2D;

namespace MODAC2;

/// <summary>
/// The crest: a black shield with a silver rim and a gold inner border, a gold compass rose, a bold monogram on the
/// shield and, when a label is given, a gold ribbon across its foot. Drawn in code so it stays sharp at any size; the
/// icon generator renders this same drawing.
/// </summary>
internal static class Crest
{
    private const float Design = 128f;

    /// <summary>
    /// Draws into <paramref name="box"/>. Small sizes skip the fine detail. A <paramref name="monogram"/> (the "M" for
    /// mod) is set large on the shield, and a <paramref name="label"/> adds the ribbon across its foot.
    /// </summary>
    public static void Draw(Graphics g, RectangleF box, bool detailed = true, string? label = null, string? monogram = null)
    {
        if (box.Width < 2 || box.Height < 2) return;
        var state = g.Save();
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        var scale = Math.Min(box.Width, box.Height) / Design;
        g.TranslateTransform(box.X + (box.Width - Design * scale) / 2, box.Y + (box.Height - Design * scale) / 2);
        g.ScaleTransform(scale, scale);
        var whole = new RectangleF(0, 0, Design, Design);
        var ribbon = !string.IsNullOrEmpty(label);
        var letter = !string.IsNullOrEmpty(monogram);

        using var shield = ShieldPath(0);
        using (var body = new LinearGradientBrush(whole, Color.FromArgb(24, 22, 16), Palette.Black, 90f)) g.FillPath(body, shield);

        using (var rim = Palette.SilverBrush(whole, 70f))
        using (var pen = new Pen(rim, detailed ? 6f : 9f) { LineJoin = LineJoin.Round })
            g.DrawPath(pen, shield);

        using var inner = ShieldPath(detailed ? 11f : 14f);
        using (var gold = Palette.GoldBrush(whole, 70f))
        using (var pen = new Pen(gold, detailed ? 3f : 5f) { LineJoin = LineJoin.Round })
            g.DrawPath(pen, inner);

        if (detailed)
        {
            // A faint sheen across the upper half, clipped to the shield.
            var clip = g.Save();
            using var inside = ShieldPath(6f);
            g.SetClip(inside, CombineMode.Intersect);
            using (var sheen = new LinearGradientBrush(new RectangleF(0, 0, Design, 70), Color.FromArgb(46, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), 90f))
                g.FillRectangle(sheen, 0, 0, Design, 70);
            g.Restore(clip);
        }

        // Where the middle of the shield is: higher and smaller when the ribbon takes the foot.
        var center = new PointF(64f, ribbon ? 45f : letter ? 62f : 64f);
        var k = ribbon ? 0.78f : 1f;

        // Compass rose: long rays north, east, south and west, shorter ones between. At small sizes the monogram stands alone.
        if (!letter || detailed)
        {
            var points = new PointF[16];
            for (var i = 0; i < 16; i++)
            {
                var angle = (i * 22.5 - 90) * Math.PI / 180;
                var radius = (i % 2 == 1 ? 11f : i % 4 == 0 ? 37f : 26f) * k;
                points[i] = new PointF(center.X + (float)Math.Cos(angle) * radius, center.Y + (float)Math.Sin(angle) * radius);
            }
            using (var star = Palette.GoldBrush(new RectangleF(center.X - 40 * k, center.Y - 40 * k, 80 * k, 80 * k), 55f)) g.FillPolygon(star, points);
            using (var edge = new Pen(Color.FromArgb(170, 8, 8, 10), 1.1f) { LineJoin = LineJoin.Miter }) g.DrawPolygon(edge, points);

            if (detailed && !letter)
            {
                using (var ring = Palette.SilverBrush(new RectangleF(center.X - 11 * k, center.Y - 11 * k, 22 * k, 22 * k), 60f))
                using (var pen = new Pen(ring, 3f * k))
                    g.DrawEllipse(pen, center.X - 9 * k, center.Y - 9 * k, 18 * k, 18 * k);
                using (var hole = new SolidBrush(Palette.Black)) g.FillEllipse(hole, center.X - 6.5f * k, center.Y - 6.5f * k, 13 * k, 13 * k);
                using (var dot = Palette.GoldBrush(new RectangleF(center.X - 4 * k, center.Y - 4 * k, 8 * k, 8 * k), 45f))
                    g.FillEllipse(dot, center.X - 3.5f * k, center.Y - 3.5f * k, 7 * k, 7 * k);
            }
        }

        if (letter) DrawMonogram(g, monogram!, center, ribbon, detailed);
        if (ribbon) DrawRibbon(g, label!, detailed);
        g.Restore(state);
    }

    /// <summary>
    /// The MOD-AC2 insignia (0.4.59, your "change the icon to the MOD-AC2: to a "MOD" and a "AC" insignia with a 2 and +"): the
    /// same black shield with its silver rim and gold border, "MOD" in silver across its top, a large gold "AC" in the middle,
    /// and at its foot a gold medallion bearing "2+". At the smallest sizes the lettering that cannot be read is left out: "AC"
    /// and the medallion remain.
    /// </summary>
    public static void DrawInsignia(Graphics g, RectangleF box, bool detailed = true)
    {
        if (box.Width < 2 || box.Height < 2) return;
        var state = g.Save();
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        var scale = Math.Min(box.Width, box.Height) / Design;
        g.TranslateTransform(box.X + (box.Width - Design * scale) / 2, box.Y + (box.Height - Design * scale) / 2);
        g.ScaleTransform(scale, scale);
        var whole = new RectangleF(0, 0, Design, Design);
        var small = scale * Design < 40; // 32 px and under: "AC" and the medallion only

        using var shield = ShieldPath(0);
        using (var body = new LinearGradientBrush(whole, Color.FromArgb(24, 22, 16), Palette.Black, 90f)) g.FillPath(body, shield);
        using (var rim = Palette.SilverBrush(whole, 70f))
        using (var pen = new Pen(rim, detailed ? 6f : 9f) { LineJoin = LineJoin.Round })
            g.DrawPath(pen, shield);
        using var inner = ShieldPath(detailed ? 11f : 14f);
        using (var gold = Palette.GoldBrush(whole, 70f))
        using (var pen = new Pen(gold, detailed ? 3f : 5f) { LineJoin = LineJoin.Round })
            g.DrawPath(pen, inner);
        if (detailed)
        {
            var clip = g.Save();
            using var inside = ShieldPath(6f);
            g.SetClip(inside, CombineMode.Intersect);
            using (var sheen = new LinearGradientBrush(new RectangleF(0, 0, Design, 70), Color.FromArgb(46, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), 90f))
                g.FillRectangle(sheen, 0, 0, Design, 70);
            g.Restore(clip);
        }

        using var serif = Family("Georgia", FontFamily.GenericSerif);
        using var sans = Family("Segoe UI", FontFamily.GenericSansSerif);

        // "MOD": silver capitals across the top, a thin gold rule beneath.
        if (!small)
        {
            using var mod = FittedText("MOD", sans, FontStyle.Bold, new RectangleF(40, 22, 48, 15));
            using (var outline = new Pen(Color.FromArgb(230, 8, 8, 10), 2.2f) { LineJoin = LineJoin.Round }) g.DrawPath(outline, mod);
            using (var silver = Palette.SilverBrush(mod.GetBounds(), 90f)) g.FillPath(silver, mod);
            using var rule = new Pen(Palette.GoldBrush(new RectangleF(34, 40, 60, 2), 0f), 1.6f);
            g.DrawLine(rule, 36, 41.5f, 92, 41.5f);
        }

        // "AC": the large gold letters in the middle, outlined in black.
        var acBox = small ? new RectangleF(22, 26, 84, 56) : new RectangleF(27, 45, 74, 42);
        using (var ac = FittedText("AC", serif, FontStyle.Bold, acBox))
        {
            using (var outline = new Pen(Color.FromArgb(240, 8, 8, 10), detailed ? 3.4f : 5f) { LineJoin = LineJoin.Round }) g.DrawPath(outline, ac);
            using (var gold = Palette.GoldBrush(ac.GetBounds(), 90f)) g.FillPath(gold, ac);
            if (detailed)
            {
                using var shine = new Pen(Color.FromArgb(120, Palette.GoldLight), 0.9f) { LineJoin = LineJoin.Round };
                g.DrawPath(shine, ac);
            }
        }

        // The medallion at the foot: a gold disc with a black ring, "2+" cut into it.
        var disc = small ? new RectangleF(48, 86, 32, 32) : new RectangleF(49, 88, 30, 30);
        using (var face = Palette.GoldBrush(disc, 60f)) g.FillEllipse(face, disc);
        using (var ring = new Pen(Color.FromArgb(240, 8, 8, 10), small ? 3f : 2.2f)) g.DrawEllipse(ring, disc);
        if (!small || scale * Design >= 24)
        {
            using var mark = FittedText("2+", sans, FontStyle.Bold, RectangleF.Inflate(disc, -disc.Width * 0.2f, -disc.Height * 0.24f));
            using var ink = new SolidBrush(Palette.Black);
            g.FillPath(ink, mark);
        }
        g.Restore(state);
    }

    /// <summary>The "M": gold, with a black outline so it stands clear of the compass rose behind it.</summary>
    private static void DrawMonogram(Graphics g, string text, PointF center, bool ribbon, bool detailed)
    {
        var size = ribbon ? new SizeF(40, 31) : new SizeF(58, 48);
        using var family = Family("Georgia", FontFamily.GenericSerif);
        using var letter = FittedText(text, family, FontStyle.Bold, new RectangleF(center.X - size.Width / 2, center.Y - size.Height / 2, size.Width, size.Height));
        using (var outline = new Pen(Color.FromArgb(240, 8, 8, 10), detailed ? 3.4f : 4.4f) { LineJoin = LineJoin.Round })
            g.DrawPath(outline, letter);
        using (var gold = Palette.GoldBrush(letter.GetBounds(), 90f)) g.FillPath(gold, letter);
        if (detailed)
        {
            // A thin pale edge along the upper left, as if lit from there.
            using var shine = new Pen(Color.FromArgb(120, Palette.GoldLight), 0.9f) { LineJoin = LineJoin.Round };
            g.DrawPath(shine, letter);
        }
    }

    /// <summary>A gold ribbon with swallow-tail ends across the foot of the shield, the label engraved in black.</summary>
    private static void DrawRibbon(Graphics g, string label, bool detailed)
    {
        PointF[] band = [new(3, 79), new(125, 79), new(116, 97), new(125, 115), new(3, 115), new(12, 97)];
        using (var gold = Palette.GoldBrush(new RectangleF(0, 79, Design, 36), 90f)) g.FillPolygon(gold, band);
        using (var edge = new Pen(Color.FromArgb(235, 10, 10, 12), 2.4f) { LineJoin = LineJoin.Round }) g.DrawPolygon(edge, band);
        if (detailed)
        {
            using var light = new Pen(Color.FromArgb(150, Palette.GoldLight), 1.1f);
            using var shade = new Pen(Color.FromArgb(150, Palette.GoldDark), 1.1f);
            g.DrawLine(light, 17, 81.6f, 111, 81.6f);
            g.DrawLine(shade, 17, 112.4f, 111, 112.4f);
        }

        using var family = Family("Segoe UI", FontFamily.GenericSansSerif);
        using var text = FittedText(label, family, FontStyle.Bold, new RectangleF(64 - 48, 97.2f - 11, 96, 22));
        if (detailed)
        {
            // A pale edge below and to the right makes the lettering look cut into the metal.
            using var raised = (GraphicsPath)text.Clone();
            using var nudge = new Matrix();
            nudge.Translate(0.7f, 0.9f);
            raised.Transform(nudge);
            using var pale = new SolidBrush(Color.FromArgb(170, Palette.GoldLight));
            g.FillPath(pale, raised);
        }
        using var ink = new SolidBrush(Palette.Black);
        g.FillPath(ink, text);
    }

    /// <summary>Text as an outline, so it scales like the rest of the drawing: fitted into <paramref name="box"/> and centred in it.</summary>
    private static GraphicsPath FittedText(string text, FontFamily family, FontStyle style, RectangleF box)
    {
        var path = new GraphicsPath();
        path.AddString(text, family, (int)style, 100f, PointF.Empty, StringFormat.GenericTypographic);
        var bounds = path.GetBounds();
        if (bounds.Width < 1 || bounds.Height < 1) return path;
        var fit = Math.Min(box.Width / bounds.Width, box.Height / bounds.Height);
        using var place = new Matrix();
        place.Translate(box.X + box.Width / 2, box.Y + box.Height / 2);
        place.Scale(fit, fit);
        place.Translate(-(bounds.X + bounds.Width / 2), -(bounds.Y + bounds.Height / 2));
        path.Transform(place);
        return path;
    }

    private static FontFamily Family(string name, FontFamily fallback)
    {
        try { return new FontFamily(name); }
        catch (ArgumentException) { return fallback; }
    }

    /// <summary>A shield with a raised centre peak and a pointed foot; <paramref name="inset"/> shrinks it toward the middle.</summary>
    private static GraphicsPath ShieldPath(float inset)
    {
        var path = new GraphicsPath();
        path.StartFigure();
        path.AddBezier(12, 18, 36, 24, 52, 15, 64, 5);
        path.AddBezier(64, 5, 76, 15, 92, 24, 116, 18);
        path.AddLine(116, 18, 116, 62);
        path.AddBezier(116, 62, 116, 96, 92, 116, 64, 124);
        path.AddBezier(64, 124, 36, 116, 12, 96, 12, 62);
        path.AddLine(12, 62, 12, 18);
        path.CloseFigure();
        if (inset > 0)
        {
            var k = (64f - inset) / 64f;
            using var matrix = new Matrix();
            matrix.Translate(64, 66);
            matrix.Scale(k, k);
            matrix.Translate(-64, -66);
            path.Transform(matrix);
        }
        return path;
    }
}
