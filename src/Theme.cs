using System.ComponentModel;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;

namespace MODAC2;

/// <summary>Windows hooks that make the frame and the stock controls match the palette. Each is optional.</summary>
internal static class Chrome
{
    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
    private static extern int SetWindowTheme(IntPtr hwnd, string? subAppName, string? subIdList);

    private static int ColorRef(Color c) => c.R | (c.G << 8) | (c.B << 16);

    /// <summary>Black title bar, gold frame and silver caption (Windows 11); harmless where unsupported.</summary>
    public static void ColorFrame(IntPtr handle)
    {
        try
        {
            var on = 1;
            DwmSetWindowAttribute(handle, 20, ref on, 4);                         // dark title bar
            var caption = ColorRef(Palette.Black); DwmSetWindowAttribute(handle, 35, ref caption, 4);
            var border = ColorRef(Palette.Gold); DwmSetWindowAttribute(handle, 34, ref border, 4);
            var text = ColorRef(Palette.Silver); DwmSetWindowAttribute(handle, 36, ref text, 4);
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException) { }
    }

    /// <summary>Dark scroll bars and drop-down lists on the stock controls.</summary>
    public static void DarkControl(Control control)
    {
        void Apply() { try { SetWindowTheme(control.Handle, "DarkMode_Explorer", null); } catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException) { } }
        if (control.IsHandleCreated) Apply(); else control.HandleCreated += (_, _) => Apply();
    }
}

internal static class Shapes
{
    /// <summary>A rounded rectangle. Any size is accepted: a window squeezed to nothing must never make painting throw.</summary>
    public static GraphicsPath Rounded(RectangleF r, float radius)
    {
        var width = Math.Max(1f, r.Width);
        var height = Math.Max(1f, r.Height);
        var d = Math.Max(1f, Math.Min(radius * 2, Math.Min(width, height)));
        var path = new GraphicsPath();
        path.AddArc(r.X, r.Y, d, d, 180, 90);
        path.AddArc(r.X + width - d, r.Y, d, d, 270, 90);
        path.AddArc(r.X + width - d, r.Y + height - d, d, d, 0, 90);
        path.AddArc(r.X, r.Y + height - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    /// <summary>Draws letter-spaced text (the stock renderer cannot) and returns its width.</summary>
    public static float SpacedText(Graphics g, string text, Font font, Brush brush, float x, float y, float spacing)
    {
        var start = x;
        foreach (var ch in text)
        {
            // A space measures as nothing with the typographic format, so it gets a fixed width.
            if (ch == ' ') { x += font.Size * 0.55f + spacing; continue; }
            var s = ch.ToString();
            g.DrawString(s, font, brush, x, y, StringFormat.GenericTypographic);
            x += g.MeasureString(s, font, PointF.Empty, StringFormat.GenericTypographic).Width + spacing;
        }
        return x - start;
    }
}

/// <summary>A flat button drawn in the palette: gold-filled for the main action, gold-outlined for the rest.</summary>
internal sealed class GoldButton : Button
{
    private bool _hover, _down;

    public bool Primary { get; }

    public GoldButton(string text, bool primary = false)
    {
        Text = text;
        Primary = primary;
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        UseVisualStyleBackColor = false;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Font = new Font("Segoe UI Semibold", primary ? 12.5F : 9F);
        MinimumSize = primary ? new Size(200, 48) : new Size(96, 30);
        Margin = new Padding(3);
        Cursor = Cursors.Hand;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
    }

    public override Size GetPreferredSize(Size proposedSize)
    {
        var text = TextRenderer.MeasureText(Text, Font);
        return new Size(Math.Max(MinimumSize.Width, text.Width + (Primary ? 56 : 30)), Math.Max(MinimumSize.Height, text.Height + (Primary ? 24 : 12)));
    }

    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; _down = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { _down = true; Invalidate(); base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e) { _down = false; Invalidate(); base.OnMouseUp(e); }
    protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Parent?.BackColor ?? Palette.Panel);
        if (Width < 8 || Height < 8) return;
        var rect = new RectangleF(0.5f, 0.5f, Width - 2f, Height - 2f);
        using var path = Shapes.Rounded(rect, 6);
        Color textColor;

        if (!Enabled)
        {
            using (var fill = new SolidBrush(Palette.Field)) g.FillPath(fill, path);
            using (var pen = new Pen(Palette.Line)) g.DrawPath(pen, path);
            textColor = Palette.SilverDim;
        }
        else if (Primary)
        {
            using (var fill = new SolidBrush(_down ? Palette.GoldDark : _hover ? Palette.GoldLight : Palette.Gold)) g.FillPath(fill, path);
            textColor = Palette.Black;
        }
        else
        {
            using (var fill = new SolidBrush(_down ? Palette.Black : _hover ? Palette.Field : Palette.Panel)) g.FillPath(fill, path);
            using (var pen = new Pen(_hover ? Palette.Gold : Palette.Line)) g.DrawPath(pen, path);
            textColor = _hover ? Palette.SilverBright : Palette.Silver;
        }

        if (Focused && ShowFocusCues)
        {
            using var cue = new Pen(Color.FromArgb(110, Palette.SilverBright)) { DashStyle = DashStyle.Dot };
            g.DrawRectangle(cue, 4, 4, Width - 9, Height - 9);
        }
        TextRenderer.DrawText(g, Text, Font, Rectangle.Round(rect), textColor,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
    }
}

/// <summary>A quiet card with a thin border and a gold caption.</summary>
internal sealed class ThemedGroupBox : GroupBox
{
    public ThemedGroupBox()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = Palette.Panel;
        ForeColor = Palette.Silver;
        Font = new Font("Segoe UI Semibold", 8.5F);
        Padding = new Padding(10, 22, 10, 8);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var around = Parent?.BackColor ?? Palette.Black;
        g.Clear(around);
        if (Width < 40 || Height < 24) return; // squeezed to nothing: leave it blank rather than draw a broken card
        const float top = 9f;
        var rect = new RectangleF(0.5f, top + 0.5f, Width - 2f, Height - top - 2f);
        using (var path = Shapes.Rounded(rect, 8))
        {
            using (var fill = new SolidBrush(Palette.Panel)) g.FillPath(fill, path);
            using var pen = new Pen(Palette.Line);
            g.DrawPath(pen, path);
        }

