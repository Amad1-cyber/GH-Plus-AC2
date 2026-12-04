using System.Collections;
using System.Globalization;
using System.Reflection;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace MODAC2.Trailer;

/// <summary>One part of the trailer: its length, its caption (also the captions file's cue) and how a frame of it is drawn (t from 0 to 1).</summary>
internal sealed record Scene(double Seconds, string? Caption, string? Sub, Action<DrawingContext, double> Draw, string? Shot = null);

/// <summary>
/// The site's new trailer (3 December 2026, your "create a new trailer, with screenshots, new, of game play, the AC server tool, directions, and
/// worldcraft usage development, about 5 minutes of it, then replace all of the screenshots and trailer"): real pictures of the game (no game
/// window opened, as you chose), the MOD-AC2Server Tool and World Craft 1 drawn by themselves, direction cards, captions; 1280 x 720 H.264.
///   Trailer --root REPO --out MP4 --vtt VTT --shots DIR
/// The Server Tool is shown with example addresses and none of this PC's own worlds or addresses.
/// </summary>
internal static class Film
{
    private const int W = 1280, H = 720, Fps = 24;
    private const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    private static readonly Typeface Bold = new(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
    private static readonly Typeface Light = new(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
    private static readonly SolidColorBrush White = Frozen(Color.FromRgb(247, 250, 255)), Silver = Frozen(Color.FromRgb(200, 212, 235)),
        Gold = Frozen(Color.FromRgb(255, 214, 120)), Navy = Frozen(Color.FromRgb(11, 20, 38)), Royal = Frozen(Color.FromRgb(47, 91, 234));

    private static SolidColorBrush Frozen(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }

    public static int Run(string[] args)
    {
        string? Arg(string name) { var i = Array.IndexOf(args, name); return i >= 0 && i + 1 < args.Length ? args[i + 1] : null; }
        var root = Path.GetFullPath(Arg("--root") ?? ".");
        var output = Arg("--out") ?? Path.Combine(root, "site", "public", "media", "kingsland-preview.mp4");
        var vttPath = Arg("--vtt") ?? Path.ChangeExtension(output, ".vtt");
        var shots = Arg("--shots") ?? Path.Combine(Path.GetTempPath(), "modac2-trailer-shots");
        Directory.CreateDirectory(shots);
        _ = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };

        Console.WriteLine("Server Tool pictures…");
        var tool = ServerToolShots();
        Console.WriteLine("World Craft…");
        var craft = new CraftFilm(root);
        var scenes = Scenes(root, tool, craft);
        Console.WriteLine($"{scenes.Count} scenes, {scenes.Sum(s => s.Seconds):0} s");

        var target = new RenderTargetBitmap(W, H, 96, 96, PixelFormats.Pbgra32);
        var pixels = new byte[W * H * 4];
        var vtt = new StringBuilder("WEBVTT\n\n");
        double clock = 0;
        using (var writer = new MfWriter(output, W, H, Fps, 520_000))
        {
            foreach (var scene in scenes)
            {
                var frames = Math.Max(1, (int)Math.Round(scene.Seconds * Fps));
                for (var f = 0; f < frames; f++)
                {
                    var t = frames == 1 ? 0 : f / (double)(frames - 1);
                    var visual = new DrawingVisual();
                    using (var dc = visual.RenderOpen())
                    {
                        dc.DrawRectangle(Brushes.Black, null, new Rect(0, 0, W, H));
                        scene.Draw(dc, t);
                        if (scene.Caption is not null) Caption(dc, scene.Caption, scene.Sub, f / (double)Fps, scene.Seconds);
                        // A short dip to black at each scene's ends.
                        var edge = Math.Min(f, frames - 1 - f) / (double)Fps;
                        if (edge < 0.35) dc.DrawRectangle(new SolidColorBrush(Color.FromArgb((byte)(255 * (1 - edge / 0.35)), 0, 0, 0)), null, new Rect(0, 0, W, H));
                    }
                    target.Clear(); target.Render(visual);
                    target.CopyPixels(pixels, W * 4, 0);
                    writer.Write(pixels);
                    if (scene.Shot is { } name && f == frames / 2)
                    {
                        // The site's picture: the same moment without the caption.
                        var clean = new DrawingVisual();
                        using (var dc = clean.RenderOpen()) { dc.DrawRectangle(Brushes.Black, null, new Rect(0, 0, W, H)); scene.Draw(dc, t); }
                        var still = new RenderTargetBitmap(W, H, 96, 96, PixelFormats.Pbgra32); still.Render(clean);
                        SaveJpeg(still, Path.Combine(shots, name + ".jpg"));
                    }
                }
                if (scene.Caption is not null)
                    vtt.Append($"{Stamp(clock + 0.4)} --> {Stamp(clock + scene.Seconds - 0.4)}\n{scene.Caption}\n{(scene.Sub is null ? "" : scene.Sub + "\n")}\n");
                clock += scene.Seconds;
                Console.Write('.');
            }
            Console.WriteLine();
            Console.WriteLine($"{writer.Frames} frames, {clock:0.0} s");
        }
        File.WriteAllText(vttPath, vtt.ToString().Replace("\n", "\r\n"), new UTF8Encoding(false));
        craft.Close();
        Console.WriteLine($"Trailer: {output} ({new FileInfo(output).Length / 1048576.0:0.0} MB); captions {vttPath}; pictures in {shots}");
        return 0;
    }

    internal static string Stamp(double seconds) => TimeSpan.FromSeconds(Math.Max(0, seconds)).ToString(@"hh\:mm\:ss\.fff", CultureInfo.InvariantCulture);

    internal static void SaveJpeg(BitmapSource image, string path)
    {
        var encoder = new JpegBitmapEncoder { QualityLevel = 88 };
        encoder.Frames.Add(BitmapFrame.Create(new FormatConvertedBitmap(image, PixelFormats.Bgr24, null, 0)));
        using var file = File.Create(path); encoder.Save(file);
    }

    internal static BitmapSource LoadFileImage(string path)
    {
        if (!File.Exists(path)) throw new FileNotFoundException("Missing artwork picture: " + path);
        var image = new BitmapImage(); image.BeginInit(); image.CacheOption = BitmapCacheOption.OnLoad; image.UriSource = new Uri(path); image.EndInit(); image.Freeze();
        return image;
    }

    // ---- drawing ------------------------------------------------------------------------------------------------------------------

    private static FormattedText Text(string text, Typeface face, double size, Brush brush, double width = W - 160) =>
        new(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, face, size, brush, 1.0) { MaxTextWidth = width };

    private static void Shadowed(DrawingContext dc, FormattedText text, Point at)
    {
        var shadow = text.BuildGeometry(new Point(at.X + 2, at.Y + 2));
        dc.DrawGeometry(new SolidColorBrush(Color.FromArgb(170, 0, 0, 0)), null, shadow);
        dc.DrawText(text, at);
    }

    /// <summary>A lower-third caption, rising in over the first half second.</summary>
    private static void Caption(DrawingContext dc, string caption, string? sub, double time, double length)
    {
        var fade = Math.Clamp(Math.Min(time - 0.25, length - 0.3 - time) / 0.5, 0, 1);
        if (fade <= 0) return;
        dc.PushOpacity(fade);
        var band = new LinearGradientBrush(Color.FromArgb(0, 0, 0, 0), Color.FromArgb(200, 6, 12, 26), 90);
        dc.DrawRectangle(band, null, new Rect(0, H - 190, W, 190));
        var title = Text(caption, Bold, 32, White);
        var y = H - (sub is null ? 86 : 118);
        Shadowed(dc, title, new Point(64, y));
        if (sub is not null) Shadowed(dc, Text(sub, Light, 20, Silver), new Point(66, y + title.Height + 4));
        dc.DrawRectangle(Royal, null, new Rect(40, y + 6, 6, title.Height - 8));
        dc.Pop();
    }

    /// <summary>A picture filling the frame, slowly zooming and drifting (from <paramref name="from"/> to <paramref name="to"/>, 0-1 of the spare room).</summary>
    private static void Pan(DrawingContext dc, BitmapSource image, double t, double zoomFrom, double zoomTo, Point from, Point to, double dim = 0)
    {
        var e = t * t * (3 - 2 * t);
        var cover = Math.Max(W / (double)image.PixelWidth, H / (double)image.PixelHeight) * (zoomFrom + (zoomTo - zoomFrom) * e);
        double w = image.PixelWidth * cover, h = image.PixelHeight * cover;
        var fx = from.X + (to.X - from.X) * e; var fy = from.Y + (to.Y - from.Y) * e;
        dc.DrawImage(image, new Rect(-(w - W) * fx, -(h - H) * fy, w, h));
        if (dim > 0) dc.DrawRectangle(new SolidColorBrush(Color.FromArgb((byte)(255 * dim), 6, 10, 22)), null, new Rect(0, 0, W, H));
    }

    /// <summary>An application window shown whole on a dark stage, gently zooming in (an app picture is not cropped).</summary>
    private static void Stage(DrawingContext dc, BitmapSource image, double t, double zoom = 1.06, Point? focus = null)
    {
        dc.DrawRectangle(new LinearGradientBrush(Color.FromRgb(14, 26, 52), Color.FromRgb(5, 9, 20), 90), null, new Rect(0, 0, W, H));
        var fit = Math.Min((W - 40) / (double)image.PixelWidth, (H - 40) / (double)image.PixelHeight);
        var e = t * t * (3 - 2 * t); var scale = fit * (1 + (zoom - 1) * e);
        var f = focus ?? new Point(0.5, 0.5);
        double w = image.PixelWidth * scale, h = image.PixelHeight * scale;
        // From the whole window, centred, towards its focus point at the frame's centre.
        var x = W / 2.0 - w * (0.5 + (f.X - 0.5) * e);
        var y = H / 2.0 - h * (0.5 + (f.Y - 0.5) * e);
        dc.DrawRectangle(Brushes.Black, null, new Rect(x + 6, y + 8, w, h));
        dc.DrawImage(image, new Rect(x, y, w, h));
    }

    /// <summary>A card: a heading and numbered or bulleted lines over a dimmed picture.</summary>
    private static Action<DrawingContext, double> Card(BitmapSource? background, string heading, string[] lines, bool numbered = true) => (dc, t) =>
    {
        if (background is not null) Pan(dc, background, t, 1.08, 1.16, new Point(0.3, 0.5), new Point(0.6, 0.45), dim: 0.62);
        else dc.DrawRectangle(new LinearGradientBrush(Color.FromRgb(16, 32, 70), Color.FromRgb(5, 9, 20), 45), null, new Rect(0, 0, W, H));
        var head = Text(heading, Bold, 44, White, W - 220);
        Shadowed(dc, head, new Point(110, 110));
        dc.DrawRectangle(Royal, null, new Rect(110, 110 + head.Height + 10, 120, 5));
        var y = 110 + head.Height + 46;
        for (var i = 0; i < lines.Length; i++)
        {
            var show = Math.Clamp((t * 6 - i * 0.35) / 0.6, 0, 1);
            if (show <= 0) break;
            dc.PushOpacity(show);
            var mark = Text(numbered ? $"{i + 1}." : "•", Bold, 27, Gold, 60);
            var line = Text(lines[i], Light, 27, White, W - 330);
            Shadowed(dc, mark, new Point(120, y)); Shadowed(dc, line, new Point(170, y));
            dc.Pop();
            y += line.Height + 16;
        }
    };

    private static Action<DrawingContext, double> Title(BitmapSource background, string big, string small, string? third = null) => (dc, t) =>
    {
        Pan(dc, background, t, 1.0, 1.1, new Point(0.5, 0.5), new Point(0.5, 0.4), dim: 0.35);
        var a = Text(big, Bold, 64, White, W - 200); var b = Text(small, Light, 30, Silver, W - 200);
        var show = Math.Clamp((t * 4 - 0.3) / 0.6, 0, 1);
        dc.PushOpacity(show);
        Shadowed(dc, a, new Point((W - a.Width) / 2, H / 2.0 - a.Height));
        Shadowed(dc, b, new Point((W - b.Width) / 2, H / 2.0 + 10));
        if (third is not null) { var c = Text(third, Bold, 26, Gold, W - 200); Shadowed(dc, c, new Point((W - c.Width) / 2, H / 2.0 + 64)); }
        dc.Pop();
    };

    // ---- the game's own pictures ------------------------------------------------------------------------------------------------

    /// <summary>The newest real-game picture of a name, without the window's frame (1024 x 768 of the 2002 game).</summary>
    internal static BitmapSource Game(string root, string name)
    {
        var file = Directory.EnumerateFiles(Path.Combine(root, "artifacts"), name + ".png", SearchOption.AllDirectories)
            .Where(f => f.Contains("real-game", StringComparison.OrdinalIgnoreCase)).OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault()
            ?? throw new FileNotFoundException("No real-game picture named " + name);
        var image = new BitmapImage(); image.BeginInit(); image.CacheOption = BitmapCacheOption.OnLoad; image.UriSource = new Uri(file); image.EndInit(); image.Freeze();
        if (image.PixelWidth == 1030 && image.PixelHeight == 797) { var crop = new CroppedBitmap(image, new Int32Rect(3, 26, 1024, 768)); crop.Freeze(); return crop; }
        return image;
    }

    // ---- the MOD-AC2Server Tool, drawn by itself ----------------------------------------------------------------------------------

    private static void Pump(double seconds)
    {
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(seconds) };
        timer.Tick += (_, _) => { timer.Stop(); frame.Continue = false; };
        timer.Start(); Dispatcher.PushFrame(frame);
    }

