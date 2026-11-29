using System.Drawing;
using System.Drawing.Drawing2D;

namespace MODAC2;

/// <summary>Black, gold and silver. Also compiled into the icon generator, so it depends on nothing else.</summary>
internal static class Palette
{
    public static readonly Color Black = Color.FromArgb(10, 10, 12);
    public static readonly Color Ink = Color.FromArgb(7, 7, 8);
    public static readonly Color Panel = Color.FromArgb(19, 19, 22);
    public static readonly Color Field = Color.FromArgb(30, 30, 35);
    public static readonly Color Line = Color.FromArgb(70, 61, 33);

    public static readonly Color GoldLight = Color.FromArgb(246, 222, 135);
    public static readonly Color Gold = Color.FromArgb(212, 175, 55);
    public static readonly Color GoldDark = Color.FromArgb(138, 106, 22);

    public static readonly Color SilverBright = Color.FromArgb(236, 236, 240);
    public static readonly Color Silver = Color.FromArgb(190, 190, 196);
    public static readonly Color SilverDim = Color.FromArgb(125, 125, 134);

    /// <summary>Only for problems; everything else stays in the three metals.</summary>
    public static readonly Color Ember = Color.FromArgb(232, 104, 92);

    public static LinearGradientBrush GoldBrush(RectangleF bounds, float angle = 90f) =>
        Metal(bounds, angle, GoldLight, Gold, GoldDark);

    public static LinearGradientBrush SilverBrush(RectangleF bounds, float angle = 90f) =>
        Metal(bounds, angle, SilverBright, Silver, SilverDim);

    private static LinearGradientBrush Metal(RectangleF bounds, float angle, Color light, Color mid, Color dark)
    {
        if (bounds.Width < 1) bounds.Width = 1;
        if (bounds.Height < 1) bounds.Height = 1;
        return new LinearGradientBrush(bounds, light, dark, angle)
        {
            InterpolationColors = new ColorBlend { Colors = [light, mid, dark], Positions = [0f, 0.45f, 1f] }
        };
    }
}
