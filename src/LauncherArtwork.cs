using System.Drawing.Drawing2D;
using System.Reflection;

namespace MODAC2;

/// <summary>The supplied artwork is embedded so the launcher keeps its image when moved to another PC.</summary>
internal sealed class LauncherArtwork : Control
{
    private readonly Image _image;

    public LauncherArtwork()
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("MODAC2.LauncherArtwork.png")
            ?? throw new InvalidOperationException("The launcher artwork is missing.");
        using var original = Image.FromStream(stream);
        _image = new Bitmap(original);
        AccessibleName = "Asheron's Call 2: A Higher Plane Awaits artwork";
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Palette.Black);
        if (Width < 2 || Height < 2) return;
        // Fit the whole picture: keep the title, characters and original credits visible at every size.
        var scale = Math.Min((Width - 2f) / _image.Width, (Height - 2f) / _image.Height);
        var w = _image.Width * scale;
        var h = _image.Height * scale;
        var bounds = new RectangleF((Width - w) / 2, (Height - h) / 2, w, h);
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.DrawImage(_image, bounds);
        using var border = new Pen(Palette.Line);
        g.DrawRectangle(border, bounds.X, bounds.Y, bounds.Width, bounds.Height);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _image.Dispose();
        base.Dispose(disposing);
    }
}