    private static BitmapSource Picture(Window window)
    {
        window.UpdateLayout(); Pump(0.15);
        var content = (FrameworkElement)window.Content;
        var bitmap = new RenderTargetBitmap((int)content.ActualWidth, (int)content.ActualHeight, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(content); bitmap.Freeze();
        return bitmap;
    }

    private static object? Field(object target, string name) => target.GetType().GetField(name, Any)!.GetValue(target);
    private static object? Call(object target, string name, params object?[] args) =>
        target.GetType().GetMethods(Any).First(m => m.Name == name && m.GetParameters().Length == args.Length).Invoke(target, args);

    internal static Dictionary<string, BitmapSource> ServerToolShots()
    {
        var window = new MODAC2.ServerTool.MainWindow
        {
            WindowStartupLocation = WindowStartupLocation.Manual, Left = -32000, Top = -32000, ShowActivated = false, ShowInTaskbar = false,
            Width = 1180, Height = 870
        };
        window.Show();
        // None of this PC's own worlds, addresses or messages: an empty list, example values.
        ((IList)Field(window, "_profiles")!).Clear();
        Call(window, "BindProfiles"); Call(window, "LoadProfile", (object?)null);
        Pump(3); // the Known worlds list reads Kingsland's count from the site
        var stepType = window.GetType().GetNestedType("Step", BindingFlags.NonPublic)!;
        T Control<T>(string name) where T : class => (T)Field(window, name)!;
        Control<TextBox>("Activity").Text = "";
        Control<TextBlock>("UpdateNote").Text = "Version 0.5.4 build 162 · the newest the site publishes";
        Control<ComboBox>("LanAddress").Text = "192.168.1.20";
        Control<TextBox>("WorldTitle").Text = "Silverbrook";
        Control<TextBox>("BasePort").Text = "9000";
        Control<TextBox>("GameFolder").Text = @"C:\Program Files (x86)\Microsoft Games\Asheron's Call 2";
        var shots = new Dictionary<string, BitmapSource>();
        void Step(string step, string shot)
        {
            window.GetType().GetField("_step", Any)!.SetValue(window, Enum.Parse(stepType, step));
            Call(window, "ShowCreationStep");
            shots[shot] = Picture(window);
        }
        Control<RadioButton>("TypicalMode").IsChecked = true;
        Step("Lan", "lan");
        Control<RadioButton>("SetUpWanNow").IsChecked = true; Control<TextBox>("WanAddress").Text = "203.0.113.45";
        Step("Wan", "wan");
        Step("Title", "title");
        Step("Game", "game");
        Step("Port", "port");
        Step("Review", "review");
        // Moderate Creation: the creation-mode option that is not Typical (it has no name of its own).
        static IEnumerable<DependencyObject> Tree(DependencyObject node) =>
            new[] { node }.Concat(LogicalTreeHelper.GetChildren(node).OfType<DependencyObject>().SelectMany(Tree));
        Tree(window).OfType<RadioButton>().First(r => r.GroupName == "CreationMode" && r.Name != "TypicalMode").IsChecked = true;
        Control<TextBox>("ApprovedHostname").Text = "play.example.com";
        Pump(0.3);
        shots["moderate"] = Picture(window);
        window.Close();
        return shots;
    }

    // ---- the scenes ---------------------------------------------------------------------------------------------------------------

    private static List<Scene> Scenes(string root, Dictionary<string, BitmapSource> tool, CraftFilm craft)
    {
        BitmapSource G(string name) => Game(root, name);
        var aerial = G("player-art-up170"); var titleScreen = G("title-6"); var lifestone = G("trailer-lifestone");
        Scene Still(string name, string caption, string sub, Point from, Point to, string? shot = null)
        { var image = G(name); return new Scene(6.4, caption, sub, (dc, t) => Pan(dc, image, t, 1.04, 1.16, from, to), shot); }
        var list = new List<Scene>
        {
            new(9, null, null, Title(titleScreen, "Asheron's Call 2: Fallen Kings", "Kingsland lives again with Mod-AC2", "www.mod-ac2.net")),
            Still("player-art-up170", "The world of the Fallen Kings, running again", "Kingsland: the 2002 client and its own world data", new(0.2, 0.6), new(0.7, 0.4), "kingsland-aerial"),
            Still("trailer-portal", "Portals, lifestones and the roads between", "Travel the land as it was in 2002", new(0.5, 0.3), new(0.4, 0.6)),
            Still("portal-first", "Towns, keeps and castles", "Arrive by portal below the cliffs", new(0.3, 0.4), new(0.6, 0.5), "travel-portal"),
            Still("combat-6", "Hunt with the game's own combat", "Every swing, miss and evade shown overhead", new(0.6, 0.5), new(0.3, 0.4), "forest-combat"),
            Still("combat-kill", "Creatures of every kind, in their own lands", "Wildlife, camps and wardens across the world", new(0.4, 0.4), new(0.6, 0.6)),
            Still("magic-3", "Magic, missiles and melee", "Staffs, bows and blades for every species", new(0.5, 0.6), new(0.5, 0.3)),
            Still("hovel-2", "Dungeons filled room by room", "Torchlight, traps and treasure in the dark", new(0.3, 0.5), new(0.6, 0.5), "dungeon"),
            Still("vision-21", "Vault shards and their visions", "The story of the Fallen Kings, in the game's own scenes", new(0.5, 0.5), new(0.5, 0.4)),
            Still("shard-3", "Quests from the 2002 data, and many restored", "Hunts, errands, escorts and stories across Dereth", new(0.5, 0.4), new(0.5, 0.6)),
            Still("craftbench-open", "Crafting at the forges", "The 2002 recipes, their mutations and treasure properties", new(0.2, 0.5), new(0.4, 0.5), "crafting"),
            Still("trade-made", "Trade, allegiances and friends", "Play together: fellowships, kingdoms and a messenger", new(0.4, 0.5), new(0.7, 0.5)),
            Still("biome-swamp13", "Swamps, frost, steppe and highland", "The landscape of the original game", new(0.4, 0.6), new(0.6, 0.4)),
            Still("biome-frost16", "Far lands under strange skies", "Every region of the 2002 world", new(0.6, 0.5), new(0.4, 0.5)),
            Still("models-arwic-hall", "Remastery: the 2002 art, sharpened", "Optional higher grades of textures and models", new(0.4, 0.5), new(0.6, 0.4)),
            Still("trailer-lifestone", "Bind, fight, return", "Death and the lifestone, as the game intended", new(0.5, 0.5), new(0.5, 0.35)),
            new(9, null, null, Card(aerial, "Play in Kingsland", [
                "Download the MOD-AC2S Player from www.mod-ac2.net and run Install.cmd",
                "Use your own Asheron's Call 2 (the 2002 release)",
                "Create your account, choose a PIN, and press Play",
                "The Player keeps itself up to date"])),

            // The MOD-AC2Server Tool.
            new(5, null, null, Title(aerial, "Host your own world", "MOD-AC2Server Tool", "Fallen Kings on your PC, your network or the internet")),
            new(8, null, null, Card(tool["moderate"], "Get started", [
                "Download the MOD-AC2Server Tool from www.mod-ac2.net",
                "Extract the ZIP and run Install.cmd: Start menu, desktop and Settings > Apps",
                "It needs Windows 10 or 11, the .NET 10 Desktop Runtime and your 2002 game files",
                "Typical Creation asks one question at a time"])),
            new(6.5, "Where will your world listen?", "Choose this PC's network address, or 127.0.0.1 for this PC alone", (dc, t) => Stage(dc, tool["lan"], t, 1.25, new(0.32, 0.38)), "server-tool"),
            new(6.5, "Internet play: your public address", "Or set it up later and play on your own network first", (dc, t) => Stage(dc, tool["wan"], t, 1.25, new(0.32, 0.4))),
            new(5.5, "Name your world", null, (dc, t) => Stage(dc, tool["title"], t, 1.25, new(0.32, 0.38))),
            new(6, "Your own 2002 game folder", "The world is made from the game's own data", (dc, t) => Stage(dc, tool["game"], t, 1.25, new(0.32, 0.38))),
            new(6.5, "Two UDP ports: 9000 and 9001", "Forward both to this PC on your router for internet play", (dc, t) => Stage(dc, tool["port"], t, 1.25, new(0.32, 0.38))),
            new(6, "Check it, then Save & start", "Your world starts, and Copy LAN or Copy WAN shares its address", (dc, t) => Stage(dc, tool["review"], t, 1.2, new(0.35, 0.4))),
            new(7, "Or everything on one page", "Moderate Creation, with an approved game hostname if you have one", (dc, t) => Stage(dc, tool["moderate"], t, 1.12, new(0.4, 0.45)), "server-tool-moderate"),
            new(9, null, null, Card(tool["moderate"], "Players join your world", [
                "Open the MOD-AC2S Player and choose Direct Servers",
                "Paste the address you shared, for example 192.168.1.20:9000",
                "Enter a game account name and press Join server",
                "Save server keeps it for next time"])),
            new(10, null, null, Card(tool["moderate"], "Hosting on the internet", [
                "Forward UDP 9000 and 9001 to this PC's network address",
                "10.x, 172.16-31.x and 192.168.x are network addresses, not internet ones",
                "A hostname for your world: use a DNS-only record (not a proxied one)",
                "Check for updates keeps the tool and its server current"], numbered: false)),

            // World Craft 1.
            new(5, null, null, Title(lifestone, "Build it in 3D", "MOD-AC2 World Craft 1", "The world editor for Fallen Kings worlds")),
        };
        list.AddRange(craft.Scenes());
        list.Add(new(9, null, null, Card(aerial, "World Craft 1", [
            "Download it from www.mod-ac2.net and run Install.cmd, or open it from the Server Tool",
            "It opens your Server Tool worlds, any server folder, or a game folder itself",
            "Each world has its own admin account and password",
            "Kingsland is edited only by its admins"])));
        list.Add(new(11, null, null, Title(aerial, "www.mod-ac2.net", "The Player · the MOD-AC2Server Tool · World Craft 1", "Asheron's Call 2: Fallen Kings, alive again")));
        return list;
    }
}

/// <summary>World Craft 1 drawn by itself on a copy of Kingsland's editor files (nothing is saved), for the trailer's World Craft part.</summary>
internal sealed class CraftFilm
{
    private const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    private readonly Window _window;
    private readonly object _scene;
    private readonly string _folder;
    private BitmapSource? _last;
    private int _rendered;

