using System.Globalization;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace MODAC2.Trailer;

/// <summary>
/// Vertical 9:16 TikTok commercial for Mod-AC2 / Asheron's Call 2: Fallen Kings (1080 x 1920, 30 fps H.264 MP4).
/// Invoked with: <c>Trailer --tiktok --root REPO [--out MP4] [--frames DIR]</c>.
/// Reuses real 2002 client captures, bespoke artwork, live MOD-AC2Server Tool renders and live 3D World Craft flyovers.
/// </summary>
internal static class TikTokCommercial
{
    private const int W = 1080, H = 1920, Fps = 30, Bitrate = 950_000;
    private static readonly Typeface ExtraBold = new(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);
    private static readonly Typeface SemiBold = new(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
    private static readonly Typeface Regular = new(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);

    private static readonly SolidColorBrush White = Frozen(Color.FromRgb(247, 250, 255));
    private static readonly SolidColorBrush GoldLight = Frozen(Color.FromRgb(246, 222, 135));
    private static readonly SolidColorBrush Gold = Frozen(Color.FromRgb(212, 175, 55));
    private static readonly SolidColorBrush GoldDark = Frozen(Color.FromRgb(138, 106, 22));
    private static readonly SolidColorBrush Silver = Frozen(Color.FromRgb(216, 222, 234));
    private static readonly SolidColorBrush BgTop = Frozen(Color.FromRgb(8, 10, 14));
    private static readonly SolidColorBrush BgBot = Frozen(Color.FromRgb(14, 16, 22));
    private static readonly Pen GoldPen = new(Gold, 3) { LineJoin = PenLineJoin.Round };

    private sealed record Beat(
        string Key,
        double Seconds,
        string Eyebrow,
        string Headline,
        string Sub,
        Func<double, BitmapSource> FrameAt,
        Point PanFrom,
        Point PanTo,
        bool EmphasizeHero = false,
        bool ShowCrest = false,
        bool FitWhole = false);

    static TikTokCommercial() => GoldPen.Freeze();

    private static SolidColorBrush Frozen(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }

    public static int Run(string[] args)
    {
        string? Arg(string name) { var i = Array.IndexOf(args, name); return i >= 0 && i + 1 < args.Length ? args[i + 1] : null; }
        var root = Path.GetFullPath(Arg("--root") ?? ".");
        var outDir = Path.Combine(root, "artifacts", "tiktok-commercial");
        var output = Path.GetFullPath(Arg("--out") ?? Path.Combine(outDir, "kingsland-tiktok.mp4"));
        var framesDir = Path.GetFullPath(Arg("--frames") ?? Path.Combine(outDir, "frames"));
        Directory.CreateDirectory(Path.GetDirectoryName(output)!);
        Directory.CreateDirectory(framesDir);
        _ = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };

        Console.WriteLine("Loading TikTok commercial visuals...");
        var launcherArt = Film.LoadFileImage(Path.Combine(root, "src", "Assets", "launcher-artwork.png"));
        var staffArt = Film.LoadFileImage(Path.Combine(root, "player", "Art", "header.jpg"));
        var toolShots = Film.ServerToolShots();
        var craft = new CraftFilm(root, 1200, 760);

        BitmapSource Shot(string name) => Film.Game(root, name);
        var beats = new List<Beat>
        {
            new("01-hook", 3.0, "ASHERON'S CALL 2 · FALLEN KINGS", "IT'S BACK ONLINE.", "Play Kingsland live on the 2002 game engine",
                _ => launcherArt, new(0.25, 0.50), new(0.75, 0.44), EmphasizeHero: true),
            new("02-world", 3.1, "OPEN WORLD MMO", "EXPLORE KINGSLAND", "Towns, portals, lifestones & 1,400+ quests",
                _ => Shot("player-art-up170"), new(0.25, 0.55), new(0.75, 0.35)),
            new("03-combat", 2.6, "REAL 2002 COMBAT", "MELEE, BOWS & MAGIC", "Crits, parries, shields & hunting creatures",
                _ => Shot("combat-6"), new(0.60, 0.55), new(0.35, 0.40)),
            new("04-spells", 2.6, "MAGIC & AFFLICTIONS", "SPELLS COME ALIVE", "Bolts, burns, curses & vault stories",
                _ => Shot("magic-3"), new(0.45, 0.65), new(0.55, 0.30)),
            new("05-dungeons", 2.8, "80+ DUNGEONS", "RAID DARK DEPTHS", "Torchlight, wardens & 3,992 graded drops",
                _ => Shot("hovel-2"), new(0.35, 0.50), new(0.65, 0.42)),
            new("06-remastery", 3.0, "REMASTERY GRADE 9", "CLASSIC LOOK, UPGRADED", "2x sharp textures, smooth models & meadows",
                _ => Shot("grass-far-a"), new(0.25, 0.55), new(0.75, 0.42)),
            new("07-servertool", 3.2, "MOD-AC2SERVER TOOL", "HOST YOUR OWN WORLD", "Guided LAN or internet setup in minutes",
                _ => toolShots["moderate"], new(0.35, 0.42), new(0.48, 0.48), FitWhole: true),
            new("08-worldcraft", 4.3, "MOD-AC2 WORLD CRAFT 1", "BUILD WORLDS IN 3D", "Edit terrain, camps, NPCs & push changes live",
                craft.RenderFlyover, new(0.50, 0.50), new(0.50, 0.50), FitWhole: true),
            new("09-staff-light", 3.4, "MOD-AC2S PLAYER", "STEP INTO THE LIGHT", "Friends Messenger, Direct Servers & auto-updates",
                _ => staffArt, new(0.56, 0.46), new(0.70, 0.38), EmphasizeHero: true),
            new("10-nonprofit", 3.3, "100% NON-PROFIT · OPEN SOURCE", "CLASS AI & COMMUNITY", "Started as an AI class experiment · Built with AC2 sponsors on Discord & Search",
                _ => Shot("craftbench-open"), new(0.20, 0.45), new(0.55, 0.48)),
            new("11-cta", 4.2, "FREE FOR WINDOWS 10 & 11", "WWW.MOD-AC2.NET", "Download Player · Server Tool · World Craft 1\nGitHub Open Edition: GH-Plus-AC2 (AGPL-3.0)",
                _ => staffArt, new(0.58, 0.48), new(0.68, 0.40), EmphasizeHero: true, ShowCrest: true),
        };

        var totalSeconds = beats.Sum(b => b.Seconds);
        Console.WriteLine($"Rendering {beats.Count} vertical beats ({totalSeconds:0.0}s @ {W}x{H} {Fps}fps)...");
        var target = new RenderTargetBitmap(W, H, 96, 96, PixelFormats.Pbgra32);
        var pixels = new byte[W * H * 4];
        double elapsed = 0;

        try
        {
            using var writer = new MfWriter(output, W, H, Fps, Bitrate);
            for (var bi = 0; bi < beats.Count; bi++)
            {
                var beat = beats[bi];
                var frames = Math.Max(1, (int)Math.Round(beat.Seconds * Fps));
                for (var f = 0; f < frames; f++)
                {
                    var t = frames <= 1 ? 0 : f / (double)(frames - 1);
                    var globalT = Math.Clamp((elapsed + f / (double)Fps) / totalSeconds, 0, 1);
                    var frameVisual = RenderBeat(beat, t, f / (double)Fps, globalT);
                    target.Clear();
                    target.Render(frameVisual);
                    target.CopyPixels(pixels, W * 4, 0);
                    writer.Write(pixels);
                    if (f == frames / 2)
                    {
                        var shotFile = Path.Combine(framesDir, $"{beat.Key}.jpg");
                        Film.SaveJpeg(target, shotFile);
                    }
                }
                elapsed += beat.Seconds;
                Console.Write('.');
            }
            Console.WriteLine();
            Console.WriteLine($"Rendered {writer.Frames} frames ({elapsed:0.0}s) -> {output} ({new FileInfo(output).Length / 1048576.0:0.1} MB)");
        }
        finally
        {
            craft.Close();
        }

        // Write captions/script summary beside the video for easy TikTok posting.
        var script = new StringBuilder();
        script.AppendLine("# Kingsland / Mod-AC2 TikTok Commercial (9:16 Vertical MP4)");
        script.AppendLine($"Output: {output}");
        script.AppendLine($"Format: {W}x{H} @ {Fps} fps, {totalSeconds:0.1}s, H.264 MP4");
        script.AppendLine();
        foreach (var b in beats)
            script.AppendLine($"- [{b.Key} | {b.Seconds:0.1}s] {b.Eyebrow} — {b.Headline} | {b.Sub.Replace('\n', ' ')}");
        script.AppendLine();
        script.AppendLine("Suggested TikTok caption:");
        script.AppendLine("Asheron's Call 2: Fallen Kings is back online! Explore Kingsland, host your own server, or build worlds in 3D with World Craft 1. 100% Non-Profit — started as a college class AI experiment with AC2 community sponsors & friends. Play free: www.mod-ac2.net #AsheronsCall2 #AC2 #MMORPG #RetroGaming #IndieDev #OpenSource");
        File.WriteAllText(Path.Combine(outDir, "storyboard.md"), script.ToString(), new UTF8Encoding(false));
        return 0;
    }