        var title = Text;
        var size = TextRenderer.MeasureText(g, title, Font, Size.Empty, TextFormatFlags.NoPadding);
        var left = 16f;
        using (var gap = new SolidBrush(around)) g.FillRectangle(gap, left - 6, 0, size.Width + 32, top * 2 + 1);
        TextRenderer.DrawText(g, title, Font, new Point((int)left, (int)(top - size.Height / 2f + 1)), Palette.Gold, TextFormatFlags.NoPadding);
    }
}

/// <summary>A compact header with the crest, plain wordmark, version and build count.</summary>
internal sealed class HeaderBanner : Control
{
    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string VersionNumber { get; set; } = "";

    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string BuildNumber { get; set; } = "";

    public HeaderBanner()
    {
        Dock = DockStyle.Top;
        Height = 84;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        var r = ClientRectangle;
        if (r.Width < 2 || r.Height < 2) return;

        g.Clear(Palette.Black);

        var crest = r.Height - 22;
        Crest.DrawInsignia(g, new RectangleF(20, 11, crest, crest), true); // the MOD-AC2 insignia (0.4.59), as the icon

        var left = 20 + crest + 14;
        using var title = new Font("Segoe UI Semibold", 23F);
        using var subtitle = new Font("Segoe UI", 9F);
        TextRenderer.DrawText(g, AppInfo.Name, title, new Point(left, 10), Palette.Gold, TextFormatFlags.NoPadding);
        TextRenderer.DrawText(g, "Asheron's Call 2: Fallen Kings", subtitle, new Point(left, 49), Palette.Silver,
            TextFormatFlags.NoPadding);
        // Under the game's title: the makers' line, then the world's name (your request, 0.4.41); the open edition shows the
        // world's name alone (no personal details in anything public: Makers.cs is not exported).
        using (var world = new Font("Segoe UI Semibold", 9F))
        {
            var x = left;
#if HAS_MAKERS && !OPEN_EDITION
            TextRenderer.DrawText(g, Makers.Line, subtitle, new Point(x, 65), Palette.Silver, TextFormatFlags.NoPadding);
            x += TextRenderer.MeasureText(g, Makers.Line, subtitle, Size.Empty, TextFormatFlags.NoPadding).Width; // "…server of :Kingsland"
#endif
            TextRenderer.DrawText(g, "Kingsland", world, new Point(x, 65), Palette.Gold, TextFormatFlags.NoPadding);
        }

        // The version number and the build count, where they cannot be missed.
        using (var stamp = new Font("Segoe UI Semibold", 11F))
        {
            var version = "Version " + VersionNumber;
            var build = "Build " + BuildNumber;
            var right = r.Width - 22;
            var vSize = TextRenderer.MeasureText(g, version, stamp, Size.Empty, TextFormatFlags.NoPadding);
            var bSize = TextRenderer.MeasureText(g, build, stamp, Size.Empty, TextFormatFlags.NoPadding);
            TextRenderer.DrawText(g, version, stamp, new Point(right - vSize.Width, 22), Palette.SilverBright, TextFormatFlags.NoPadding);
            TextRenderer.DrawText(g, build, stamp, new Point(right - bSize.Width, 22 + vSize.Height + 3), Palette.Gold, TextFormatFlags.NoPadding);
        }

        using var rule = new Pen(Palette.Line);
        g.DrawLine(rule, 14, r.Height - 1, r.Width - 14, r.Height - 1);
    }
}