    public CraftFilm(string root, int width = 1280, int height = 720)
    {
        _width = width; _height = height;
        _folder = Path.Combine(Path.GetTempPath(), "modac2-trailer-world-" + Guid.NewGuid().ToString("N"));
        var server = Path.Combine(_folder, "server"); var runtime = Path.Combine(server, "editor-runtime");
        Directory.CreateDirectory(runtime); Directory.CreateDirectory(Path.Combine(server, "content"));
        foreach (var file in new[] { "catalog.json", "terrain.bin" }) File.Copy(Path.Combine(root, "dist", "server", "editor-runtime", file), Path.Combine(runtime, file));
        var assembly = Assembly.Load("MOD-AC2 World Craft");
        assembly.GetType("MODAC2.WorldCraftApp.Theme")!.GetMethod("Apply", Any)!.Invoke(null, [Application.Current]);
        var world = assembly.GetType("MODAC2.WorldCraftApp.CraftWorld")!.GetMethod("FromServer", Any)!.Invoke(null, [server, null, "Kingsland"]);
        var mainType = assembly.GetType("MODAC2.WorldCraftApp.MainWindow")!;
        _window = (Window)Activator.CreateInstance(mainType, Any, null, [world, false], null)!;
        mainType.GetField("_snapshotting", Any)!.SetValue(_window, true);
        _window.WindowStartupLocation = WindowStartupLocation.Manual; _window.Left = -32000; _window.Top = -32000;
        _window.ShowActivated = false; _window.ShowInTaskbar = false; _window.Width = width; _window.Height = height;
        _window.Show();
        _scene = mainType.GetField("_scene", Any)!.GetValue(_window)!;
    }