    private static DrawingVisual RenderBeat(Beat beat, double t, double localTime, double globalProgress)
    {
        var visual = new DrawingVisual();
        using var dc = visual.RenderOpen();

        // Dark obsidian base gradient
        dc.DrawRectangle(new LinearGradientBrush(BgTop.Color, BgBot.Color, 90), null, new Rect(0, 0, W, H));

        var img = beat.FrameAt(t);
        var ease = t * t * (3 - 2 * t);

        // Full-bleed atmospheric backdrop panning behind everything
        DrawCoverPan(dc, img, new Rect(0, 0, W, H), ease, 1.12, 1.24, beat.PanFrom, beat.PanTo);
        dc.DrawRectangle(Frozen(Color.FromArgb(beat.EmphasizeHero ? (byte)175 : (byte)205, 7, 9, 14)), null, new Rect(0, 0, W, H));

        // Top & bottom atmospheric vignette inside safe zone
        var topScrim = new LinearGradientBrush(Color.FromArgb(230, 8, 10, 14), Color.FromArgb(0, 8, 10, 14), 90);
        dc.DrawRectangle(topScrim, null, new Rect(0, 0, W, 500));
        var botScrim = new LinearGradientBrush(Color.FromArgb(0, 8, 10, 14), Color.FromArgb(245, 8, 10, 14), 90);
        dc.DrawRectangle(botScrim, null, new Rect(0, 1180, W, H - 1180));

        // Entry pop alpha
        var fadeIn = Math.Clamp(localTime / 0.22, 0, 1);
        var fadeOut = Math.Clamp((beat.Seconds - localTime) / 0.20, 0, 1);
        var opacity = Math.Min(fadeIn, fadeOut);

        dc.PushOpacity(opacity);

        // 1) Eyebrow pill (safe top: y = 185)
        var eyebrowText = MakeText(beat.Eyebrow, SemiBold, 25, GoldLight, 880);
        var pillW = Math.Min(920, eyebrowText.Width + 56);
        var pillRect = new Rect((W - pillW) / 2, 182, pillW, 48);
        dc.DrawRoundedRectangle(Frozen(Color.FromArgb(210, 19, 21, 28)), GoldPen, pillRect, 24, 24);
        DrawShadowedText(dc, eyebrowText, new Point((W - eyebrowText.Width) / 2, 190));

        // 2) Headline (safe top: y = 250..420)
        var headline = MakeText(beat.Headline, ExtraBold, beat.ShowCrest ? 68 : 62, White, 940);
        headline.TextAlignment = TextAlignment.Center;
        var headY = 252 + (1 - fadeIn) * 18;
        DrawShadowedText(dc, headline, new Point((W - headline.MaxTextWidth) / 2, headY));

        // Gold accent bar under headline
        var barW = 140 + 80 * ease;
        dc.DrawRoundedRectangle(Gold, null, new Rect((W - barW) / 2, headY + headline.Height + 16, barW, 5), 2.5, 2.5);

        // 3) Center Hero / Gameplay Showcase card (y = 470..1235, well inside safe zone)
        var stage = new Rect(54, 470, W - 108, 765);
        dc.DrawRoundedRectangle(Frozen(Color.FromArgb(220, 4, 6, 10)), null, new Rect(stage.X + 8, stage.Y + 12, stage.Width, stage.Height), 26, 26);

        var clip = new RectangleGeometry(stage, 24, 24);
        dc.PushClip(clip);
        if (beat.FitWhole)
        {
            DrawFit(dc, img, stage, ease);
        }
        else
        {
            DrawCoverPan(dc, img, stage, ease, 1.03, 1.12, beat.PanFrom, beat.PanTo);
            // Subtle inner edge darkening to fuse frame cleanly with gold border
            var edgeVignette = new LinearGradientBrush(Color.FromArgb(25, 0, 0, 0), Color.FromArgb(95, 0, 0, 0), 90);
            dc.DrawRectangle(edgeVignette, null, stage);
        }
        if (beat.ShowCrest) DrawCrestBadge(dc, new Point(116, stage.Y + 46), 72);
        dc.Pop();
        dc.DrawRoundedRectangle(null, GoldPen, stage, 24, 24);

        // 4) Lower caption / story callout (y = 1272..1445)
        var subText = MakeText(beat.Sub, SemiBold, 34, Silver, 900);
        subText.TextAlignment = TextAlignment.Center;
        DrawShadowedText(dc, subText, new Point((W - subText.MaxTextWidth) / 2, 1278));

        dc.Pop();

        // 5) Persistent clean bottom CTA & progress bar (y = 1455..1525, safely above TikTok UI!)
        var footer = MakeText("WWW.MOD-AC2.NET   ·   PLAYER  ·  SERVER TOOL  ·  WORLD CRAFT 1", SemiBold, 22, GoldLight, 960);
        footer.TextAlignment = TextAlignment.Center;
        DrawShadowedText(dc, footer, new Point((W - footer.MaxTextWidth) / 2, 1468));

        var track = new Rect(140, 1514, W - 280, 6);
        dc.DrawRoundedRectangle(Frozen(Color.FromArgb(90, 255, 255, 255)), null, track, 3, 3);
        dc.DrawRoundedRectangle(Gold, null, new Rect(track.X, track.Y, Math.Max(6, track.Width * globalProgress), track.Height), 3, 3);

        return visual;
    }