/// <summary>
/// A drop-down chooser drawn in the palette. Windows paints its own combo box with system colours whatever the
/// control asks for, so this draws the closed state itself and opens a dark list.
/// </summary>
internal sealed class DarkSelect : Control
{
    private sealed class DarkColors : ProfessionalColorTable
    {
        public DarkColors() { UseSystemColors = false; }
        public override Color ToolStripDropDownBackground => Palette.Field;
        public override Color ImageMarginGradientBegin => Palette.Field;
        public override Color ImageMarginGradientMiddle => Palette.Field;
        public override Color ImageMarginGradientEnd => Palette.Field;
        public override Color MenuBorder => Palette.Gold;
        public override Color MenuItemBorder => Palette.Gold;
        public override Color MenuItemSelected => Palette.GoldDark;
        public override Color MenuItemSelectedGradientBegin => Palette.GoldDark;
        public override Color MenuItemSelectedGradientEnd => Palette.GoldDark;
    }

    private readonly List<object> _items = [];
    private int _selected = -1;
    private bool _hot;

    public DarkSelect()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        TabStop = true;
        Cursor = Cursors.Hand;
        Height = 27;
    }

    public event EventHandler? SelectedIndexChanged;

    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int SelectedIndex
    {
        get => _selected;
        set
        {
            if (value == _selected || value < -1 || value >= _items.Count) return;
            _selected = value;
            Invalidate();
            SelectedIndexChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    [Browsable(false)]
    public object? SelectedItem => _selected >= 0 ? _items[_selected] : null;

    public void SetItems(IEnumerable<object> items)
    {
        _items.Clear();
        _items.AddRange(items);
        _selected = -1;
        Invalidate();
    }

    protected override void OnMouseEnter(EventArgs e) { _hot = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hot = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
    protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
    protected override void OnMouseUp(MouseEventArgs e) { if (e.Button == MouseButtons.Left) ShowList(); base.OnMouseUp(e); }

    protected override bool IsInputKey(Keys keyData) => keyData is Keys.Up or Keys.Down or Keys.Enter || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Down && _selected + 1 < _items.Count) SelectedIndex = _selected + 1;
        else if (e.KeyCode == Keys.Up && _selected > 0) SelectedIndex = _selected - 1;
        else if (e.KeyCode is Keys.Enter or Keys.Space) ShowList();
        base.OnKeyDown(e);
    }

    private void ShowList()
    {
        if (_items.Count == 0) return;
        var menu = new ContextMenuStrip
        {
            Renderer = new ToolStripProfessionalRenderer(new DarkColors()),
            BackColor = Palette.Field, ForeColor = Palette.Silver, ShowImageMargin = false, Font = Font,
            MinimumSize = new Size(Width, 0)
        };
        for (var i = 0; i < _items.Count; i++)
        {
            var index = i;
            var entry = new ToolStripMenuItem(_items[i].ToString()) { ForeColor = i == _selected ? Palette.GoldLight : Palette.Silver };
            entry.Click += (_, _) => SelectedIndex = index;
            menu.Items.Add(entry);
        }
        menu.Closed += (_, _) => BeginInvoke(menu.Dispose);
        menu.Show(this, new Point(0, Height));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Parent?.BackColor ?? Palette.Panel);
        var r = new Rectangle(0, 0, Width - 1, Height - 1);
        using (var fill = new SolidBrush(Palette.Field)) g.FillRectangle(fill, r);
        using (var pen = new Pen(_hot || Focused ? Palette.Gold : Palette.Line)) g.DrawRectangle(pen, r);
        TextRenderer.DrawText(g, SelectedItem?.ToString() ?? "", Font, new Rectangle(7, 0, Width - 30, Height),
            Palette.SilverBright, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
        var cx = Width - 14;
        var cy = Height / 2;
        using var arrow = new SolidBrush(Palette.Gold);
        g.FillPolygon(arrow, [new Point(cx - 4, cy - 2), new Point(cx + 4, cy - 2), new Point(cx, cy + 3)]);
    }
}

/// <summary>Colours the stock controls that sit inside the cards.</summary>
internal static class Skin
{
    public static void Apply(Control root)
    {
        foreach (Control c in root.Controls)
        {
            switch (c)
            {
                case TextBox t:
                    t.BorderStyle = BorderStyle.FixedSingle; t.BackColor = Palette.Field; t.ForeColor = Palette.SilverBright; break;
                case NumericUpDown n:
                    n.BorderStyle = BorderStyle.FixedSingle; n.BackColor = Palette.Field; n.ForeColor = Palette.SilverBright; Chrome.DarkControl(n); break;
                case RichTextBox rich:
                    Chrome.DarkControl(rich); break;
            }
            if (c.HasChildren) Apply(c);
        }
    }
}