    private readonly int _width, _height;
    public const double ArwicX = 0x75 * 160 + 135, ArwicY = 0xB9 * 160 + 15;

    internal BitmapSource RenderFlyover(double t)
    {
        Camera(ArwicX - 120 + 200 * t, ArwicY - 60 + 90 * t, Ground(ArwicX, ArwicY), -0.6 + 1.5 * t, 0.62 - 0.25 * t, 260 - 120 * t);
        return Frame();
    }

    private void Set(string name, object value)
    {
        var t = _scene.GetType();
        if (t.GetField(name, Any) is { } f) f.SetValue(_scene, value); else t.GetProperty(name, Any)!.SetValue(_scene, value);
    }

    private object? Call(object target, string name, params object?[] args) =>
        target.GetType().GetMethods(Any).First(m => m.Name == name && m.GetParameters().Length == args.Length).Invoke(target, args);

    private object? Field(string name) => _window.GetType().GetField(name, Any)!.GetValue(_window);

    /// <summary>The window as it is now (drawn every other frame: 12 a second).</summary>
    private BitmapSource Frame()
    {
        if (_last is not null && _rendered++ % 2 == 1) return _last;
        _window.UpdateLayout();
        var content = (FrameworkElement)_window.Content;
        var bitmap = new RenderTargetBitmap((int)content.ActualWidth, (int)content.ActualHeight, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(content); bitmap.Freeze();
        return _last = bitmap;
    }

    private void Camera(double x, double y, double z, double yaw, double pitch, double distance)
    {
        Set("FocusX", x); Set("FocusY", y); Set("FocusZ", z); Set("Yaw", yaw); Set("Pitch", pitch); Set("Distance", distance);
        Call(_scene, "Refresh");
    }

    private double Ground(double x, double y) => (double)Call(_scene, "GroundAt", x, y, 126.0)!;

    private static void Show(DrawingContext dc, BitmapSource frame) => dc.DrawImage(frame, new Rect(0, 0, 1280, 720));

    public List<Scene> Scenes()
    {
        // Arwic, where new characters start (landblock 75B9).
        const double ax = 0x75 * 160 + 135, ay = 0xB9 * 160 + 15;
        var rows = (IDictionary)Field("_rows")!;
        var actors = rows.Values.Cast<object>().ToList();
        string Prop(object a, string p) => a.GetType().GetProperty(p)!.GetValue(a)?.ToString() ?? "";
        (double X, double Y) WorldOf(object a)
        {
            var cell = Convert.ToUInt32(Prop(a, "Cell"), 16);
            return ((cell >> 24) * 160 + Convert.ToDouble(Prop(a, "X"), CultureInfo.CurrentCulture), ((cell >> 16) & 255) * 160 + Convert.ToDouble(Prop(a, "Y"), CultureInfo.CurrentCulture));
        }
        object? Near(string kind) => actors.Where(a => Prop(a, "Kind") == kind && (Convert.ToUInt32(Prop(a, "Cell"), 16) & 0xFFFF) is > 0 and <= 64)
            .OrderBy(a => { var (x, y) = WorldOf(a); return Math.Pow(x - ax, 2) + Math.Pow(y - ay, 2); }).FirstOrDefault();
        var npc = Near("NPC"); var enemy = Near("Enemy");
        var leftTabs = (TabControl)Field("_leftTabs")!; var rightTabs = (TabControl)Field("_rightTabs")!;
        var scenes = new List<Scene>
        {
            new(16, "Fly over any Fallen Kings world", "The land drawn in 3D from the world's own data, every placement on it", (dc, t) =>
            {
                Camera(ax - 120 + 200 * t, ay - 60 + 90 * t, Ground(ax, ay), -0.6 + 1.5 * t, 0.62 - 0.25 * t, 260 - 120 * t);
                Show(dc, Frame());
            }, "world-craft-3d"),
            new(9, "Landblocks and density", "See where a world is crowded and its server works hardest", (dc, t) =>
            {
                if (t == 0) { Set("ShowGrid", true); Set("ShowDensity", true); Set("Radius", 4); Camera(ax, ay, Ground(ax, ay), 0, 0.6, 520); Call(_scene, "ToggleTop"); }
                Camera(ax + 80 * t, ay + 40 * t, Ground(ax, ay), 0.4 * t, 0.6, 520 - 120 * t);
                Show(dc, Frame());
                if (t >= 0.999) { Call(_scene, "ToggleTop"); Set("ShowGrid", false); Set("ShowDensity", false); Set("Radius", 3); }
            }, "world-craft-density"),
        };
        if (npc is not null)
            scenes.Add(new(8, "Every prop, NPC and enemy", "Select it to move, turn or size it, and edit what it is and says", (dc, t) =>
            {
                if (t == 0) { Call(_window, "SelectOnly", Prop(npc, "Id"), true); rightTabs.SelectedIndex = 0; }
                var (x, y) = WorldOf(npc);
                Camera(x, y, Ground(x, y) + 1, 0.8 + 0.6 * t, 0.42, 34 - 10 * t);
                Show(dc, Frame());
            }, "world-craft-inspector"));
        if (enemy is not null)
        {
            scenes.Add(new(9, "Spawn a camp", "Copies of an enemy round it, each with its level, aggression, tether and respawn time", (dc, t) =>
            {
                var (x, y) = WorldOf(enemy);
                if (t == 0)
                {
                    Call(_window, "SelectOnly", Prop(enemy, "Id"), false); rightTabs.SelectedIndex = 1;
                    ((TextBox)Field("_spawnCount")!).Text = "10"; ((TextBox)Field("_spawnRadius")!).Text = "16";
                    Camera(x, y, Ground(x, y), 2.2, 0.55, 70);
                }
                if (Math.Abs(t - 0.35) < 0.02 && ((TextBox)Field("_spawnCount")!).Text == "10")
                { Call(_window, "Spawn"); ((TextBox)Field("_spawnCount")!).Text = "10 "; }
                Camera(x, y, Ground(x, y), 2.2 + 0.5 * t, 0.55, 70 - 20 * t);
                Show(dc, Frame());
            }));
            scenes.Add(new(7, "Enemy AI", "Aggression range, tether radius and respawn seconds for each creature", (dc, t) =>
            {
                if (t == 0) { Call(_window, "SelectOnly", Prop(enemy, "Id"), true); rightTabs.SelectedIndex = 0; }
                var (x, y) = WorldOf(enemy);
                Camera(x, y, Ground(x, y), 2.6 + 0.3 * t, 0.45, 40);
                Show(dc, Frame());
            }));
        }
        scenes.Add(new(8, "Place anything the world has", "The asset browser, prefabs, groups, hide and lock", (dc, t) =>
        {
            if (t == 0) { leftTabs.SelectedIndex = 1; Camera(ax, ay, Ground(ax, ay), -0.3, 0.5, 120); }
            Camera(ax, ay, Ground(ax, ay), -0.3 + 0.4 * t, 0.5, 120 - 30 * t);
            Show(dc, Frame());
        }));
        scenes.Add(new(7, "Update world", "Save, and the running world puts your changes live", (dc, t) =>
        {
            if (t == 0) { leftTabs.SelectedIndex = 0; Call(_window, "Say", "Live: Kingsland applied your changes at 23:59:00. 11 placement edits and 0 species starts are live.", false); }
            Camera(ax, ay, Ground(ax, ay), 0.1 + 0.3 * t, 0.5, 140 - 20 * t);
            Show(dc, Frame());
        }));
        return scenes;
    }

    public void Close()
    {
        _window.GetType().GetField("_dirty", Any)!.SetValue(_window, false);
        _window.Close();
        try { Directory.Delete(_folder, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }
}