    private static void DrawFit(DrawingContext dc, BitmapSource image, Rect dst, double ease)
    {
        dc.DrawRectangle(Frozen(Color.FromRgb(11, 16, 28)), null, dst);
        var padX = 18.0;
        var padY = 18.0;
        var availW = dst.Width - padX * 2;
        var availH = dst.Height - padY * 2;
        var scale = Math.Min(availW / image.PixelWidth, availH / image.PixelHeight) * (0.98 + 0.03 * ease);
        var w = image.PixelWidth * scale;
        var h = image.PixelHeight * scale;
        var rect = new Rect(dst.X + (dst.Width - w) / 2, dst.Y + (dst.Height - h) / 2, w, h);
        dc.DrawRoundedRectangle(Frozen(Color.FromArgb(140, 0, 0, 0)), null, new Rect(rect.X + 4, rect.Y + 6, rect.Width, rect.Height), 12, 12);
        dc.DrawImage(image, rect);
    }

    private static void DrawCoverPan(DrawingContext dc, BitmapSource image, Rect dst, double ease, double zoomFrom, double zoomTo, Point from, Point to)
    {
        var scale = Math.Max(dst.Width / image.PixelWidth, dst.Height / image.PixelHeight) * (zoomFrom + (zoomTo - zoomFrom) * ease);
        var w = image.PixelWidth * scale;
        var h = image.PixelHeight * scale;
        var fx = from.X + (to.X - from.X) * ease;
        var fy = from.Y + (to.Y - from.Y) * ease;
        dc.PushClip(new RectangleGeometry(dst));
        dc.DrawImage(image, new Rect(dst.X - (w - dst.Width) * fx, dst.Y - (h - dst.Height) * fy, w, h));
        dc.Pop();
    }

    private static void DrawCrestBadge(DrawingContext dc, Point topLeft, double size)
    {
        var x = topLeft.X; var y = topLeft.Y;
        var shield = new StreamGeometry();
        using (var ctx = shield.Open())
        {
            ctx.BeginFigure(new Point(x + size * 0.5, y), true, true);
            ctx.LineTo(new Point(x + size * 0.96, y + size * 0.18), true, false);
            ctx.LineTo(new Point(x + size * 0.90, y + size * 0.72), true, false);
            ctx.LineTo(new Point(x + size * 0.5, y + size * 1.15), true, false);
            ctx.LineTo(new Point(x + size * 0.10, y + size * 0.72), true, false);
            ctx.LineTo(new Point(x + size * 0.04, y + size * 0.18), true, false);
        }
        shield.Freeze();
        var crestPen = new Pen(GoldLight, 3.2); crestPen.Freeze();
        dc.DrawGeometry(Frozen(Color.FromArgb(225, 16, 18, 24)), crestPen, shield);
        var mark = MakeText("AC2", ExtraBold, 22, GoldLight, size);
        mark.TextAlignment = TextAlignment.Center;
        dc.DrawText(mark, new Point(x, y + size * 0.36));
    }

    private static FormattedText MakeText(string text, Typeface face, double size, Brush brush, double maxWidth) =>
        new(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, face, size, brush, 1.0) { MaxTextWidth = maxWidth };

    private static void DrawShadowedText(DrawingContext dc, FormattedText text, Point at)
    {
        var shadow = text.BuildGeometry(new Point(at.X + 2.5, at.Y + 3));
        dc.DrawGeometry(Frozen(Color.FromArgb(205, 0, 0, 0)), null, shadow);
        dc.DrawText(text, at);
    }
}
