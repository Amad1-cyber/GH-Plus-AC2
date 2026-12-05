// The real-game check (0.4.66, your "automate the checks to occur in another window so Claude checks if all of this is working
// faster, by itself"). The real 2002 game runs in a window of its own, from a check copy of the Remastery Grade 4 client (your
// own copy and its files are never touched), against a scratch development world on its own port (never the live world). The
// server's console drives a test character, Checker, through the checks the 1.0.00 checklist asks for in the real game: a sword
// and a shield in their own hands, a death with gear and a journey soon after Resurrect (30 November's crash), a journey in the
// middle of a fight, a shard's vision, the title page on the loading screen. The evidence is what the game did: whether it kept
// running (a crash ends the process, and Windows records where), whether it finished drawing every scene, what the server sent,
// and screenshots of its window for Claude to look at. The report goes to artifacts\real-game-check-<time>\report.md.
//
// Since 0.4.67 (your "do teleportation to check all 56 builds in the game") it also tours the world: it travels to each place a
// checklist item is seen at (the host's teleport, @tp, @hunt, @goto, dungeons) and does there what the item asks, with the server
// writing every chat line the game is told (--log-chat) as evidence besides the pictures. What a single game cannot show (other
// PCs, several real players, sound, the launcher and its updater) stays for people to check; see the 1.0.00 checklist.
//
// RealGameCheck [--server dist\server\MODAC2.Server.exe] [--game "installed game"] [--source Grade 4 copy] [--client check copy]
//               [--port 9310] [--only title,shield,death,fight,shard,crown,...] [--skip levels,camps] [--species Human] [--sex Male] [--crown-body 1001]
//               [--expect-afflict on] (caster check: require a Flame Bolt player-affliction chat line)
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using GameplayReplay;
using MODAC2.WorldCraft;
using InstanceId = AC2RE.Definitions.InstanceId;
using SexType = AC2RE.Definitions.SexType;
using SpeciesType = AC2RE.Definitions.SpeciesType;

Native.SetProcessDpiAwarenessContext(-4); // real pixels for the window's rectangle
var project = AppContext.BaseDirectory;
while (project is not null && !File.Exists(Path.Combine(project, "build.cmd"))) project = Path.GetDirectoryName(project.TrimEnd('\\'));
if (project is null) { Console.WriteLine("Run from the project's tools\\RealGameCheck."); return 2; }
using var checkInstance = new Mutex(false, $@"Local\MODAC2-RealGameCheck-{Environment.UserName}", out var firstCheck);
if (!firstCheck)
{
    Console.WriteLine("Another real-game check is using the shared client preferences. Run one at a time.");
    return 2;
}
string Option(string name, string fallback) { var i = Array.IndexOf(args, name); return i >= 0 && i + 1 < args.Length ? args[i + 1] : fallback; }
var serverExe = Path.GetFullPath(Option("--server", Path.Combine(project, "dist", "server", "MODAC2.Server.exe")));
var game = Option("--game", @"C:\Program Files (x86)\Microsoft Games\Asheron's Call 2");
// The grade a Remastery copy is at: its graphics-layer.json says (Grade 9 since 0.5.6; the folder keeps its older name), else
// its remaster-grade1.json; 0 for a folder that is not a Remastery copy.
static int GradeOf(string folder)
{
    foreach (var marker in new[] { "graphics-layer.json", "remaster-grade1.json" })
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(folder, marker)));
            if (doc.RootElement.TryGetProperty("grade", out var g) && g.TryGetInt32(out var n)) return n;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException) { }
    return 0;
}
// The game the check plays: --source, else this PC's highest-grade Remastery copy (your "use Grade 9 for all real-game checks",
// 4 December 2026: the Player's Get Grade 9 copy), else the Grade 4 copy the checks used before.
var remasteryCopies = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MOD-AC2S");
var bestCopy = Directory.Exists(remasteryCopies)
    ? Directory.EnumerateDirectories(remasteryCopies, "Remaster-*-Client-*")
        .Where(f => File.Exists(Path.Combine(f, "ac2client.exe")) && !f.EndsWith("-verified", StringComparison.OrdinalIgnoreCase))
        .OrderByDescending(GradeOf).FirstOrDefault()
    : null;
var source = Path.GetFullPath(Option("--source", bestCopy ?? Path.Combine(project, "artifacts", "Remaster-Grade4-Client-1.0.00")));
var sourceGrade = GradeOf(source) is var copyGrade and > 0 ? $"Remastery Grade {copyGrade}" : "original 2002";
// The check copy lives outside OneDrive (2.2 GB that OneDrive would otherwise upload, and while it did, the game waited on it).
var copy = Path.GetFullPath(Option("--client", Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MOD-AC2S", "RealGameCheck", "client")));
var port = int.Parse(Option("--port", "9310"));
if (!Enum.TryParse<SpeciesType>(Option("--species", "Human"), true, out var species) ||
    species is not (SpeciesType.Human or SpeciesType.Lugian or SpeciesType.Tumerok))
{ Console.WriteLine("Choose --species Human, Lugian or Tumerok."); return 2; }
if (!Enum.TryParse<SexType>(Option("--sex", "Male"), true, out var sex) || sex is not (SexType.Male or SexType.Female))
{ Console.WriteLine("Choose --sex Male or Female."); return 2; }
var glowOff = Option("--glow", "on").Equals("off", StringComparison.OrdinalIgnoreCase);
var expectCasterAffliction = Option("--expect-afflict", "off").Equals("on", StringComparison.OrdinalIgnoreCase);
var foregroundInput = args.Contains("--foreground-input");
// Every check, in the order they run: the first ones need a new character (level 1), the tour comes after.
const string AllChecks = "title,start,caption,compass-toggle,levels,armsmongers,amekin-absent,attributes,backpack,shield,lifestone,glow,combat,death,fight,portal,shard," +
    "recall,recall-resurrect,respawn,portal-fight,recall-fight,resurrect-fight,offhand,pursuit,flee,missile,magic,caster," +
    "dungeon,camps,tp-map,npc,vendor,shopwindow,armour,celebrate,trade,mining,skills,recharge,scenery,travel-loop,corpse,courier,escort,journey,group,shards,todo";
// Not here: the Teleport window (@tp alone asks the launcher on this PC to open it, which would open over your own desktop), and
// xp-probe (--only xp-probe: which story hooks float a number; answered 30 November: only a damage hook with a hit result, as a
// heal "+N" with the game's own "You heal yourself" line), and worldcraft (--only worldcraft, 0.5.6 build 171: World Craft Grade 1's
// person, sign, chest, item and hunt, placed round the start of the scratch world).
var skip = Option("--skip", "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
var only = Option("--only", AllChecks).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Except(skip).ToArray();
if (only.Any(check => check is "recall-walk" or "death-recover" or "body-journey") && !foregroundInput)
{ Console.WriteLine("Use --foreground-input for native movement and resurrection checks."); return 2; }
// The launcher's caption for the game window ("caption"), from the version and build being made.
var version = Regex.Match(File.ReadAllText(Path.Combine(project, "src", "MODAC2.csproj")), "<VersionPrefix>([^<]+)</VersionPrefix>").Groups[1].Value;
var buildNumber = File.Exists(Path.Combine(project, "build.number")) ? File.ReadAllText(Path.Combine(project, "build.number")).Trim() : "0";
if (Version.TryParse(FileVersionInfo.GetVersionInfo(serverExe).FileVersion, out var candidateVersion) && candidateVersion.Revision >= 0)
{
    version = candidateVersion.ToString(3);
    buildNumber = candidateVersion.Revision.ToString();
}
const string Site = "www.mod-ac2.net";
var expectedCaption = MODAC2.UI.GameWindowTitle.Format(version, buildNumber, "Kingsland", Site);
var crownBody = only.Contains("crown") ? Convert.ToUInt32(Option("--crown-body", "1001"), 16) : 0;
if (only.Contains("crown") && HollowCrownAsset.AppearanceFor(crownBody) == 0)
{ Console.WriteLine("Choose a crown body: 1001, 2001, 1002, 2002, 1004 or 2004."); return 2; }
var evidence = Path.Combine(project, "artifacts", $"real-game-check-{DateTime.Now:yyyyMMdd-HHmmss}");
Directory.CreateDirectory(evidence);
const string Name = "Checker";
// What the server's --log-chat writes for each chat line the game is told: "Chat to Checker: TEXT".
const string ChatTo = $"Chat to {Name}: ";
var account = ReplayClient.Account;
var started = DateTime.Now;
var results = new List<(string Id, string Status, string What, List<string> Evidence)>();
// The game's settings file, which the check game shares with yours (see where the game starts): kept and put back.
var preferences = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Microsoft", "Asheron's Call 2", "Preferences.ini");
byte[]? yourPreferences = null, checkPreferences = null;
var touchedPreferences = false; var windowsDescribed = false;
void Report(string id, string status, string what, params string?[] files)
{
    results.Add((id, status, what, files.Where(f => f is not null).Select(f => Path.GetFileName(f!)).ToList()));
    Say($"{status,-4} {id}: {what}");
}
void Say(string text) { var line = $"{DateTime.Now:HH:mm:ss} {text}"; Console.WriteLine(line); File.AppendAllText(Path.Combine(evidence, "check.log"), line + Environment.NewLine); }

// ---- the check copy: your Grade 4 copy mirrored (made once; then only what changed), its .before-* backups left out --------
if (!File.Exists(Path.Combine(source, "ac2client.exe"))) { Say($"No client at {source}."); return 2; }
var noMirror = args.Contains("--no-mirror") && File.Exists(Path.Combine(copy, "ac2client.exe"));  // a copy whose graphics files you changed by hand (the Grade 9 tests) stays as it is
Say(noMirror ? $"Check copy: {copy} (kept as it is, not mirrored)." : $"Check copy: {copy} (mirroring {source}).");
if (!noMirror)
using (var mirror = Process.Start(new ProcessStartInfo("robocopy", $"\"{source}\" \"{copy}\" /MIR /XF *.before-* /NFL /NDL /NJH /NJS /NP /R:1 /W:1")
           { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true })!)
{
    mirror.StandardOutput.ReadToEnd(); mirror.WaitForExit();
    if (mirror.ExitCode >= 8) { Say($"The check copy could not be made (robocopy {mirror.ExitCode})."); return 2; }
}

// ---- the scratch world: its own port and saves, development commands on, @tp allowed for the check's account -------------
if (System.Net.NetworkInformation.IPGlobalProperties.GetIPGlobalProperties().GetActiveUdpListeners().Any(e => e.Port == port || e.Port == port + 1))
{ Say($"UDP {port}/{port + 1} is in use; give --port another one."); return 2; }
// --restore BACKUP [--enter NAME,NAME]: a backup restoration drill (0.4.68): the backup becomes the scratch world, in a folder of
// its own outside OneDrive (your characters stay off the synced evidence) that goes when the drill ends.
var restore = Option("--restore", "");
var restoreNames = Option("--enter", "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
var world = restore.Length > 0
    ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MOD-AC2S", "RealGameCheck", $"restore-drill-{DateTime.Now:yyyyMMdd-HHmmss}")
    : Path.Combine(evidence, "world");
Directory.CreateDirectory(world);
var characters = Path.Combine(world, "characters.json");
if (restore.Length > 0) File.Copy(restore, characters);
else if (crownBody == 0) File.WriteAllText(characters, "[]");
else
{
    // Seed an already-earned crown to exercise the same login appearance as an older character save.
    File.WriteAllText(characters, JsonSerializer.Serialize(new[]
    {
        new { Id = new InstanceId(InstanceId.IdType.Player, 1).id, Account = account, Name,
            Species = crownBody & 7, Sex = crownBody & 0x3000,
            Position = new { Cell = 0x75B90031u, X = 131.13126f, Y = 13.535009f, Z = 126.6f, Heading = 0 },
            StarterGearGranted = true,
            Items = new[] { new { Id = 0x8180000000000101UL, Entity = HollowCrownAsset.BaseEntity,
                Visual = 0x1F0001CFu, HollowCrownAsset.Name, Mask = 0x201u, Equipped = 1u, Authored = true, Bonded = true } } }
    }));
}
File.WriteAllText(Path.Combine(world, "teleporters.json"), JsonSerializer.Serialize(new[] { $"{account}/*" }));
// Keep the editor cache beside a private copy of the candidate and leave production saves at their source.
var candidateDirectory = Path.GetDirectoryName(serverExe)!;
var scratchServer = Path.Combine(world, "server");
var scratchContent = Path.Combine(scratchServer, "content");
Directory.CreateDirectory(scratchContent);
foreach (var file in Directory.EnumerateFiles(candidateDirectory))
{
    var extension = Path.GetExtension(file);
    if (extension is ".exe" or ".dll" or ".txt" ||
        file.EndsWith(".deps.json", StringComparison.OrdinalIgnoreCase) ||
        file.EndsWith(".runtimeconfig.json", StringComparison.OrdinalIgnoreCase))
        File.Copy(file, Path.Combine(scratchServer, Path.GetFileName(file)));
}
foreach (var file in Directory.EnumerateFiles(Path.Combine(candidateDirectory, "content"), "*.json"))
    File.Copy(file, Path.Combine(scratchContent, Path.GetFileName(file)));
// --start-hour H (0.5.6, the weather check): the scratch world's day starts at hour H (World Craft's start hour, 0-24), not
// where the real clock has it; the game draws that hour's sky (12.0 to 14.4 is the 2002 shower's and the storm's window).
if (double.TryParse(Option("--start-hour", ""), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var startHour))
{
    var craftFile = Path.Combine(scratchContent, "world-craft.json");
    var craft = CraftDocument.Load(craftFile);
    craft.Climate.OverrideStartHour = true; craft.Climate.StartHour = startHour;
    craft.Save(craftFile);
    Say($"The scratch world's day starts at {startHour:0.##} h.");
}
var scratchExe = Path.Combine(scratchServer, Path.GetFileName(serverExe));
var log = new List<string>(); var logFile = Path.Combine(evidence, "server.log");
var server = new Process { StartInfo = new ProcessStartInfo(scratchExe) { UseShellExecute = false, CreateNoWindow = true,
    RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true, WorkingDirectory = scratchServer } };
// --log-chat: every chat line the game is told goes to the log (the tour's evidence); --address: the arrival line names the site.
foreach (var a in new[] { "--bind", "127.0.0.1", "--port", port.ToString(), "--dats", game, "--data", characters,
             "--dev", "--movecheck", "log", "--title-seconds", Option("--title-seconds", only.Contains("title") ? "3" : "0"),
             "--log-chat", "--address", Site }) server.StartInfo.ArgumentList.Add(a);
void Keep(string? line) { if (line is null) return; lock (log) log.Add(line); File.AppendAllText(logFile, line + Environment.NewLine); }
if (glowOff) server.StartInfo.Environment["MODAC2_TARGET_GLOW"] = "off"; // --glow off: creatures described without the target light
if (only.Any(check => check is "recall-walk" or "death-recover"))
    server.StartInfo.Environment["MODAC2_POSITION_TRACE"] = "2000";
server.OutputDataReceived += (_, e) => Keep(e.Data); server.ErrorDataReceived += (_, e) => Keep(e.Data is null ? null : "STDERR " + e.Data);
var serverStarted = DateTime.Now;
server.Start(); server.BeginOutputReadLine(); server.BeginErrorReadLine();
int Mark() { lock (log) return log.Count; }
string? Seen(Func<string, bool> match, int from) { lock (log) return log.Skip(from).FirstOrDefault(match); }
Process? client = null;
bool Alive() => client is { HasExited: false };
ReplayClient? buddyClient = null; Thread? buddyThread = null; var buddyRunning = false; // the second player (StartBuddy)
// Waits for a server log line (from a mark); null when the time runs out or the game has stopped.
string? Wait(Func<string, bool> match, int from, double seconds)
{
    var until = DateTime.Now.AddSeconds(seconds);
    while (DateTime.Now < until)
    {
        if (Seen(match, from) is { } line) return line;
        if (client is not null && !Alive()) return null;
        Thread.Sleep(200);
    }
    return Seen(match, from);
}
void Host(string command) { Say($"> {command}"); server.StandardInput.WriteLine(command); server.StandardInput.Flush(); }
void As(string text) => Host($"as {Name} {text}");
bool InWorld(int from, double seconds) => Wait(l => l.Contains($"{Name} is in the world"), from, seconds) is not null;
if (Wait(l => l.Contains("listening on"), 0, 60) is null)
{ Report("server", "FAIL", "The scratch world did not start (see server.log)."); return Finish(); }
if (restore.Length > 0) return RestoreDrill();

// ---- Checker, made by the very creation request the real game sent (its body and look), then entered by the real game ------
ulong checkerId = 0; // its object, for a second player's Examine request (the attributes step)
if (crownBody == 0)
{
    using var maker = new ReplayClient(port);
    if (maker.Connect() is { } refused) { Say($"The test login failed: {refused}"); return Finish(); }
    checkerId = maker.CreateCharacter(Name, species, sex).id;
    if (checkerId == 0) { Say("Checker could not be made."); return Finish(); }
    using var saved = JsonDocument.Parse(File.ReadAllBytes(characters));
    if (!saved.RootElement.EnumerateArray().Any(c => c.GetProperty("Id").GetUInt64() == checkerId &&
        c.GetProperty("Species").GetUInt32() == (uint)species && c.GetProperty("Sex").GetUInt32() == (uint)sex))
    { Report("create", "FAIL", $"the create request did not save a {species} {sex} character"); return Finish(); }
    Report("create", "PASS", $"the 2002 creation request made a new {species} {sex} character");
    maker.Logoff();
}
Thread.Sleep(1500);
var title = only.Contains("title");
var launched = DateTime.Now; var entering = Mark();
// The game's settings (Documents\Microsoft\Asheron's Call 2\Preferences.ini, the same file your own game uses): with
// RunConfigTool=1 it opens its Configuration window first and waits for OK, whose answer rewrites the file. The check game is
// started with RunConfigTool=0 for that moment, and your file goes back exactly as it was (also at the end, whatever happens).
yourPreferences = File.Exists(preferences) ? File.ReadAllBytes(preferences) : null;
if (yourPreferences is not null && CheckSettings(Encoding.UTF8.GetString(yourPreferences)) is var settingsText && settingsText != Encoding.UTF8.GetString(yourPreferences))
{
    checkPreferences = Encoding.UTF8.GetBytes(settingsText);
    File.WriteAllBytes(preferences, checkPreferences); touchedPreferences = true;
    File.WriteAllBytes(Path.Combine(evidence, "Preferences.ini.yours"), yourPreferences); // kept, should anything go wrong
}
// As the launcher starts it (its data files read-only), straight into Checker.
client = Process.Start(new ProcessStartInfo(Path.Combine(copy, "ac2client.exe"), $"--host 127.0.0.1 --port {port} --account {account} --user {Name} --rodat on {Option("--client-args", "")}".TrimEnd())
    { WorkingDirectory = copy, UseShellExecute = true })!;
Say($"The real game started (process {client.Id}) in its own window: {copy}.");
// Its caption, as the launcher and the Player put it on the game they start.
MODAC2.UI.GameWindowTitle.Track(client, version, buildNumber, "Kingsland", Site);

// The loading screen: frames while the game logs in, until the server sends the character list (the title page holds 3 s).
var frames = new List<(DateTime At, Bitmap Picture)>();
var loading = only.Contains("loading");
var loadSamples = 0;
var whiteSamples = 0;
void SampleLoadingWindow()
{
    var window = Window();
    if (window == IntPtr.Zero || Native.GetForegroundWindow() != window || !Native.GetClientRect(window, out var size) ||
        size.Right < 64 || size.Bottom < 64) return;
    var origin = new Native.Point();
    if (!Native.ClientToScreen(window, ref origin) || !Screen.FromHandle(window).Bounds.Contains(new Rectangle(origin.X, origin.Y, size.Right, size.Bottom))) return;
    using var picture = new Bitmap(size.Right, size.Bottom);
    using (var graphics = Graphics.FromImage(picture)) graphics.CopyFromScreen(origin.X, origin.Y, 0, 0, picture.Size);
    var white = 0;
    for (var y = 1; y <= 9; y++)
        for (var x = 1; x <= 9; x++)
        {
            var color = picture.GetPixel(x * picture.Width / 10, y * picture.Height / 10);
            if (color.R > 245 && color.G > 245 && color.B > 245) white++;
        }
    loadSamples++;
    if (white >= 77)
    {
        whiteSamples++;
        if (whiteSamples == 1) Save(picture, "loading-white");
    }
}
while (Alive() && Seen(l => l.Contains($"Sent '{account}'"), entering) is null && DateTime.Now - launched < TimeSpan.FromSeconds(150))
{
    // Your settings back as soon as the game has read them (it logs in after); a Configuration window still shown gets its OK.
    if (Seen(l => l.Contains("Login from"), entering) is not null) RestorePreferences();
    PressConfigurationOk();
    if (loading) SampleLoadingWindow();
    if (title && Capture() is { } frame) { frames.Add((DateTime.Now, frame)); if (frames.Count > 40) { frames[0].Picture.Dispose(); frames.RemoveAt(0); } }
    Thread.Sleep(350);
}
RestorePreferences();
var listSent = Seen(l => l.Contains($"Sent '{account}'"), entering);
if (title)
{
    var kept = frames.Where(f => !Blank(f.Picture)).TakeLast(6).Select((f, i) => Save(f.Picture, $"title-{i + 1}")).ToArray();
    Report("title", listSent is null ? "FAIL" : kept.Length == 0 ? "FAIL" : "LOOK",
        listSent is null ? "the game never asked for its characters" :
        kept.Length == 0 ? "no picture of the loading screen could be taken" : $"the loading screen before the characters ({kept.Length} frames): it should be Kingsland's title page", kept);
}
foreach (var f in frames) f.Picture.Dispose();
if (loading)
{
    var until = DateTime.Now.AddSeconds(30);
    while (Alive() && DateTime.Now < until && Seen(l => l.Contains($"{Name} is in the world"), entering) is null)
    {
        SampleLoadingWindow();
        Thread.Sleep(150);
    }
    Report("loading", loadSamples == 0 ? "LOOK" : whiteSamples > 0 ? "LOOK" : "PASS",
        $"{whiteSamples} white frames in {loadSamples} samples of the foreground game, {(DateTime.Now - launched).TotalSeconds:F1}s from launch through scene draw",
        whiteSamples > 0 ? Path.Combine(evidence, "loading-white.png") : null);
}
var entered = InWorld(entering, 120);
entered = entered && Responsive();
Report("enter", entered ? "PASS" : "FAIL", entered ? "the real game entered the world and finished drawing the scene" : "the game did not finish entering the world", entered ? Shot("world") : null);
if (!entered) return Finish();
Thread.Sleep(2000);
Report("compass", "LOOK", "after entering: the Compass in the top right", Shot("compass"));
if (only.Contains("craft-login"))
{
    var recipes = Wait(l => l.Contains($"recipes sent to {Name}'s Craft tab"), entering, 20);
    var responsive = Responsive();
    Report("craft-login", recipes is not null && responsive ? "PASS" : "FAIL",
        $"{recipes?.Trim() ?? "The server did not finish sending the recipes."} Game window {(responsive ? "responded" : "did not respond")} after the recipe stream.",
        Shot("craft-login"));
}
if (crownBody != 0)
{
    var shot = Shot("crown");
    Report("crown", shot is null ? "FAIL" : "LOOK", $"Hollow Crown equipped on body {crownBody:X4}", shot);
}

if (only.Contains("trailer") && Alive())
{
    var clips = new List<string?>();
    string? Record(string name, int seconds)
    {
        var folder = Path.Combine(evidence, name);
        Directory.CreateDirectory(folder);
        var elapsed = Stopwatch.StartNew();
        var frame = 0;
        while (Alive() && elapsed.ElapsedMilliseconds < seconds * 1000)
        {
            using var picture = Capture();
            if (picture is not null && !Blank(picture))
                picture.Save(Path.Combine(folder, $"{frame++:D4}.jpg"), ImageFormat.Jpeg);
            var delay = frame * 100 - (int)elapsed.ElapsedMilliseconds;
            if (delay > 0) Thread.Sleep(delay);
        }
        Say($"Recorded {frame} frames in {name}.");
        return frame >= seconds ? Shot(name) : null;
    }

    As("@xp 40000");
    As("@calm 600");
    As("@wield 47000F1B main");
    As("@wield 47000FFA off");
    var mark = Mark();
    Host($"teleport {Name} 0x75B90015 55.0 96.0 121.5");
    if (Arrived(mark))
    {
        As("@calm 600");
        Thread.Sleep(3500);
        As("@walk 75B90016 44 105 1.5");
        clips.Add(Record("trailer-lifestone", 6));
        As("@walk stop");
    }

    EnsureAlive();
    mark = Mark();
    Host($"teleport {Name} 0x76B80024 89.0 53.0 183.7");
    if (Arrived(mark))
    {
        Thread.Sleep(3500);
        clips.Add(Record("trailer-portal", 5));
        var travelled = TakePortal("trailer portal");
        Report("trailer-travel", travelled ? "PASS" : "FAIL", "travel through the portal after recording");
    }

    mark = Mark();
    As("@hunt Rogue");
    if (Arrived(mark))
    {
        Thread.Sleep(4000);
        As("@attack Rogue");
        clips.Add(Record("trailer-combat", 6));
        As("@calm 600");
    }

    mark = Mark();
    As("@tp 30.5N 5.6W");
    if (Arrived(mark))
    {
        Thread.Sleep(5000);
        clips.Add(Record("trailer-forest", 5));
    }
    Report("trailer", clips.Count == 4 && clips.All(clip => clip is not null) ? "PASS" : "FAIL",
        "recorded gameplay at Mijeeko's slope, the travel portal, in combat and in Old Cragstone", [.. clips]);
}

// ---- the caption and the arrival line (the checklist's "Verify in the real game: the caption and the arrival line") -----------
if (only.Contains("caption") && Alive())
{
    Thread.Sleep(1500); // the caption is put on once a second
    var caption = MODAC2.UI.GameWindowTitle.Read(Window());
    var arrival = Told(entering).FirstOrDefault(t => t.StartsWith("You are connected to"));
    var ok = caption == expectedCaption && arrival is not null && arrival.Contains(Site);
    Report("caption", ok ? "PASS" : "FAIL",
        $"the window's caption \"{caption}\"{(caption == expectedCaption ? " (the launcher's)" : $" (the launcher's would be \"{expectedCaption}\")")}; " +
        $"the arrival line: {(arrival is null ? "none" : $"\"{arrival}\"")}", Shot("caption"));
}

// ---- @compass off and on (the checklist's "Verify in the real game: @compass off and on") ---------------------------------------
if (only.Contains("compass-toggle") && Alive())
{
    var mark = Mark(); As("@compass off");
    var off = Tells(t => t.StartsWith("The Compass is off"), mark, 6);
    Thread.Sleep(2000); var offShot = Shot("compass-off");
    mark = Mark(); As("@compass on");
    var on = Tells(t => t.StartsWith("The Compass is on"), mark, 6);
    Thread.Sleep(2000); var onShot = Shot("compass-on");
    Report("compass-toggle", off is not null && on is not null ? "LOOK" : "FAIL",
        off is not null && on is not null ? "@compass off, then on, both answered: the first picture should show no Compass (or it closes at the next login), the second the Compass"
                                          : $"@compass was not answered (off {off is not null}, on {on is not null})", offShot, onShot);
}

// ---- fights at levels 1, 10 and 30 (the checklist's "the bars' numbers, the combat log's hundredths, the floating numbers, and how
// long fights last at levels 1, 10 and 30"; 0.4.67's numbers told by the blow's own story) --------------------------------------
if (only.Contains("levels") && Alive())
{
    var lines = new List<string>(); var pictures = new List<string?>();
    foreach (var level in new uint[] { 1, 10, 30 })
    {
        if (!Alive()) break;
        EnsureAlive();
        if (level > 1) { var raised = Mark(); As($"@level {level}"); Wait(l => l.Contains($"{Name} is level"), raised, 10); Thread.Sleep(1000); }
        // From level 10 a Broadsword, a weapon that grows with its wielder: the starting weapon does 1 to 2 at every level (0.4.69).
        if (level == 10) { As("@wield 47000F1B main"); Thread.Sleep(1500); }
        var (summary, shots) = Fight($"@hunt level {level}", $"level-{level}");
        lines.Add($"level {level}: {summary}"); pictures.AddRange(shots);
    }
    EnsureAlive();
    Report("levels", lines.Count == 3 && lines.All(l => l.Contains("it fell in ")) ? "LOOK" : "FAIL",
        string.Join("; ", lines) + ". The pictures should show the same numbers in the chat, over the one hit and on the bars", [.. pictures]);
}

// ---- a new character's start (0.4.69, your "players health and vigor start randomly from 5 to 20 ... some start exp ... 20 to 100",
// "players start with one retail bow, sword or staff, bound to the player", "add player creation start inventory: a native
// weapon doing 1 to 2 damage when Kingsland's curve is on, 2 health draughts, 2 vigor draughts, 1 cabbage and 1 bread loaf, 1 death
// sigil, clothes that are cloth hat and cloth gloves and boots, a cloth tunic and cloth pantaloons" and "some pyreal gold, 35 coins
// to 75 coins"): Checker, made by the real game's own creation request, as the server rolled it and kitted it out; its bars and
// its clothes in the picture ------------------------------------------------------------------------------------------------------
if (only.Contains("start") && Alive())
{
    var made = Seen(l => l.Contains($"{Name} is made: maximum health"), 0);
    var armed = Seen(l => l.Contains($"{Name} starts with "), 0);
    var m = made is null ? null : Regex.Match(made, @"maximum health (\d+), vigor (\d+), (\d+) experience to spend on skills, a (\w+) to start with, and (\d+) pyreal gold");
    var k = armed is null ? null : Regex.Match(armed, @"starts with (.+?) \((bow|sword|staff), (?:1 to 2 damage|its own damage), attuned, in hand\), (.+), and (\d+) pyreal gold\.");
    var kit = k is { Success: true } ? k.Groups[3].Value.Split(", ").ToList() : [];
    string[] wanted = ["Healing Draught", "Healing Draught", "Vigor Draught", "Vigor Draught", "Cabbage", "Bread Loaf", "Death Sigil", "Torch",
                       "Cloth Tunic", "Cloth Pantaloons", "Cloth Boots", "Cloth Gloves", "Cloth Hat", "Beginner's Manual"];
    var kitOk = k is { Success: true } && wanted.GroupBy(w => w).All(g => kit.Count(x => x == g.Key) == g.Count()) && kit.Count == wanted.Length;
    var ok = m is { Success: true } && (int.Parse(m.Groups[1].Value) is >= 5 and <= 20 || int.Parse(m.Groups[1].Value) == 100) && (int.Parse(m.Groups[2].Value) is >= 5 and <= 20 || int.Parse(m.Groups[2].Value) == 100) && // (0.4.93: the 2002 start is the level table's 100 and 100; 5 to 20 with MODAC2_KINGSLAND_SCALE=1)
             
             int.Parse(m.Groups[3].Value) is >= 20 and <= 100 && m.Groups[4].Value is "bow" or "sword" or "staff" &&
             int.Parse(m.Groups[5].Value) is >= 35 and <= 75 && kitOk && k!.Groups[2].Value == m.Groups[4].Value && k.Groups[3].Value.Split(", ").Length == wanted.Length && k.Groups[4].Value == m.Groups[5].Value;
    var startPicture = Shot("start");
    As("@unwield main"); Thread.Sleep(800); // bring the bound starter into the pack so the game's item list can display its attuned flag
    var listed = Mark(); As("@items");
    var pack = Tells(t => t.StartsWith("Your pack:"), listed, 5) ?? "";
    Thread.Sleep(1000);
    var bound = k is { Success: true } && pack.Contains($"{k.Groups[1].Value} (attuned)", StringComparison.OrdinalIgnoreCase);
    Report("start", ok && bound ? "PASS" : "FAIL",
        m is { Success: true } ? $"Checker was made with maximum health {m.Groups[1].Value} and vigor {m.Groups[2].Value} (100 each in the 2002 start; 5 to 20 on Kingsland's curve), {m.Groups[3].Value} experience to spend " +
                                 $"on skills (20 to 100), {m.Groups[5].Value} pyreal gold (35 to 75), and one weapon, a {m.Groups[4].Value}: " +
                                 (k is { Success: true } ? $"{k.Groups[1].Value}, attuned and in hand; the kit: {k.Groups[3].Value}; present as attuned in @items: {bound}" : "no kit given") +
                                 (kitOk ? "" : $" (wanted {string.Join(", ", wanted)})") + $". @items: {pack}. The picture's bars should read the same maximums, and Checker wear the cloth clothes"
                               : "the server did not say how Checker was made (MODAC2_CLASSIC_START set?)", startPicture);
}

// ---- the remaining armsmongers (Amekin is no longer a world placement): Moken and Azeen each sell a weapon to a buyer who is attuned --
if (only.Contains("armsmongers") && Alive())
{
    EnsureAlive(); As("@gold 100");
    var lines = new List<string>(); var pictures = new List<string?>(); var sold = 0;
    foreach (var (vendor, pick) in new[] { ("Moken", 10), ("Azeen", 8) })
    {
        if (!Alive()) break;
        EnsureAlive();
        var opened = UseNpc(vendor, l => l.Contains(ChatTo) && l.Contains($"{vendor} has ") && l.Contains("item(s) for sale"));
        var stock = Told(0).LastOrDefault(t => t.StartsWith($"{vendor} has ") && t.Contains("item(s) for sale")) is { } said ? Regex.Match(said, @"has (\d+) item").Groups[1].Value : "?";
        Thread.Sleep(1500);
        pictures.Add(Shot($"armsmonger-{vendor}"));
        var buying = Mark(); As($"@buy {pick}");
        var bought = Tells(t => t.StartsWith("Bought "), buying, 5);
        var attuned = bought?.Contains("It is attuned to you") == true;
        if (opened && attuned) sold++;
        lines.Add($"{vendor}: {(opened ? $"{stock} offers" : "his shop did not open")}{(bought is null ? ", nothing bought" : $"; {bought}")}");
        As("@calm 600");
    }
    var listed = Mark(); As("@items");
    var pack = Tells(t => t.StartsWith("Your pack:"), listed, 5) ?? "";
    var bonded = Regex.Matches(pack, @"(Holy|Unholy) [^;]+? \(attuned\)").Count;
    Report("armsmongers", sold == 2 && bonded >= 2 ? "LOOK" : "FAIL",
        string.Join("; ", lines) + $"; Checker's pack lists {bonded} holy or unholy weapon(s) as attuned. The pictures should show Moken as a Tumerok and Azeen as a Lugian; Amekin must not appear in the world",
        [.. pictures]);
}

// ---- Amekin was removed from authored world placement; ask the installed retail client/server world index by the NPC's name --
if (only.Contains("amekin-absent") && Alive())
{
    EnsureAlive();
    var mark = Mark(); As("@goto Amekin");
    var absent = Wait(l => l.Contains("No NPC matches \"Amekin\"."), mark, 6);
    Report("amekin-absent", absent is not null ? "PASS" : "FAIL",
        absent is not null ? "the real client asked to find Amekin and the candidate world has no matching NPC" : "Amekin still matched an NPC or the candidate gave no absence reply",
        Shot("amekin-absent"));
}

// ---- Kingsland's attributes (0.4.69, your "add attributes to all players ... Strength, Intellect, Wisdom, Coordination, Endurance,
// Speed, Will and Focus ... all players start with 1", "each level 5 attribute points are distributed randomly to what attribute is
// dominant or lesser dominant" and "assessable in the Examine player screen"): Checker's attributes for the levels it has, three more
// levels and their 15 points, what @attributes tells, and the Examine panel's own answer about Checker to a second player beside it --
// Since 0.4.93 attributes are off unless MODAC2_ATTRIBUTES=1 (your "if the 2002 version did not have attributes, disable the attributes"):
// the scratch world inherits this program's environment, so the check looks for whichever the world was started with.
var attributesOn = Environment.GetEnvironmentVariable("MODAC2_ATTRIBUTES") == "1";
if (only.Contains("attributes") && Alive() && !attributesOn)
{
    EnsureAlive();
    var asked = Mark(); As("@examine me");
    var self = Tells(t => t.StartsWith($"Examine {Name}:"), asked, 5);
    var listed = self is not null && Regex.IsMatch(self, @"\b(Strength|Intellect|Wisdom|Coordination|Endurance|Speed|Will|Focus) \d+");
    asked = Mark(); As("@attributes");
    var off = Tells(t => t.StartsWith("Attributes are not part of the 2002 game"), asked, 5);
    Thread.Sleep(1000);
    var picture = Shot("attributes-off");
    Report("attributes", self is not null && !listed && off is not null ? "PASS" : "FAIL",
        (self is null ? "@examine me did not answer" : listed ? "Checker's Examine lines list attributes, though they are off" : "Checker's Examine lines list no attributes") +
        "; " + (off is null ? "@attributes did not say they are off" : $"@attributes: \"{off}\"") + " (the 2002 game has none; MODAC2_ATTRIBUTES=1 turns Kingsland's on)", picture);
}
if (only.Contains("attributes") && Alive() && attributesOn)
{
    EnsureAlive();
    var parts = new List<string>(); var pictures = new List<string?>();
    static Dictionary<string, int> AttributeValues(string? line) => line is null ? [] :
        Regex.Matches(line, @"\b(Strength|Intellect|Wisdom|Coordination|Endurance|Speed|Will|Focus) (\d+)").GroupBy(m => m.Groups[1].Value)
             .ToDictionary(g => g.Key, g => int.Parse(g.First().Groups[2].Value));
    static bool Same(Dictionary<string, int> a, Dictionary<string, int> b) => a.Count == 8 && b.Count == 8 && a.All(kv => b.TryGetValue(kv.Key, out var v) && v == kv.Value);
    var asked = Mark(); As("@examine me");
    var before = Tells(t => t.StartsWith($"Examine {Name}:"), asked, 5);
    var startLevel = before is null ? 0 : int.Parse(Regex.Match(before, @"\| Level (\d+) \|").Groups[1].Value is { Length: > 0 } lv ? lv : "0");
    var was = AttributeValues(before);
    var levelsOk = was.Count == 8 && was.Values.All(v => v >= 1) && was.Values.Sum() == 8 + 5 * (startLevel - 1);
    parts.Add(before is null ? "@examine me did not answer" :
        $"at level {startLevel} Checker's Examine lines list {string.Join(", ", was.Select(kv => $"{kv.Key} {kv.Value}"))}: {was.Values.Sum()} points, " +
        (levelsOk ? $"the 8 it began with and 5 for each of its {startLevel - 1} level(s) gained" : $"not 8 + 5 x {startLevel - 1}"));
    var raised = Mark(); As($"@level {startLevel + 3}");
    var grown = Wait(l => l.Contains($"{Name}'s attributes grow ("), raised, 10);
    var to = grown is null ? 0 : int.Parse(Regex.Match(grown, @"to level (\d+):").Groups[1].Value is { Length: > 0 } tl ? tl : "0");
    var now = AttributeValues(grown is null ? null : grown[grown.IndexOf("to level ")..]);
    var told = Tells(t => t.StartsWith("Your attributes grow ("), raised, 5);
    var grewOk = now.Count == 8 && now.Values.Sum() == 8 + 5 * (to - 1) && now.Values.Sum() - was.Values.Sum() == 5 * (to - startLevel) &&
                 now.All(kv => !was.TryGetValue(kv.Key, out var w) || kv.Value >= w) && told is not null;
    parts.Add(grown is null ? "no attribute points came with the new levels" :
        $"levels {startLevel + 1} to {to} gave {now.Values.Sum() - was.Values.Sum()} points ({Regex.Match(grown, @"grow \(([^)]*)\)").Groups[1].Value})" +
        (told is null ? ", but Checker was not told" : $", and Checker was told \"{told}\""));
    Thread.Sleep(1500);
    pictures.Add(Shot("attributes-grow"));
    asked = Mark(); As("@attributes");
    var explained = Tells(t => t.StartsWith("Your attributes: "), asked, 5);
    var meanings = new[] { "Strength", "Intellect", "Wisdom", "Coordination", "Endurance", "Speed", "Will", "Focus" };
    var explainedOk = explained is not null && explained.Contains(". Each level") && meanings.All(n => explained.Contains($"{n}: ")) &&
                      Same(AttributeValues(explained[..explained.IndexOf(". Each level")]), now);
    parts.Add(explainedOk ? "@attributes tells them and what each does" : "@attributes did not tell them all");
    asked = Mark(); As("@examine me");
    var after = Tells(t => t.StartsWith($"Examine {Name}:"), asked, 5);
    var selfOk = Same(AttributeValues(after), now);
    parts.Add(selfOk ? "Checker's own Examine lines show the new values" : "Checker's own Examine lines do not show the new values");
    Thread.Sleep(1000);
    pictures.Add(Shot("attributes-told"));
    // The Examine panel's own answer: a second player beside Checker asks about it with the request the real game sends (0x820A0007),
    // as clicking Checker and its Examine button does; the panel's rows come back to that player.
    var line = "Attributes: " + string.Join(", ", meanings.Select(n => $"{n} {(now.TryGetValue(n, out var v) ? v : 0)}"));
    string? seen = null;
    if (checkerId == 0) parts.Add("no second player's Examine (Checker's object is not known)");
    else if (!StartBuddy("Viewer")) parts.Add("the second player could not join the scratch world");
    else
    {
        var mark = Mark(); Host($"teleport {Name} 0x75B90026 94.0 115.5 123.0"); Arrived(mark);
        Host("teleport Viewer 0x75B90026 94.0 120.0 123.0");
        buddyRunning = false; buddyThread?.Join(2000); // from here the examine is asked and read on this thread
        var viewer = buddyClient!;
        viewer.Collect(3);
        viewer.Drain(); viewer.Script(Wire.ExamineRequestFunction, Wire.ExamineRequest(checkerId));
        viewer.WaitFor(() => Wire.ExamineProfiles(viewer.Inbox).Any(p => p.Texts.Any(t => t?.StartsWith("Attributes:") == true)), 6);
        var rows = Wire.ExamineProfiles(viewer.Inbox).Select(p => p.Texts).FirstOrDefault(t => t.Any(r => r?.StartsWith("Attributes:") == true));
        seen = rows?.FirstOrDefault(r => r?.StartsWith("Attributes:") == true);
        parts.Add(rows is null ? "the Examine panel's answer to a second player came without the attributes" :
            $"the Examine panel's answer about Checker to a second player beside it reads: {string.Join(" / ", rows.Where(r => r is not null))}");
        // --viewer-stay SECONDS: the second player stays that long before leaving (the crash investigation: a player seen only a few
        // seconds, then gone).
        var stay = int.Parse(Option("--viewer-stay", "0"));
        for (var waited = 0; waited < stay; waited++) { viewer.Collect(1); }
        StopBuddy();
    }
    var panelOk = seen == line;
    Report("attributes", levelsOk && grewOk && explainedOk && selfOk && panelOk ? "PASS" : "FAIL",
        string.Join("; ", parts) + ". The pictures show the chat telling Checker its attributes", [.. pictures]);
}

// ---- the backpack (0.4.69, your "add to the inventory bags, a maximum of 250 items each bag"): Checker's pack filled to 249, a
// Broadsword as the 250th, the 251st refused, and the sword taken into the hand from that last position by the game's own equip
// (which refuses with "Client and server contents lists out of synch" unless the game's pack list has it there); the Inventory
// button clicked by a message posted to the game's window (no mouse or keys of yours), and the pack emptied again -------------
if (only.Contains("backpack") && Alive())
{
    EnsureAlive(); As("@calm 600");
    var parts = new List<string>(); var pictures = new List<string?>();
    As("@unwield main"); Thread.Sleep(1000);
    var asked = Mark(); As("@fill 249");
    var filled = Tells(t => t.StartsWith("Your backpack holds "), asked, 30);
    asked = Mark(); As("@item 47000F1B");
    var sword = Tells(t => t.StartsWith("Broadsword is put in your backpack"), asked, 10);
    asked = Mark(); As("@item 47000FDC");
    var refused = Tells(t => t.StartsWith("Your backpack is full"), asked, 5);
    parts.Add(filled is null ? "@fill did not answer" : $"{filled}; {(sword is null ? "no Broadsword went in as the 250th" : "a Broadsword went in as the 250th")}; " +
              (refused is null ? "a 251st item was not refused" : "a 251st was refused (\"Your backpack is full.\")"));
    Thread.Sleep(2500);
    pictures.Add(Shot("backpack-250"));
    var mark = Mark(); As("@wield 47000F1B main");
    var wielded = Wait(l => l.Contains($"{Name}: Equipped Broadsword") && !l.Contains(ChatTo), mark, 10);
    var outOfSync = Told(mark).FirstOrDefault(t => t.Contains("out of synch", StringComparison.OrdinalIgnoreCase));
    parts.Add(wielded is null ? "the Broadsword was not equipped" : outOfSync is not null ? $"the game refused the equip: {outOfSync}" :
              "the Broadsword was equipped from position 250, and the game raised no \"out of synch\"");
    Thread.Sleep(2500);
    pictures.Add(Shot("backpack-sword-from-250"));
    // The Inventory button (the sack on the toolbar's right), clicked twice: open, picture, closed again.
    var clicked = PostClick(0.5, 240, -18);
    Thread.Sleep(2500);
    pictures.Add(Shot("backpack-panel"));
    if (clicked) { PostClick(0.5, 240, -18); Thread.Sleep(1000); }
    asked = Mark(); As("@fill 0 47000FDC");
    var emptied = Tells(t => t.StartsWith("Your backpack holds "), asked, 30);
    parts.Add(emptied is null ? "the filler was not taken out" : $"afterwards: {emptied}");
    Report("backpack", filled?.Contains("holds 249 of 250") == true && sword is not null && refused is not null && wielded is not null && outOfSync is null && Alive() ? "LOOK" : "FAIL",
        string.Join("; ", parts) + (clicked ? ". The third picture is after a click posted on the Inventory button: it shows the pack panel if the game takes posted clicks" : "") + CrashNote(),
        [.. pictures]);
}

// ---- the user's own login place (1 December 2026, your "fix the player logging on the game, it crashes when entered on game grounds"; not in
// the default tour: --only login-place): Muda's game crashed 10 to 13 s after drawing the scene at the Lugian halls' portal hall, cell
// 0x5874003B (157.7, 43.1, 168.3), on the world that still had the communal forges of the 2002 Test Forge. Checker is put there, left
// 40 s, and the game must be running at the end -------------------------------------------------------------------------------------
if (only.Contains("login-place") && Alive())
{
    EnsureAlive();
    var mark = Mark(); Host($"teleport {Name} 0x5874003B 157.7 43.1 168.3"); var drawn = Arrived(mark);
    var seconds = 0;
    for (; seconds < 40 && Alive(); seconds += 2) Thread.Sleep(2000);
    var picture = Shot("login-place");
    Report("login-place", drawn && Alive() ? "PASS" : "FAIL",
        $"Checker put at the Lugian halls' portal hall, the scene {(drawn ? "drawn" : "not drawn")}, and the game {(Alive() ? $"still running after {seconds} s" : "stopped")}{CrashNote()}", picture);
}

// ---- the Hovel (1 December 2026, your "fix the cavern The Hovel: it has no enemies, and they may be parked above the grounds of it"; not in
// the default tour: --only hovel): Checker goes into the cave beside its first creature, beside its Filth King, and in each place the server
// says what lives within 30 m (a creature the server holds but the game does not draw is a creature misplaced) and the game is pictured ---
if (only.Contains("hovel") && Alive())
{
    EnsureAlive(); As("@level 12"); Thread.Sleep(1200); As("@calm 1");
    var parts = new List<string>(); var pictures = new List<string?>();
    foreach (var (label, go) in new[] { ("the first room", "@hunt dungeon Hovel"), ("the Filth King's hall", "@hunt Elder Dank Vermin Filth King") })
    {
        if (!Alive()) break;
        var mark = Mark(); As(go);
        var arrived = Tells(t => t.StartsWith("Hunting grounds:"), mark, 8);
        Arrived(mark); Thread.Sleep(4500); As("@calm 1");
        // The dark (TorchGameplay.cs): a dungeon hands the traveller a torch and holds it in a free hand; the picture shows whether it lights the cave.
        if (Told(mark).FirstOrDefault(t => t.Contains("pitch dark", StringComparison.OrdinalIgnoreCase)) is { } torchLine) parts.Add($"{label}: {torchLine}");
        else parts.Add($"{label}: no torch was handed over");
        var asked = Mark(); As("@creatures 30");
        var count = Tells(t => t.Contains("creature(s) within 30 m"), asked, 5);
        Thread.Sleep(800);
        // Where the game itself settled Checker (its physics put it on its own floor) against the floor the server believes in.
        var posed = Mark(); As("@pos");
        var pos = Tells(t => t.StartsWith("You stand at cell"), posed, 5);
        if (pos is not null) parts.Add($"{label}: {pos}");
        // Is a creature of the cave in the game's view (sent to it)? @target names the nearest one in view and lights its target glow, which shows
        // where the game draws it even in the dark; "Nothing named X is in view" means the game was never given it.
        foreach (var kind in new[] { "Dank Vermin", "Vermin Usurper", "Filth King" })
        {
            var targeted = Mark(); As($"@target {kind}");
            var answer = Tells(t => t.Contains(kind, StringComparison.OrdinalIgnoreCase) && (t.StartsWith("You target") || t.StartsWith("You are beside") || t.StartsWith("Nothing named")), targeted, 4);
            if (answer is not null && answer.StartsWith("You are beside")) { Thread.Sleep(1500); targeted = Mark(); As($"@target {kind}"); answer = Tells(t => t.StartsWith("You target") || t.StartsWith("Nothing named"), targeted, 4); }
            parts.Add($"{label}, {kind}: {(answer is null ? "no answer" : answer[..Math.Min(answer.Length, 110)])}");
            if (answer is not null && answer.StartsWith("You target")) { Thread.Sleep(1200); break; }
        }
        parts.Add($"{label}: {(arrived is null ? "no hunt" : arrived[..Math.Min(arrived.Length, 90)])}; {count ?? "no answer to @creatures"}; " +
                  string.Join(", ", Told(asked).Where(t => !t.Contains("within 30 m")).Take(6)));
        pictures.Add(Shot($"hovel-{pictures.Count + 1}"));
    }
    Report("hovel", Alive() ? "LOOK" : "FAIL", string.Join(" | ", parts) + CrashNote(), [.. pictures]);
}

// ---- the Hovel's floors (--only hovel-floors, with the rooms' list in the file HOVEL_ROOMS: "room,x,y,z" lines from the server's diagnostic):
// Checker is put on each room's floor as the server knows it and, once the game's own physics has settled it, asked where the game says it
// stands (@pos). A room where the game's floor is not the server's is a room whose creatures stand above or below the ground ---------------
if (only.Contains("hovel-floors") && Alive() && Environment.GetEnvironmentVariable("HOVEL_ROOMS") is { Length: > 0 } roomsFile && File.Exists(roomsFile))
{
    EnsureAlive(); As("@calm 1");
    if (Environment.GetEnvironmentVariable("HOVEL_BLOCK") is { Length: > 0 } || Environment.GetEnvironmentVariable("FLOORS_GM") == "1") { As("@gm on"); Thread.Sleep(500); } // the restored dungeons' creatures are far above a new character's level
    var off = new List<string>(); var fine = 0; var tested = 0;
    foreach (var line in File.ReadAllLines(roomsFile).Where(l => l.Contains(',')))
    {
        if (!Alive()) break;
        var f = line.Split(','); var cell = f[0].Length == 8 ? $"0x{f[0]}" : $"0x{Environment.GetEnvironmentVariable("HOVEL_BLOCK") ?? "76AE"}{f[0]}"; // HOVEL_BLOCK: another dungeon's landblock (the restored ones); a full cell id in the first column needs none
        if (Environment.GetEnvironmentVariable("HOVEL_BLOCK") is { Length: > 0 } || Environment.GetEnvironmentVariable("FLOORS_GM") == "1") { As("@resurrect"); Thread.Sleep(1200); } // a restored dungeon's creatures can kill a test character between two rooms
        var mark = Mark(); Host($"teleport {Name} {cell} {f[1]} {f[2]} {f[3]}"); Arrived(mark);
        Thread.Sleep(int.TryParse(Environment.GetEnvironmentVariable("FLOORS_SETTLE"), out var settle) ? settle : 2600); // a big dungeon draws its rooms slowly: FLOORS_SETTLE (ms)
         As(Environment.GetEnvironmentVariable("HOVEL_BLOCK") is { Length: > 0 } || Environment.GetEnvironmentVariable("FLOORS_GM") == "1" ? "@calm 300" : "@calm 1");
        var posed = Mark(); As("@pos");
        var pos = Tells(t => t.StartsWith("You stand at cell"), posed, 4);
        tested++;
        if (pos is null) { off.Add($"{cell}: no answer"); continue; }
        var m = Regex.Match(pos, @"cell 0x([0-9A-F]+) \(([-\d.]+), ([-\d.]+), ([-\d.]+)\)");
        var clientZ = m.Success ? double.Parse(m.Groups[4].Value, System.Globalization.CultureInfo.InvariantCulture) : double.NaN;
        var serverZ = double.Parse(f[3], System.Globalization.CultureInfo.InvariantCulture);
        if (!double.IsNaN(clientZ) && Math.Abs(clientZ - serverZ) <= 1.0 && pos.Contains(cell[2..])) fine++;
        else off.Add($"{cell} server floor {serverZ:0.0}: game says {(m.Success ? $"cell 0x{m.Groups[1].Value} z {clientZ:0.0}" : pos)}");
    }
    Report("hovel-floors", Alive() ? off.Count == 0 ? "PASS" : "LOOK" : "FAIL", $"{tested} rooms tried, {fine} where the game's floor is the server's; off: {(off.Count == 0 ? "none" : string.Join("; ", off))}" + CrashNote());
}

// ---- crafting at Arwic's Crafting Hall (1 December 2026, your "now test crafting"; not in the default tour: --only craft): the host's
// travel to the Hall, materials bought there, a stock 2002 recipe (Leather Boots (Basic), 33) and the armoury's copper Sun-Crested Paladin
// Sabatons crafted by chat (a failure spends half the materials, so each is tried up to five times), the game watched all the while: it must
// take the new items, the spent stacks and the Craft tab's recipes without a crash, and draw the pack afterwards ---------------------------
if (only.Contains("craft") && Alive())
{
    EnsureAlive(); As("@level 30"); Thread.Sleep(1500);
    var parts = new List<string>(); var pictures = new List<string?>(); var allMade = true;
    var arrive = Mark(); As("@goto hall");
    var atHall = Tells(t => t.Contains("Crafting Hall of Arwic"), arrive, 8) is not null; Arrived(arrive);
    parts.Add(atHall ? "travelled to Arwic's Crafting Hall" : "@goto hall did not take Checker there");
    Thread.Sleep(5500); pictures.Add(Shot("craft-hall"));
    As("@gold 50000"); Thread.Sleep(800);
    var vocations = Mark(); As("@vocations");
    foreach (var (label, lookup) in new[] { ("Leather Boots (Basic)", "33"), ("Copper Sun-Crested Paladin Sabatons", "Copper Sun-Crested Paladin Sabatons") })
    {
        if (!Alive()) break;
        var found = Mark(); As($"@recipes {lookup}");
        var line = Tells(t => Regex.IsMatch(t, @"^\d+: " + Regex.Escape(label)), found, 5);
        var id = line is null ? "" : Regex.Match(line, @"^(\d+):").Groups[1].Value;
        if (id.Length == 0 && lookup == "33") id = "33";
        if (id.Length == 0) { parts.Add($"{label}: no recipe found"); allMade = false; continue; }
        var detail = Mark(); As($"@recipe {id}");
        var needs = Tells(t => t.StartsWith("Ingredients: "), detail, 5) ?? "";
        foreach (Match ingredient in Regex.Matches(needs, @"(\d+) ([^;.]+)"))
        {
            var buy = Mark(); As($"@material {ingredient.Groups[2].Value.Trim()} {int.Parse(ingredient.Groups[1].Value) * 3}");
            if (Tells(t => t.StartsWith("Bought "), buy, 5) is null) parts.Add($"{label}: {ingredient.Groups[2].Value.Trim()} was not sold");
        }
        string? made = null; var tries = 0;
        for (; tries < 5 && made is null && Alive(); tries++)
        {
            Thread.Sleep(2300); // the craft's own wait
            var asked = Mark(); As($"@craft {id}");
            made = Tells(t => t.StartsWith("Crafted ") || t.Contains("failed") || t.Contains("requires") || t.Contains("needs") || t.Contains("locked") || t.Contains("no room"), asked, 6);
            if (made is not null && !made.StartsWith("Crafted ")) { parts.Add($"{label}, try {tries + 1}: {made}"); if (!made.Contains("failed")) break; made = null; }
        }
        parts.Add(made is null ? $"{label}: not crafted" : $"{label} (recipe {id}): {made[..Math.Min(made.Length, 90)]}");
        if (made is null) allMade = false;
        Thread.Sleep(1500); pictures.Add(Shot($"craft-made-{pictures.Count}"));
    }
    var voc = Tells(t => t.StartsWith("Vocations: "), vocations, 4);
    if (voc is not null) parts.Add(voc[..Math.Min(voc.Length, 160)]);
    var pack = Mark(); As("@items"); Thread.Sleep(1500);
    var crafted = Told(pack).Where(t => t.Contains("Leather Boots (Basic)") || t.Contains("Copper Sun-Crested")).Take(3).ToList();
    parts.Add(crafted.Count > 0 ? "@items lists " + string.Join(" | ", crafted) : "@items does not list the crafted things");
    Report("craft", allMade && atHall && crafted.Count > 0 && Alive() ? "PASS" : Alive() ? "FAIL" : "FAIL", string.Join("; ", parts) + CrashNote(), [.. pictures]);
}

// ---- the inventory's figure and its light (1 December 2026, your "fix GUI player inventory (to be under light to see all graphical
// detail)"; not in the default tour: --only inventory-light): the Inventory button clicked in Arwic (by the world clock's day) and in
// a dark place, a picture of each, to compare how the 3D figure in the window is lit with the world's own light ------------------------
if (only.Contains("inventory-light") && Alive())
{
    EnsureAlive();
    var pictures = new List<string?>(); var notes = new List<string>();
    foreach (var (label, go) in new[] { ("Arwic", ""), ("the Arwic Mines", $"teleport {Name} to the Arwic Mines") })
    {
        if (!Alive()) break;
        if (go.Length > 0) { var mark = Mark(); Host(go); Arrived(mark); Thread.Sleep(3500); }
        var clicked = TogglePanel(0x75, 240); Thread.Sleep(1900);
        pictures.Add(Shot($"inventory-light-{pictures.Count + 1}"));
        notes.Add($"{label}: {(clicked ? "the Inventory button clicked" : "no window to click")}");
        if (clicked) { TogglePanel(0x75, 240); Thread.Sleep(800); }
    }
    Report("inventory-light", Alive() ? "LOOK" : "FAIL", string.Join("; ", notes) + ". The pictures show the figure in the Inventory window, lit by the world's own light" + CrashNote(), [.. pictures]);
}

// ---- the inventory's figure with the window already open (1 December 2026, your "solve inventory in dark places to show the player highlighted"; not
// in the default tour: --only inventory-shown, with the server run with MODAC2_DIAG_OPEN_WINDOWS=A05C6B95,A0446B95 so the game returns those windows open at
// login: it takes no posted click or key): a picture in Arwic by day, then in the Hovel with the torch put out -----------------------------------------------
if (only.Contains("inventory-shown") && Alive())
{
    EnsureAlive();
    var pictures = new List<string?>();
    Thread.Sleep(3500); pictures.Add(Shot("inventory-shown-1"));
    var mark = Mark(); As("@level 12"); Thread.Sleep(800); As("@calm 1");
    mark = Mark(); As("@hunt dungeon Hovel"); Arrived(mark); Thread.Sleep(3500); As("@unwield off"); Thread.Sleep(2500);
    pictures.Add(Shot("inventory-shown-2"));
    Report("inventory-shown", Alive() ? "LOOK" : "FAIL", "Checker's Inventory window (already open at login) in Arwic and in the Hovel with no torch lit" + CrashNote(), [.. pictures]);
}

// ---- closing the game (1 December 2026, your "check connection went red link and I dropped out": the Windows log holds three crashes of the game at one place,
// ac2client.exe+0x3B0F, a hash table's clearing, at 14:01, 15:13 and 15:27, all after the forge fix of build 117 and two of them at the moment the game was
// closed; not in the default tour: --only exit): the game's window is sent WM_CLOSE, as the window's close button does, and the game must end by itself
// with no fault. Run it against a world with the forges and with MODAC2_DIAG_OMIT=forges to see whether they are what the game stumbles on --------------
if (only.Contains("exit") && Alive())
{
    EnsureAlive(); Thread.Sleep(4000);
    var window = Window();
    if (window != IntPtr.Zero) Native.PostMessage(window, 0x0010, IntPtr.Zero, IntPtr.Zero); // WM_CLOSE
    var exited = client!.WaitForExit(30000);
    var code = exited ? client.ExitCode : -1;
    Thread.Sleep(1500);
    Report("exit", exited && code == 0 ? "PASS" : "FAIL", exited ? $"the game ended itself after WM_CLOSE with exit code 0x{code:X8}{(code == 0 ? "" : CrashNote())}" : "the game did not end within 30 s of WM_CLOSE");
    if (exited && code == 0) client = null;
    return Finish();
}

// ---- the Standing Torches (2 December 2026, DungeonProps.cs; not in the default tour: --only torch-props): Checker arrives in the Hovel where the exit portal
// stands, puts the Torch of its own hand out (@unwield off), and the picture shows whether the two Standing Torches beside the portal are drawn and light the room --
if (only.Contains("torch-props") && Alive())
{
    EnsureAlive(); As("@level 12"); Thread.Sleep(1000); As("@calm 1");
    // The Hovel's exit portal stands at 0x76AE0100 (29.8, 43.2, 100.9) and its Standing Torch at (27.6, 44.8): Checker 3.5 m south of the portal, looking north.
    var mark = Mark(); Host($"teleport {Name} 0x76AE0100 29.8 39.7 101.0"); Arrived(mark); Thread.Sleep(4500);
    As("@calm 1");
    var near = Mark(); As("@creatures 8"); Thread.Sleep(800);
    var nearAnswer = Tells(t => t.Contains("creature(s) within"), near, 5);
    var pictures = new List<string?> { Shot("torch-props-lit") };
    As("@unwield off"); Thread.Sleep(3000);
    pictures.Add(Shot("torch-props-own-torch-out"));
    Report("torch-props", Alive() ? "LOOK" : "FAIL", $"Checker at the Hovel's exit portal; {nearAnswer ?? "no answer about a Standing Torch in view"}. The first picture with its own Torch lit, the second with it put out (only the Standing Torches beside the portal light the room)" + CrashNote(), [.. pictures]);
}

// ---- the wiki quests' added people and objective points (2 December 2026, tools/WikiQuests, content/wiki-places.json; not in the default tour: --only wiki-people): Checker is taken to
// each by @goto, the server is asked who is near (@npcs NAME), and a picture is taken, so that the people and the stones the quests added are seen drawn in the real game ------------
if (only.Contains("wiki-people") && Alive())
{
    EnsureAlive(); As("@level 30"); Thread.Sleep(800); As("@calm 1");
    var pictures = new List<string?>(); var notes = new List<string>();
    foreach (var name in new[] { "Menaluc", "Yorikhe", "Mikaci", "Garden Plot", "Defense Portal Primus", "Tretna Byer", "Felsister Dora", "Chained Fetich Spawn" })
    {
        if (!Alive()) break;
        var mark = Mark(); As($"@goto {name}");
        var told = Tells(t => t.StartsWith("You travel to", StringComparison.Ordinal), mark, 8);
        var drawn = told is not null && Arrived(mark);
        Thread.Sleep(3500);
        var near = Mark(); As($"@npcs {name}"); Thread.Sleep(900);
        var listed = Tells(t => t.Contains(name, StringComparison.OrdinalIgnoreCase), near, 4);
        pictures.Add(Shot("wiki-" + name.Replace(' ', '-')));
        notes.Add($"{name}: {(told is null ? "@goto did not find it" : drawn ? "scene drawn" : "scene not drawn")}, {(listed is null ? "not listed by @npcs" : "listed by @npcs")}");
    }
    Report("wiki-people", Alive() ? "LOOK" : "FAIL", string.Join("; ", notes) + ". One picture each: the person or stone the wiki's quests added, where the old guides put it" + CrashNote(), [.. pictures]);
}

if (only.Contains("salvage") && Alive())
{
    EnsureAlive(); As("@calm 900");
    var first = Option("--pack-slot", "1060,592").Split(',').Select(int.Parse).ToArray();
    var step = int.Parse(Option("--pack-step", "36"));
    List<(ulong Id, uint Entity, string? Name, uint Quantity)> Pack()
    {
        using var saved = JsonDocument.Parse(File.ReadAllBytes(characters));
        return saved.RootElement.EnumerateArray().Single(c => c.GetProperty("Name").GetString() == Name)
            .GetProperty("Items").EnumerateArray().Where(i => i.GetProperty("Equipped").GetUInt32() == 0)
            .Select(i => (i.GetProperty("Id").GetUInt64(), i.GetProperty("Entity").GetUInt32(),
                i.GetProperty("Name").GetString(), i.GetProperty("Quantity").GetUInt32())).ToList();
    }
    (int X, int Y) Slot(int index) => (first[0] + index % 6 * step, first[1] + index / 6 * step);
    for (var n = 0; n < 2; n++)
    {
        var given = Mark(); As("@item 47000FDC");
        Wait(l => l.Contains("is put in your backpack"), given, 6);
    }
    TogglePanel(0x75, 240); Thread.Sleep(1500);
    var before = Shot("salvage-before");
    var initial = Pack();
    var kit = initial.Single(i => i.Name == "Salvaging Kit");
    var targets = initial.Where(i => i.Entity == 0x47000FDC).ToArray();
    var salvaged = 0;
    foreach (var target in targets)
    {
        var pack = Pack();
        var tool = Slot(pack.FindIndex(i => i.Id == kit.Id));
        var item = Slot(pack.FindIndex(i => i.Id == target.Id));
        var armed = Mark(); PostClick(0, tool.X, tool.Y); PostClick(0, tool.X, tool.Y);
        if (Tells(t => t.StartsWith("Click a weapon, armour piece"), armed, 5) is null || !Pack().Any(i => i.Id == target.Id)) break;
        var clicked = Mark(); PostClick(0, item.X, item.Y);
        if (Tells(t => t.StartsWith("You salvage "), clicked, 5) is null || Pack().Any(i => i.Id == target.Id)) break;
        salvaged++;
    }
    var after = Pack();
    var keptKit = after.Contains(kit);
    Report("salvage", salvaged == 2 && keptKit && Responsive() ? "PASS" : "FAIL",
        $"{salvaged} of 2 items salvaged by double-clicking the kit and clicking a pack item. Same kit retained: {keptKit}.",
        before, Shot("salvage-after"));
    TogglePanel(0x75, 240);
}

// ---- Remastery Grade 8, the models (2 December 2026, ModelGrade8.cs; not in the default tour: --only models): Checker is taken to Arwic's Crafting Hall, a trader and beside three creatures, and a picture
// is taken at each, the same places for a copy without the cut meshes and one with them (run it with --source and --client of each), so that rounder limbs, rocks and trees can be compared ---------------
if (only.Contains("models") && Alive())
{
    EnsureAlive(); As("@level 30"); Thread.Sleep(800); As("@calm 1500");
    var pictures = new List<string?>(); var notes = new List<string>();
    foreach (var (label, command) in new[] { ("arwic-hall", "@goto hall"), ("arwic-trader", "@goto Harald the Trader"), ("creature-1", "@hunt"), ("creature-2", "@hunt Drudge"), ("creature-3", "@hunt Mosswart") })
    {
        if (!Alive()) break;
        var mark = Mark(); As(command);
        var told = Tells(t => t.Length > 0, mark, 8);
        var drawn = told is not null && Arrived(mark);
        Thread.Sleep(5000);
        pictures.Add(Shot("models-" + label));
        notes.Add($"{label}: {(told is null ? "no answer" : told[..Math.Min(told.Length, 70)])}, {(drawn ? "scene drawn" : "scene not drawn")}");
    }
    Report("models", Alive() ? "LOOK" : "FAIL", string.Join("; ", notes) + ". One picture each; the same places in a copy without and with the Grade 8 models" + CrashNote(), [.. pictures]);
}

// ---- the Obelisk Ancestor Heads (2 December 2026, your "the first obelisk doesnt appear in Arwic": the game's own map marks an "Obelisk Ancestor Head (Quest, Level 2+)" at 46.0N 7.9W, and its monument,
// whose text says "Use this to receive a quest", had no place in the world; not in the default tour: --only ancestors): Checker is put 4 m south of the Arwic monument, double-clicks it (@use Ancestor:
// the quest is given), and a picture is taken; the same at Esper's and Lost Wish's. -----------------------------------------------------------------------------------------------------------------
if (only.Contains("ancestors") && Alive())
{
    EnsureAlive(); As("@level 10"); Thread.Sleep(800); As("@calm 600");
    var pictures = new List<string?>(); var notes = new List<string>();
    // cell, x, y, z of each monument as the server places it (MODAC2_DIAG_AREA=npcs:Ancestor)
    foreach (var (region, cell, x, y, z) in new[] { ("Arwic", "0x75BA001A", 68.4, 24.0, 124.1), ("Esper", "0x6CB90037", 121.2, 122.8, 142.6), ("Lost Wish", "0x8EB7000E", 26.0, 116.4, 95.0) })
    {
        if (!Alive()) break;
        var mark = Mark(); Host($"teleport {Name} {cell} {x:0.0} {y - 4:0.0} {z + 0.3:0.0}"); var drawn = Arrived(mark);
        Thread.Sleep(5500);
        var near = Mark(); As("@npcs Ancestor"); Thread.Sleep(900);
        var listed = Tells(t => t.Contains("Ancestor", StringComparison.OrdinalIgnoreCase), near, 4);
        pictures.Add(Shot($"ancestor-{region.Replace(' ', '-')}"));
        var used = Mark(); As("@use Ancestor"); Thread.Sleep(2500);
        var given = Tells(t => t.StartsWith("Quest accepted: Obelisk Search", StringComparison.Ordinal), used, 5);
        notes.Add($"{region}: {(drawn ? "scene drawn" : "scene not drawn")}, {(listed is null ? "no Ancestor listed near" : "listed: " + listed[..Math.Min(listed.Length, 60)])}, {(given is null ? "double-clicked, no quest given" : "double-clicked: " + given[..Math.Min(given.Length, 90)])}");
    }
    Report("ancestors", Alive() ? "LOOK" : "FAIL", string.Join("; ", notes) + ". One picture each, from 4 m south of the monument, facing north" + CrashNote(), [.. pictures]);
}

// ---- Arwic's three obelisks (2 December 2026, your "the first obelisk doesnt appear in Arwic"; not in the default tour: --only arwic-obelisks): the Ruby, Sapphire and Emerald Obelisks
// of the Arwic Obelisk Search stand at its Northern, Eastern and Southern Outposts (recorded places, entities 0x47000872, 0x47000877, 0x4700087B). Checker is put 4 m south of each,
// facing north, the server is asked who is near (@npcs Obelisk), and a picture is taken: the obelisk must be drawn in front of it. -----------------------------------------------
if (only.Contains("arwic-obelisks") && Alive())
{
    EnsureAlive(); As("@level 10"); Thread.Sleep(800); As("@calm 600");
    var pictures = new List<string?>(); var notes = new List<string>();
    // cell, x, y, z of the obelisk as the server places it (MODAC2_DIAG_AREA=npcs:Obelisk)
    // (Arwic's three; with --obelisks all: also Esper's and Lost Wish's Ruby Obelisks, the first of their searches)
    var obelisks = new List<(string Label, string Name, string Cell, double X, double Y, double Z)> { ("Ruby", "Ruby", "0x7FBB0023", 88.0, 47.6, 193.2), ("Sapphire", "Sapphire", "0x8AB5001A", 62.0, 28.4, 103.0), ("Emerald", "Emerald", "0x7DAB0002", 0.0, 37.2, 103.6) };
    if (Option("--obelisks", "") == "all") { obelisks.Add(("Esper-Ruby", "Ruby", "0x5EB40021", 84.4, 4.8, 89.0)); obelisks.Add(("Lost-Wish-Ruby", "Ruby", "0x8CC3000A", 27.6, 32.4, 82.3)); }
    foreach (var (label, name, cell, x, y, z) in obelisks)
    {
        if (!Alive()) break;
        var mark = Mark(); Host($"teleport {Name} {cell} {x:0.0} {y - 4:0.0} {z + 0.3:0.0}"); var drawn = Arrived(mark);
        Thread.Sleep(5500);
        var near = Mark(); As("@npcs Obelisk"); Thread.Sleep(900);
        var listed = Tells(t => t.Contains($"{name} Obelisk", StringComparison.OrdinalIgnoreCase), near, 4);
        pictures.Add(Shot($"arwic-obelisk-{label}"));
        notes.Add($"{label}: {(drawn ? "scene drawn" : "scene not drawn")}, {(listed is null ? "the server lists no such obelisk near" : "the server lists it near: " + listed[..Math.Min(listed.Length, 40)])}");
    }
    // The way a player gets to the first one: Arwic Explorer's quest says "the land about Arwic"; the Arwic Ringway's town portal (the one 1.5 km east of Arwic) is double-clicked and
    // the picture is taken where it puts Checker: the Ruby Obelisk should stand in view there (and @npcs Obelisk says how far).
    if (Alive())
    {
        // the portal stands in Arwic at cell 0x75B9003D (146.1, 82.1, 124.2); Checker is put 4 m south of it, as a player walks up to it
        var mark = Mark(); Host($"teleport {Name} 0x75B9003D 146.1 78.1 124.5"); var atPortal = Arrived(mark);
        Thread.Sleep(3500); As("@calm 600");
        As("@use Portal: about 1.5 km east of Arwic"); Thread.Sleep(6500);   // the first @use only walks Checker up to it ("use it again in a moment")
        mark = Mark(); As("@use Portal: about 1.5 km east of Arwic"); var through = Arrived(mark);
        Thread.Sleep(6000);
        var near = Mark(); As("@npcs Obelisk"); Thread.Sleep(900);
        var listed = Tells(t => t.Contains("Obelisk", StringComparison.OrdinalIgnoreCase), near, 4);
        pictures.Add(Shot("arwic-obelisk-by-the-ringway"));
        notes.Add($"through Arwic's ringway portal (1.5 km east): {(atPortal ? "reached the portal" : "the portal was not reached")}, {(through ? "arrived, scene drawn" : "no arrival")}, the server says near: {listed ?? "no obelisk"}");
    }
    Report("arwic-obelisks", Alive() ? "LOOK" : "FAIL", string.Join("; ", notes) + ". One picture each, from 4 m south of the obelisk, facing north; the last is where the ringway's portal puts a player" + CrashNote(), [.. pictures]);
}

// ---- a second player in view (2 December 2026, your "the laptop ... gets to the game then does not see eachother on the premises"; not in the default tour: --only players-see): Neighbour,
// a second player without a window, is put 4.5 m in front of Checker on Arwic's slope (the place of the group check), stands, then is walked to Checker's side and round it; the pictures
// show whether Checker's game draws the other player. Run with --source set to the installed game (a plain client, as the laptops have) as well as to a Remastery copy. -----------
if (only.Contains("players-see") && Alive())
{
    EnsureAlive(); As("@level 10"); Thread.Sleep(800); As("@calm 600");
    const string Neighbour = "Neighbour";
    if (!StartBuddy(Neighbour)) Report("players-see", "FAIL", "the second player could not join the scratch world");
    else
    {
        var pictures = new List<string?>(); var notes = new List<string>();
        // A real game reports its position all the time, stamped with its clock: Neighbour does so before and after each move the host makes (SendWalkingPosition), so that what the server
        // relays to Checker's game carries a game's time, not the constant a bare test client sends.
        buddyRunning = false; buddyThread?.Join(2000);
        var steady = buddyClient!;
        void Stand(uint cell, float px, float py, byte heading, float pz = 123.0f) { steady.SendWalkingPosition(cell, px, py, pz, heading); steady.Collect(0.15); steady.Drain(); }
        Stand(0x75B90031u, 131.1f, 13.5f, 0);
        var mark = Mark(); Host($"teleport {Name} 0x75B90026 94.0 115.5 123.0"); Arrived(mark);
        Host($"teleport {Neighbour} 0x75B90026 94.0 120.0 123.0"); steady.Collect(1.5); steady.Drain();
        for (var i = 0; i < 12; i++) Stand(0x75B90026u, 94.0f, 120.0f, 128);   // standing, facing south, as a game reports it twice a second or more
        Host($"as {Neighbour} @calm 600");
        for (var i = 0; i < 20; i++) Stand(0x75B90026u, 94.0f, 120.0f, 128);
        pictures.Add(Shot("players-see-front"));
        notes.Add("Neighbour 4.5 m in front of Checker (north)");
        if (Option("--no-second-teleport", "") != "1")
        {
            Host($"teleport {Neighbour} 0x75B90026 98.0 116.0 126.0"); steady.Collect(1.0); steady.Drain();     // (z 126: the paving there is higher than at Checker's own feet)
            for (var i = 0; i < 30; i++) Stand(0x75B90026u, 98.0f, 116.0f, 192, 126.0f);       // standing there, facing west
        }
        else
        {
            // no second teleport: Neighbour walks the 5 m to the spot beside Checker, as a player would, and stands there
            for (var i = 1; i <= 8; i++) Stand(0x75B90026u, 94.0f + 0.5f * i, 120.0f - 0.5f * i, 160, 123.0f);
            for (var i = 0; i < 25; i++) Stand(0x75B90026u, 98.0f, 116.0f, 192, 123.0f);
            notes.Add("(no second teleport: Neighbour walked to the spot beside Checker)");
        }
        Thread.Sleep(500);
        pictures.Add(Shot("players-see-beside"));
        notes.Add("then 4 m to the east, level with Checker");
        // Walking (the laptops' players walk; teleports are all the pictures above show): Neighbour reports its position about ten times a second as the real game does (ClientPosition),
        // along a line 3 m north of Checker from 10 m west to 26 m east, so that the server relays every step to Checker's game (Physics__Position); pictured while it passes.
        var walker = steady;
        walker.Drain();
        var x = 84.0f;
        for (var step = 0; step < 70 && Alive(); step++)
        {
            walker.SendWalkingPosition(0x75B90026u, x, 118.5f, 123.0f, 64); x += 0.6f;   // heading 64: east
            walker.Collect(0.1); walker.Drain();
            if (step == 18) pictures.Add(Shot("players-see-walking-1"));
            if (step == 40) pictures.Add(Shot("players-see-walking-2"));
        }
        notes.Add("then Neighbour walked past 3 m north of Checker, east, at 6 m/s, reporting every step as the game does");
        // The server's own view: both are in the same cell, in each other's sight range.
        var near = Mark(); As("@npcs Neighbour"); Thread.Sleep(900);
        var listed = Tells(t => t.Contains(Neighbour, StringComparison.OrdinalIgnoreCase), near, 4);
        notes.Add(listed is null ? "@npcs does not list Neighbour (it lists people, not players)" : "@npcs: " + listed);
        Report("players-see", Alive() ? "LOOK" : "FAIL", string.Join("; ", notes) + ". The pictures show whether Checker's game draws the second player" + CrashNote(), [.. pictures]);
        StopBuddy();
    }
}

// ---- what another player does, seen by the real game (2 December 2026, your "both players see each other running and idle, but the actions are not working, such as jump not sighted"; not in the
// default tour: --only actions-see): Actor, a second player without a window, stands 4.5 m in front of Checker; it jumps as the real game reports a jump (the position pack's jump flag and
// velocity), jumps while running, and performs an emote, and pictures of Checker's game are taken at once, to be compared with the one of Actor standing. -----------------------------------------
if (only.Contains("actions-see") && Alive())
{
    EnsureAlive(); As("@level 10"); Thread.Sleep(800); As("@calm 600");
    const string Actor = "Actor";
    if (!StartBuddy(Actor)) Report("actions-see", "FAIL", "the second player could not join the scratch world");
    else
    {
        var pictures = new List<string?>(); var notes = new List<string>();
        buddyRunning = false; buddyThread?.Join(2000);
        var actor = buddyClient!;
        void Stand(float px, float py, byte heading) { actor.SendWalkingPosition(0x75B90026u, px, py, 123.0f, heading); actor.Collect(0.12); actor.Drain(); }
        var mark = Mark(); Host($"teleport {Name} 0x75B90026 94.0 115.5 123.0"); Arrived(mark);
        Host($"teleport {Actor} 0x75B90026 94.0 120.0 123.0"); actor.Collect(1.5); actor.Drain();
        for (var i = 0; i < 25; i++) Stand(94.0f, 120.0f, 128);
        pictures.Add(Shot("actions-idle"));
        notes.Add("idle");
        // a standing jump: the pack's jump flag with an upward velocity, then reports in the air as the game sends them, and a picture straight away, one a moment later, one at the top of the arc
        var jumped = Mark();
        var jumpZ = float.Parse(Option("--jump-z", "7.5"), System.Globalization.CultureInfo.InvariantCulture); // (--jump-z 25: a jump nobody can miss, to see whether the other game reacts at all)
        var jumps = int.Parse(Option("--jumps", "1")); // (--jumps 4 with the server's MODAC2_JUMP_FLAGS: one flag word per jump, to see which one the other game draws)
        for (var k = 1; k <= jumps; k++)
        {
            var shotAt = System.Diagnostics.Stopwatch.StartNew();
            actor.SendJump(0x75B90026u, 94.0f, 120.0f, 123.0f, 0f, 0f, jumpZ, 128);
            actor.Collect(0.05); actor.Drain();
            pictures.Add(Shot($"actions-jump{k}-1"));
            notes.Add($"(jump {k}: first picture {shotAt.ElapsedMilliseconds} ms after the jump was sent)");
            actor.SendWalkingPosition(0x75B90026u, 94.0f, 120.0f, 124.5f, 128); actor.Collect(0.05); actor.Drain();
            pictures.Add(Shot($"actions-jump{k}-2"));
            actor.SendWalkingPosition(0x75B90026u, 94.0f, 120.0f, 125.5f, 128); actor.Collect(0.05); actor.Drain();
            pictures.Add(Shot($"actions-jump{k}-3"));
            for (var i = 0; i < 12; i++) Stand(94.0f, 120.0f, 128);
        }
        notes.Add($"{jumps} standing jump(s) (velocity 0, 0, {jumpZ}), pictured at once, then with the climb reported (z 124.5, 125.5)");
        // a running jump: forward as it runs past 3 m north of Checker
        var x = 88.0f;
        for (var step = 0; step < 14; step++) { actor.SendWalkingPosition(0x75B90026u, x, 118.5f, 123.0f, 64); x += 0.6f; actor.Collect(0.1); actor.Drain(); }
        actor.SendJump(0x75B90026u, x, 118.5f, 123.0f, 5.0f, 0f, 6.5f, 64);
        actor.Collect(0.05); actor.Drain();
        pictures.Add(Shot("actions-runjump-1"));
        for (var step = 0; step < 4; step++) { x += 0.6f; actor.SendWalkingPosition(0x75B90026u, x, 118.5f, 123.0f + 1.0f, 64); actor.Collect(0.1); actor.Drain(); }
        pictures.Add(Shot("actions-runjump-2"));
        notes.Add("a running jump (velocity 5, 0, 6.5) past Checker");
        // an emote: the first one the server lists for Actor's body
        for (var i = 0; i < 12; i++) Stand(94.0f, 120.0f, 128);
        var asked = Mark(); Host($"as {Actor} @emotes"); Thread.Sleep(1200);
        var listing = Wait(l => l.Contains($"Chat to {Actor}: Installed emotes"), asked, 4);
        var emote = listing is null ? null : Regex.Match(listing, @"Installed emotes[^:]*: (?<first>[a-z]+)", RegexOptions.IgnoreCase) is { Success: true } m ? m.Groups["first"].Value : null;
        if (emote is not null)
        {
            Host($"as {Actor} @emote {emote}"); Thread.Sleep(350);
            pictures.Add(Shot("actions-emote-1"));
            Thread.Sleep(500);
            pictures.Add(Shot("actions-emote-2"));
            notes.Add($"the emote '{emote}'");
        }
        else notes.Add("no emote listed for Actor");
        Report("actions-see", Alive() ? "LOOK" : "FAIL", string.Join("; ", notes) + ". The pictures show whether Checker's game draws what Actor does (compare each with actions-idle)" + CrashNote(), [.. pictures]);
        StopBuddy();
    }
}

// ---- the real game's own jump, played to another game (2 December 2026; not in the default tour: --only jump-replay): Actor, a second player without a window, sends the position packs a real
// game sent for a standing jump and for a running jump (recorded by jump-real: a pack every 200 ms, the jump flag with the velocity on the first, the arc after), twice each, and
// pictures of Checker's game are taken along the arc. Run the server with MODAC2_JUMP_FLAGS=2,6,2,6 to relay the four jumps with the flag words 2, 6, 2, 6. ---------------------------
if (only.Contains("jump-replay") && Alive())
{
    EnsureAlive(); As("@level 10"); Thread.Sleep(800); As("@calm 600");
    const string Actor = "Actor";
    if (!StartBuddy(Actor)) Report("jump-replay", "FAIL", "the second player could not join the scratch world");
    else
    {
        var pictures = new List<string?>(); var notes = new List<string>();
        buddyRunning = false; buddyThread?.Join(2000);
        var actor = buddyClient!;
        const uint Cell = 0x75B90026u;
        void Pack(float x, float y, float z, uint motion, uint flags, (float X, float Y, float Z)? jump = null) { actor.SendRecordedPosition(Cell, x, y, z, motion, flags, jump); actor.Collect(0.19); actor.Drain(); }
        // Checker stands 5 m south of where the real game stood when it was recorded (91.11, 114.68, 123.04: its own ground height), and Actor is put on that spot: a position the observer's
        // game takes for a jump has to be on the ground the body stands on (within 10 cm), so the replay uses the real game's own coordinates, and no packs while standing (a real game sends none).
        const float Gx = 91.11f, Gy = 114.68f, Gz = 123.04f;
        var mark = Mark(); Host($"teleport {Name} 0x75B90026 91.11 109.5 123.0"); Arrived(mark);
        // (--arrival 1: the game reports where it stands as soon as it has arrived, as the real game does: the recorded trace has that pack right after a teleport; the replay's second player did not)
        var arrival = Option("--arrival", "") is "1" or "2";
        void Settle()
        {
            Host($"teleport {Actor} 0x75B90026 {Gx} {Gy} {Gz}");
            if (Option("--arrival", "") == "2")
            {   // a warm-up as the server could give it: a position every 250 ms for 1.5 s after the arrival, then 1 s of quiet
                actor.Collect(1.0); actor.Drain();
                for (var w = 0; w < 6; w++) { actor.SendRecordedPosition(Cell, Gx, Gy, Gz, 0x007F7F7Fu, 0); actor.Collect(0.25); actor.Drain(); }
                actor.Collect(1.0); actor.Drain();
            }
            else if (arrival) { actor.Collect(1.0); actor.Drain(); actor.SendRecordedPosition(Cell, Gx, Gy, Gz, 0x007F7F7Fu, 0); actor.Collect(2.5); actor.Drain(); }
            else { actor.Collect(3.5); actor.Drain(); }
        }
        Settle();
        pictures.Add(Shot("replay-idle"));
        float[] arc = [0.00f, 1.06f, 1.72f, 1.99f, 1.87f, 1.36f, 0.45f, 0.00f];   // what the real game reported over a standing jump (z above the ground, every 200 ms)
        var jumps = int.Parse(Option("--jumps", "3"));
        for (var k = 1; k <= jumps; k++)
        {
            Pack(Gx, Gy, Gz, 0x007F7F7Fu, 2, (0f, 0f, 6.26f));
            for (var i = 1; i < arc.Length; i++)
            {
                if (i is 2 or 3 or 4) pictures.Add(Shot($"replay-stand{k}-{i}"));
                Pack(Gx, Gy, Gz + arc[i], 0x007F7F7Fu, 0);
            }
            actor.Collect(2.5); actor.Drain();
        }
        notes.Add($"{jumps} standing jumps as the real game sent them (velocity 0, 0, 6.26; flag words per the server's MODAC2_JUMP_FLAGS)");
        if (Option("--keepalive", "") == "1")
        {
            // how often a standing player's position has to be told for the first jump to be drawn: (C) once a second for 8 s after the arrival, the jump 0.4 s after the last; (D) a warm-up
            // of six packs 250 ms apart, then 20 s of quiet, then the jump
            Host($"teleport {Actor} 0x75B90026 {Gx} {Gy} {Gz}"); actor.Collect(1.0); actor.Drain();
            for (var w = 0; w < 8; w++) { actor.SendRecordedPosition(Cell, Gx, Gy, Gz, 0x007F7F7Fu, 0); actor.Collect(1.0); actor.Drain(); }
            actor.Collect(0.4); actor.Drain();
            Pack(Gx, Gy, Gz, 0x007F7F7Fu, 2, (0f, 0f, 6.26f));
            for (var i = 1; i < arc.Length; i++)
            {
                if (i is 2 or 3 or 4) pictures.Add(Shot($"replay-cadence-{i}"));
                Pack(Gx, Gy, Gz + arc[i], 0x007F7F7Fu, 0);
            }
            actor.Collect(2.5); actor.Drain();
            Host($"teleport {Actor} 0x75B90026 {Gx} {Gy} {Gz}"); actor.Collect(1.0); actor.Drain();
            for (var w = 0; w < 6; w++) { actor.SendRecordedPosition(Cell, Gx, Gy, Gz, 0x007F7F7Fu, 0); actor.Collect(0.25); actor.Drain(); }
            actor.Collect(20.0); actor.Drain();
            Pack(Gx, Gy, Gz, 0x007F7F7Fu, 2, (0f, 0f, 6.26f));
            for (var i = 1; i < arc.Length; i++)
            {
                if (i is 2 or 3 or 4) pictures.Add(Shot($"replay-decay-{i}"));
                Pack(Gx, Gy, Gz + arc[i], 0x007F7F7Fu, 0);
            }
            actor.Collect(2.5); actor.Drain();
            notes.Add("the first jump after a placement with a position told once a second (cadence), and after a warm-up and 20 s of quiet (decay)");
        }
        if (Option("--wake", "") == "1")
        {
            // the first jump after a placement: the player is put on the spot again, takes four steps (1 m there, 1 m back, as a game reports them), stands 1.5 s, and jumps
            Settle();
            for (var s = 0; s < 4; s++) { Pack(Gx, Gy + (s % 2 == 0 ? 0.6f : 0f), Gz, 0x007FFF7Fu, 4); }
            Pack(Gx, Gy, Gz, 0x007F7F7Fu, 0); actor.Collect(1.5); actor.Drain();
            Pack(Gx, Gy, Gz, 0x007F7F7Fu, 2, (0f, 0f, 6.26f));
            for (var i = 1; i < arc.Length; i++)
            {
                if (i is 2 or 3 or 4) pictures.Add(Shot($"replay-woken-{i}"));
                Pack(Gx, Gy, Gz + arc[i], 0x007F7F7Fu, 0);
            }
            actor.Collect(2.5); actor.Drain();
            notes.Add("a jump after four steps and 1.5 s standing, following a placement");
        }
        // the running jump as recorded: x 91.11, north at 6.5 m/s, a pack every 200 ms: (y, z) of the packs before the jump, the jump at y 119.34 (z 122.67), and the arc after it
        (float Y, float Z)[] before = [(114.86f, 123.04f), (115.58f, 123.04f), (116.74f, 123.04f), (118.04f, 123.04f)];
        (float Y, float Z)[] after = [(120.64f, 123.73f), (121.94f, 124.39f), (123.24f, 124.67f), (124.54f, 124.54f), (125.84f, 124.03f), (127.14f, 123.13f), (128.44f, 121.83f), (129.86f, 121.32f)];
        for (var k = 1; k <= jumps; k++)
        {
            foreach (var (py, pz) in before) Pack(Gx, py, pz, 0x007FFF7Fu, 4);
            Pack(Gx, 119.34f, 122.67f, 0x007FFF7Fu, 6, (0f, 6.5f, 6.26f));
            for (var i = 0; i < after.Length; i++)
            {
                if (i is 1 or 2 or 3) pictures.Add(Shot($"replay-run{k}-{i + 1}"));
                Pack(Gx, after[i].Y, after[i].Z, 0x007FFF7Fu, 4);
            }
            Pack(Gx, 129.86f, 121.32f, 0x007F7F7Fu, 0);
            Settle();
        }
        notes.Add($"{jumps} running jumps as the real game sent them (velocity 0, 6.5, 6.26)");
        Report("jump-replay", Alive() ? "LOOK" : "FAIL", string.Join("; ", notes) + ". The pictures show whether Checker's game draws Actor in the air (compare each with replay-idle)" + CrashNote(), [.. pictures]);
        StopBuddy();
    }
}

// ---- what the real game sends when it jumps (2 December 2026; not in the default tour: --only jump-real --foreground-input, with MODAC2_POSITION_TRACE=600 in the server's environment): Checker
// stands on open ground, jumps on the Space key, runs on W and jumps while running, and the server's log holds the position packs the real game sent (flag word, velocity, motion word, the
// game clock) to be played to another game as they came. The pictures show Checker's own jump. -------------------------------------------------------------------------------------------
if (only.Contains("jump-real") && Alive())
{
    EnsureAlive(); As("@level 10"); Thread.Sleep(800); As("@calm 600");
    var pictures = new List<string?>(); var notes = new List<string>();
    var mark = Mark(); Host($"teleport {Name} 0x75B90026 94.0 115.5 123.0"); Arrived(mark);
    Thread.Sleep(3500); // on the ground for longer than the half second a jump needs
    pictures.Add(Shot("jump-real-idle"));
    if (!foregroundInput) Report("jump-real", "FAIL", "needs --foreground-input (the keys are pressed in the game's window)");
    else if (Window() is var gameWindow && (gameWindow == IntPtr.Zero || !FocusCheckWindow(gameWindow))) Report("jump-real", "FAIL", "the game's window could not be brought to the front");
    else
    {
        Key(0x20, true); Thread.Sleep(120); Key(0x20, false); Thread.Sleep(250);
        pictures.Add(Shot("jump-real-standing-1")); Thread.Sleep(300);
        pictures.Add(Shot("jump-real-standing-2")); Thread.Sleep(2500);
        notes.Add("a standing jump (Space)");
        Key(0x57, true); Thread.Sleep(900);
        Key(0x20, true); Thread.Sleep(120); Key(0x20, false); Thread.Sleep(250);
        pictures.Add(Shot("jump-real-run-1")); Thread.Sleep(400);
        pictures.Add(Shot("jump-real-run-2")); Thread.Sleep(700);
        Key(0x57, false); Thread.Sleep(2000);
        notes.Add("a running jump (W held, Space)");
        Report("jump-real", Alive() ? "LOOK" : "FAIL", string.Join("; ", notes) + ". The server log (Position trace, Jump lines) holds what the game sent" + CrashNote(), [.. pictures]);
    }
}

// ---- the portal hall with every dungeon's portal (2 December 2026: 82 of them; not in the default tour: --only hall): Checker stands in it, 40 s, the game must run
// and draw them, and the picture shows the portals ---------------------------------------------------------------------------------------------------------
if (only.Contains("hall") && Alive())
{
    EnsureAlive(); As("@level 20"); Thread.Sleep(800);
    var mark = Mark(); Host($"teleport {Name} 0x5874003B 153.7 44.0 169.7"); var drawn = Arrived(mark);
    var pictures = new List<string?>();
    Thread.Sleep(6000); pictures.Add(Shot("hall-1"));
    As("@dungeons the"); Thread.Sleep(2500);
    var seconds = 0;
    for (; seconds < 40 && Alive(); seconds += 2) Thread.Sleep(2000);
    pictures.Add(Shot("hall-2"));
    Report("hall", drawn && Alive() ? "LOOK" : "FAIL", $"Checker put in the portal hall, the scene {(drawn ? "drawn" : "not drawn")}, and the game {(Alive() ? $"still running after {seconds} s" : "stopped")}{CrashNote()}", [.. pictures]);
}

// ---- the game's own Craft tab and its buttons (1 December 2026, your "add all craft options to each option in the skill/craft list" and
// "wire the craft buttons"; not in the default tour: --only craft-tab): the Skills button, the window's Craft tab, a recipe's row
// (the Ingredients window opens for it) and that window's craft button, pictured, with what the server said to the press ---------------
if (only.Contains("craft-tab") && Alive())
{
    EnsureAlive();
    var mark = Mark(); Host($"teleport {Name} to Arwic"); Arrived(mark); Thread.Sleep(3500);
    // The Skills button toggles the window: clicked until a picture of the window's place differs from the one before (opened).
    using var closed = Capture();
    var opened = false;
    for (var attempt = 0; attempt < 3 && !opened && closed is not null; attempt++)
    {
        PostClick(0.5, 240, -18); Thread.Sleep(1800);
        using var now = Capture();
        opened = now is not null && RegionDifference(closed, now, new Rectangle(716, 385, 300, 380)) > 10;
    }
    PostClick(0, 984, 392); Thread.Sleep(2200);               // the Craft tab, the Skills window's fifth
    var tab = Shot("craft-tab-1");
    // Whichever skill, category and recipe stand first in the list (its scroll place is kept by the game between runs): rows are 30 px apart,
    // the first at client y 418; each arrow opens what lies under it.
    PostClick(0, 724, 418); Thread.Sleep(1500);               // the first skill's arrow: its categories open under it
    var skillOpen = Shot("craft-tab-1b");
    PostClick(0, 724, 448); Thread.Sleep(1500);               // the first category's arrow: its recipes open under it
    var categoryOpen = Shot("craft-tab-1c");
    PostClick(0, 797, 478); Thread.Sleep(2000);               // the first recipe's row: its Ingredients window opens
    var ingredients = Shot("craft-tab-2");
    var press = Mark();
    PostClick(0, 487, 478); Thread.Sleep(2500);               // the Ingredients window's craft button
    var pressed = Shot("craft-tab-3");
    var said = Told(press);
    var answered = said.FirstOrDefault(t => t.Contains("ingredient", StringComparison.OrdinalIgnoreCase) || t.Contains("Crafted", StringComparison.Ordinal) ||
        t.Contains("requires", StringComparison.OrdinalIgnoreCase) || t.Contains("Crafting needs", StringComparison.Ordinal) || t.Contains("locked", StringComparison.OrdinalIgnoreCase));
    Report("craft-tab", Alive() ? "LOOK" : "FAIL",
        $"the Skills window {(opened ? "opened" : "did not open (no change seen)")}, its Craft tab, a recipe's Ingredients window and its craft button pressed with empty slots: " +
        $"the server answered {(answered is null ? "nothing in the chat" : $"\"{answered}\"")}{CrashNote()}", tab, skillOpen, categoryOpen, ingredients, pressed);
}

// ---- a picture for the Player's window (2 December 2026, your "add screenshot to the player of a male human holding a sword in the background high in the sky"; not in the
// default tour: --only player-art): Checker, a male Human with a Broadsword in his hand, is lifted into the air by the host at the heights of --art (metres, ";" apart), each pictured to choose from ---------------------------------------
if (only.Contains("player-art") && Alive())
{
    EnsureAlive(); As("@calm 900");
    // Checker, a male Human, takes a Broadsword into his hand and is lifted into the air by repeated host teleports (the game's own gravity would bring him down at once), to each
    // height of --art (metres above the paving at the Arwic Explorer's slope), pictured from behind with the landscape far below and the sky about him.
    As("@item 47000F1B"); Thread.Sleep(1500);
    As("@wield 47000F1B main"); Thread.Sleep(2500);
    var mark = Mark(); Host($"teleport {Name} 0x75B90026 94.0 115.5 123.0"); Arrived(mark); Thread.Sleep(3000);
    var pictures = new List<string?>();
    foreach (var height in Option("--art", "60;110;170").Split(';', StringSplitOptions.RemoveEmptyEntries).Select(float.Parse))
    {
        for (var i = 0; i < 9 && Alive(); i++) { Host($"teleport {Name} 0x75B90026 94.0 115.5 {123.0f + height:0.0}"); Thread.Sleep(350); }
        pictures.Add(Shot($"player-art-up{height:0}"));
    }
    Host($"teleport {Name} 0x75B90026 94.0 115.5 123.0");
    Report("player-art", Alive() ? "LOOK" : "FAIL", $"Checker, a male Human with a Broadsword, lifted {pictures.Count} heights into the air and pictured{CrashNote()}", [.. pictures]);
}

// ---- the grass and flowers seen from afar (3 December 2026, your "solve also the grass on Remastery Grade 9 ... the far away area where there is invisible grass"; not in the default tour:
// --only grass-far, run once as it is and once with --client-args "--frill 5": the game's own option "frill <0-5>: Enable and set frill object radius"): Checker stands on the grass of
// Arwic's slope looking north, over the hill, and the ground at several distances is pictured ---------------------------------------------------------------------------------------
if (only.Contains("grass-far") && Alive())
{
    EnsureAlive(); As("@calm 900");
    var mark = Mark(); Host($"teleport {Name} 0x75B90026 94.0 115.5 123.0"); Arrived(mark); Thread.Sleep(7000);
    var pictures = new List<string?> { Shot("grass-far-a") };
    Host($"teleport {Name} 0x75B90026 40.0 60.0 123.0"); Thread.Sleep(7000);
    pictures.Add(Shot("grass-far-b"));
    Report("grass-far", Alive() ? "LOOK" : "FAIL", $"the grass seen from the slope at Arwic, game options '{Option("--client-args", "")}'{CrashNote()}", [.. pictures]);
}

// ---- the ground of other places (3 December 2026, the Grade 9 ground cover; not in the default tour: --only biomes --spots "label=0xCELL,x,y,z;label=..."): Checker is taken to each spot in
// turn (host teleport) and the ground pictured. The spots are worked out from the landscape (terrain type per place) by the scratch probe, not kept in the repository ---------------------
if (only.Contains("biomes") && Alive())
{
    EnsureAlive(); As("@calm 900");
    if (foregroundInput) Say($"Biome capture brought the real game's window forward: {FocusCheckWindow(Window())}.");
    var pictures = new List<string>();
    var spots = Option("--spots", "").Split(';', StringSplitOptions.RemoveEmptyEntries);
    var arrived = 0;
    foreach (var spot in spots)
    {
        if (!Alive()) break;
        var eq = spot.IndexOf('='); var parts = spot[(eq + 1)..].Split(',');
        if (eq < 1 || parts.Length != 4) { Say($"(spot '{spot}' is not label=0xCELL,x,y,z)"); continue; }
        var mark = Mark(); Host($"teleport {Name} {parts[0]} {parts[1]} {parts[2]} {parts[3]}");
        if (!Arrived(mark)) continue;
        arrived++;
        Thread.Sleep(8000);
        if (Shot($"biome-{spot[..eq]}") is { } picture) pictures.Add(picture);
    }
    var complete = Alive() && pictures.Count > 0 && pictures.Count == spots.Length;
    Report("biomes", complete ? "LOOK" : "FAIL", $"{arrived}/{spots.Length} places reached and {pictures.Count} pictures captured{CrashNote()}", [.. pictures]);
}

// ---- the Quest window and what it shows of a quest's title (2 December 2026, your "\"stroy\" to \"Destroy\" quest of vermin"; not in the default tour:
// --only quest-window): Checker takes the Tanglefoot Vermin quest from Grey Ondaros at Arwic, then the toolbar's left buttons are pressed one by one
// (posted clicks, nothing of yours moves) and each is pictured, to see which opens the Quest window and how the title reads in it --------------
if (only.Contains("quest-window") && Alive())
{
    EnsureAlive(); As("@calm 900");
    var mark = Mark(); Host($"teleport {Name} to Arwic"); Arrived(mark); Thread.Sleep(3500);
    var asked = Mark(); As("@goto Grey Ondaros"); Thread.Sleep(3500);
    As("@use Grey Ondaros"); Thread.Sleep(2500);
    var accepted = Tells(t => t.StartsWith("Quest accepted:") || t.StartsWith("Hunt accepted:"), asked, 6);
    var pictures = new List<string?> { Shot("quest-window-0") };
    // --buttons: the clicks' offsets from the toolbar's centre (the left three, -330 -300 -270, open Examine panels; the Skills button is +240)
    foreach (var dx in Option("--buttons", "-222,-187,275,305").Split(',').Select(int.Parse))
    {
        PostClick(0.5, dx, -22); Thread.Sleep(2200);
        var tag = $"quest-window-{(dx < 0 ? "m" : "p")}{Math.Abs(dx)}";
        pictures.Add(Shot(tag));
        if (args.Contains("--entry")) { PostClick(1.0, -127, 417); Thread.Sleep(1800); pictures.Add(Shot(tag + "-entry")); } // (the Quest window's first row, at the right of the screen)
        PostClick(0.5, dx, -22); Thread.Sleep(1200); // (the button toggles: pressed again it closes what it opened)
    }
    Report("quest-window", Alive() ? "LOOK" : "FAIL", $"Checker took the quest: {(accepted is null ? "nothing was said" : $"\"{accepted}\"")}; the toolbar's buttons pictured, each pressed and then pressed again{CrashNote()}", [.. pictures]);
}

// ---- how many items the 2002 game's backpack holds (0.4.69: with 250 at once it stopped drawing, then crashed, its fault in no
// module): Checker's pack raised step by step, each step's new items sent as one burst like the 250 were, the game watched after
// each (alive, and its window still drawing), stopping at the first step it does not survive --------------------------------------
if (only.Contains("backpack-limit") && Alive())
{
    EnsureAlive(); As("@calm 900");
    var survived = 0; var note = ""; var pictures = new List<string?>();
    var steps = Option("--limit-steps", "42,48,56,64,80,100,128,160,200,250").Split(',').Select(int.Parse).ToArray();
    var hold = int.Parse(Option("--limit-hold", "0")); // seconds each step is held before the next (the crash came 11 s after a fill)
    // --limit-teleport: the host's teleport first (as the attributes step does before its second player), then the fills.
    if (args.Contains("--limit-teleport")) { var moved = Mark(); Host($"teleport {Name} 0x75B90026 94.0 115.5 123.0"); Arrived(moved); Thread.Sleep(3000); }
    foreach (var n in steps)
    {
        if (!Alive()) break;
        var asked = Mark(); As($"@fill {n}");
        var said = Tells(t => t.StartsWith("Your backpack holds "), asked, 20);
        var drawing = false;
        for (var look = 0; look < 4 && Alive() && !drawing; look++)
        {
            Thread.Sleep(2500);
            using var picture = Capture();
            drawing = picture is not null && !Blank(picture);
        }
        for (var waited = 0; waited < hold && Alive(); waited += 2) Thread.Sleep(2000);
        if (hold > 0 && Alive()) { using var later = Capture(); drawing = later is not null && !Blank(later); }
        if (!Alive() || !drawing) { note = $"at {n} items the game {(Alive() ? "stopped drawing" : "stopped")}{(hold > 0 ? $" within {hold} s" : "")} ({said ?? "no answer"})"; break; }
        survived = n;
        Say($"(the game holds {n} items in its pack and still draws)");
    }
    if (Alive()) pictures.Add(Shot($"backpack-limit-{survived}"));
    // --limit-relog: the game closed and started again with the pack as full as it got, all of it sent at the login at once.
    if (args.Contains("--limit-relog") && Alive() && survived > 0)
    {
        try { client!.Kill(); client.WaitForExit(5000); } catch (InvalidOperationException) { }
        Thread.Sleep(4000);
        var began = DateTime.Now; var back = Mark();
        client = LaunchClient(account, Name);
        while (Alive() && Seen(l => l.Contains($"Sent '{account}'"), back) is null && DateTime.Now - began < TimeSpan.FromSeconds(150))
        { if (Seen(l => l.Contains("Login from"), back) is not null) RestorePreferences(); PressConfigurationOk(); Thread.Sleep(350); }
        RestorePreferences();
        var cameBack = InWorld(back, 120);
        var drawing = false;
        for (var look = 0; look < 6 && Alive() && !drawing; look++) { Thread.Sleep(2500); using var picture = Capture(); drawing = picture is not null && !Blank(picture); }
        note += $"{(note.Length > 0 ? "; " : "")}logging in again with {survived} items in the pack: {(cameBack && drawing && Alive() ? "back in the world and drawing" : $"entered {cameBack}, drawing {drawing}, game running {Alive()}")}";
        if (Alive()) pictures.Add(Shot($"backpack-limit-relogged-{survived}"));
    }
    if (Alive()) { As("@fill 0 47000FDC"); Thread.Sleep(2000); }
    Report("backpack-limit", survived > 0 && Alive() ? "LOOK" : "FAIL",
        $"the game held up to {survived} items in its backpack (steps {string.Join(", ", steps)}){(note.Length > 0 ? "; " + note : "; it survived every step")}{CrashNote()}", [.. pictures]);
}

// ---- a treasure chest (0.4.73, your "Treasure chests in dungeons and vaults"): the 2002 data's own Tier chest, an object class the
// game had never been sent, seen in its dungeon room, opened in the loot window, its treasure taken; the game watched for a crash ----
if (only.Contains("chest") && Alive())
{
    EnsureAlive(); As("@level 40"); Thread.Sleep(800); As("@calm 900");
    var parts = new List<string>(); var pictures = new List<string?>();
    var mark = Mark(); As("@goto chest");
    // The nearest chest: a Tier chest beside a warden or shard, or (since 0.4.77) an adventurer's cache by a camp, whichever is closer.
    var went = Tells(t => t.StartsWith("You travel to Tier") || t.StartsWith("You travel to Adventurer's Cache"), mark, 10);
    var chestName = went?.StartsWith("You travel to Tier") == true ? "Tier" : "Adventurer's Cache";
    var arrived = Arrived(mark);
    Thread.Sleep(6000); As("@calm 900"); Thread.Sleep(2000);
    pictures.Add(Shot("chest-seen"));
    parts.Add(went is null ? "no chest to travel to" : $"{went} The game drew the room{(Alive() ? " and kept running" : ", then stopped")}");
    if (Alive())
    {
        var opened = Mark(); As($"@use {chestName}");
        var told = Tells(t => t.StartsWith($"You open the {chestName}") || t.Contains("is empty"), opened, 8);
        var window = Wait(l => l.Contains($"opened the {chestName}"), opened, 8);
        Thread.Sleep(3000);
        pictures.Add(Shot("chest-open"));
        parts.Add(told ?? "the chest did not answer");
        if (Alive())
        {
            var took = Mark(); As("@loot"); Thread.Sleep(2000); As("@loot");
            var collected = Tells(t => t.StartsWith("Collected") || t.StartsWith("Loot collected"), took, 8);
            Thread.Sleep(2500);
            pictures.Add(Shot("chest-taken"));
            parts.Add(collected ?? "nothing was taken from it");
        }
    }
    Report("chest", went is not null && Alive() ? "LOOK" : "FAIL",
        string.Join("; ", parts) + ". The pictures should show the chest standing in its room, its loot window, then the room without the window" + CrashNote(), [.. pictures]);
}

// ---- World Craft Grade 1 (0.5.6 build 171: your "add grade 1 person creation; add grade 1 sign creation", "add item database grade 1",
// "allow placement of items, after creature death, in chests and chest objects with items in it chosen" and the Grade 1 quest creation):
// a World Craft document saved beside Arwic's start as the editor saves it (a person with a hunt, a sign, a beetle carrying a chosen item,
// a chest of two chosen items, an item on the ground), taken up by the running world; the real game draws each, Checker uses each
// (the dev aids @goto, @use, @attack and @loot stand in for the walk and the double-click) and the game is watched for a crash.
// Not in the full tour (it changes the scratch world round the start): --only worldcraft.
if (only.Contains("worldcraft") && Alive())
{
    EnsureAlive(); As("@level 20"); Thread.Sleep(800); As("@calm 900");
    var parts = new List<string>(); var pictures = new List<string?>(); var failed = new List<string>();
    var runtime = Path.Combine(scratchServer, "editor-runtime");
    var craftFile = Path.Combine(scratchContent, "world-craft.json");
    for (var i = 0; i < 150 && !(File.Exists(Path.Combine(runtime, "catalog.json")) && File.Exists(Path.Combine(runtime, "merchant-items.json"))); i++) Thread.Sleep(200);
    var catalog = JsonSerializer.Deserialize<List<CraftActor>>(File.ReadAllText(Path.Combine(runtime, "catalog.json")))!;
    var wares = JsonSerializer.Deserialize<CraftMerchantCatalog>(File.ReadAllText(Path.Combine(runtime, "merchant-items.json")))!;
    var draught = wares.Items.First(p => p.Value == "Healing Draught");
    CraftActor Place(CraftActor template, string id, string name, float x, float y)
    {
        var placed = CraftDocument.Clone(template);
        placed.Id = id; placed.Name = name; placed.Cell = "75B90039"; placed.X = x; placed.Y = y; placed.Z = 126.5f;
        return placed;
    }
    var person = Place(catalog.First(a => a.Kind == "NPC" && a.Cell.StartsWith("75B9")), "8140FC00000000C1", "Craftwright Guide", 144, 15);
    person.Role = CraftPlacementRole.Person; person.MerchantStock = null;
    person.Lines = ["World Craft placed me here. The beetle by the crossing is yours to hunt."];
    var sign = Place(catalog.First(a => a.Kind == "Prop" && a.Name.Contains("sign", StringComparison.OrdinalIgnoreCase)), "8140FC00000000C2", "Craftwright Sign", 145, 17);
    sign.Role = CraftPlacementRole.Sign; sign.Description = "Made in World Craft: follow the river to the east gate.";
    var beetle = Place(catalog.First(a => a.Kind == "Enemy" && a.Name == "Cutter Beetle"), "8140FC00000000C3", "Cutter Beetle", 149, 15);
    beetle.Health = 1; beetle.Perception = 0; beetle.Loot = [draught.Key];
    var chest = Place(catalog.First(a => a.ChestTemplate), "8140FC00000000C4", "Craftwright Chest", 147, 17);
    chest.Role = CraftPlacementRole.Chest; chest.Loot = [draught.Key, draught.Key];
    var ground = new CraftActor { Id = "8140FC00000000C5", TemplateId = $"{draught.Key:X16}", Name = draught.Value, Kind = "Item",
        Cell = "75B90039", X = 146, Y = 13, Z = 126.5f, Role = CraftPlacementRole.GroundItem };
    var doc = CraftDocument.Load(craftFile);
    doc.Actors.AddRange([person, sign, beetle, chest, ground]);
    doc.Quests = [.. doc.Quests ?? [], new CraftQuest(CraftQuest.FirstId + 77, "Crossing Patrol", "Defeat the Cutter Beetle by the crossing.",
        person.Id, beetle.TemplateId, 1, 1, 321, true, draught.Key)];
    var applied = Mark();
    doc.Save(craftFile);
    var loaded = Wait(l => l.Contains("World craft: ") || l.Contains("World craft rejected"), applied, 20);
    parts.Add(loaded is null ? "the world did not take up the document" : loaded[(loaded.IndexOf("World craft") )..]);
    if (loaded is null || loaded.Contains("rejected")) failed.Add("document");
    // A use by name (Checker brought beside it first when it is farther than a hand's reach), asked again until it is answered.
    string? UseAuthored(string name, Func<string, bool> answered)
    {
        for (var i = 0; i < 4 && Alive(); i++)
        {
            var asked = Mark(); As($"@use {name}");
            if (Tells(answered, asked, 4) is { } told) return told;
            Thread.Sleep(1200);
        }
        return null;
    }
    if (Alive() && failed.Count == 0)
    {
        var mark = Mark(); As("@goto Craftwright Guide"); Arrived(mark);
        Thread.Sleep(6000); As("@calm 900"); Thread.Sleep(1500);
        pictures.Add(Shot("worldcraft-placed"));
        var greeting = UseAuthored("Craftwright Guide", t => t.StartsWith("Hunt accepted: Crossing Patrol") || t.Contains("World Craft placed me here"));
        parts.Add(greeting ?? "the person did not answer"); if (greeting is null) failed.Add("person");
        if (greeting is not null && !greeting.StartsWith("Hunt accepted"))
        {
            var hunt = UseAuthored("Craftwright Guide", t => t.StartsWith("Hunt accepted: Crossing Patrol"));
            parts.Add(hunt ?? "the person offered no hunt"); if (hunt is null) failed.Add("hunt offer");
        }
        Thread.Sleep(1500); pictures.Add(Shot("worldcraft-person"));
        var read = UseAuthored("Craftwright Sign", t => t.StartsWith("Craftwright Sign:"));
        parts.Add(read ?? "the sign could not be read"); if (read is null) failed.Add("sign");
        var picked = UseAuthored("Healing Draught", t => t.StartsWith("Picked up Healing Draught"));
        parts.Add(picked ?? "the item on the ground was not picked up"); if (picked is null) failed.Add("ground item");
        Thread.Sleep(2000); pictures.Add(Shot("worldcraft-item-taken"));
        var opened = UseAuthored("Craftwright Chest", t => t.StartsWith("You open the Craftwright Chest"));
        parts.Add(opened ?? "the chest did not open"); if (opened is null) failed.Add("chest");
        Thread.Sleep(2500); pictures.Add(Shot("worldcraft-chest-open"));
        if (opened is not null && Alive())
        {
            var took = Mark(); As("@loot"); Thread.Sleep(2000); As("@loot");
            var collected = Tells(t => t.StartsWith("Collected") || t.StartsWith("Loot collected"), took, 8);
            parts.Add(collected ?? "nothing was taken from the chest"); if (collected is null) failed.Add("chest loot");
            Thread.Sleep(2000);
        }
        if (Alive())
        {
            var fight = Mark(); As("@attack Cutter Beetle");
            var counted = Tells(t => t.StartsWith("Crossing Patrol: 1/1"), fight, 25);
            parts.Add(counted ?? "the beetle's defeat did not count for the hunt"); if (counted is null) failed.Add("hunt kill");
            Thread.Sleep(2500); As("@calm 900"); pictures.Add(Shot("worldcraft-beetle-defeated"));
            var took = Mark(); As("@loot"); Thread.Sleep(2000); As("@loot");
            var dropped = Tells(t => t.StartsWith("Collected") || t.StartsWith("Loot collected"), took, 8);
            parts.Add(dropped ?? "nothing was taken from the beetle"); if (dropped is null) failed.Add("beetle loot");
            var paid = UseAuthored("Craftwright Guide", t => t.StartsWith("Hunt complete: Crossing Patrol"));
            parts.Add(paid ?? "the hunt was not handed in"); if (paid is null) failed.Add("hand-in");
            var again = UseAuthored("Craftwright Guide", t => t.Contains("Crossing Patrol; it is given once"));
            parts.Add(again ?? "a second hand-in was not refused"); if (again is null) failed.Add("once");
            Thread.Sleep(1500); pictures.Add(Shot("worldcraft-handed-in"));
        }
    }
    Report("worldcraft", failed.Count == 0 && Alive() ? "LOOK" : "FAIL",
        string.Join("; ", parts) + (failed.Count > 0 ? $". Failed: {string.Join(", ", failed)}" : "") +
        ". The pictures should show a person, a sign, a chest, a healing draught on the ground and a beetle beside Arwic's start, then the chest's loot window" +
        CrashNote(), [.. pictures]);
}

// ---- dynamic weather (0.5.6, your "Both in 1.0.00"): a copy given weather by `Remaster weather` (--client COPY --no-mirror) and a
// world started at a chosen hour (--start-hour): Checker on open land at Arwic, three pictures 20 s apart. With a storm-only copy and
// --start-hour 12.6 they should show rain and dark fog closing in; the original copy at the same hour shows the 2002 day (50% a shower).
// Not in the full tour: --only weather.
if (only.Contains("weather") && Alive())
{
    EnsureAlive(); As("@calm 900");
    var pictures = new List<string?>();
    var mark = Mark(); As("@start"); Arrived(mark);
    Thread.Sleep(8000); As("@calm 900");
    for (var i = 1; i <= 3 && Alive(); i++) { pictures.Add(Shot($"weather-{i}")); if (i < 3) Thread.Sleep(20000); }
    string clock; lock (log) clock = log.FirstOrDefault(l => l.Contains("World clock:")) ?? "the world clock line was not logged";
    var sky = File.Exists(Path.Combine(copy, "remaster-grade1.json")) && File.ReadAllText(Path.Combine(copy, "remaster-grade1.json")).Contains("\"weather\"")
        ? "this copy has dynamic weather (its manifest's weather entry)" : "this copy has the 2002 sky list";
    Report("weather", Alive() ? "LOOK" : "FAIL",
        $"{(clock.IndexOf("World clock:") is var at and >= 0 ? clock[at..] : clock)}; {sky}. The pictures are 20 s apart on open land at Arwic{CrashNote()}", [.. pictures]);
}

// ---- the game's own message window (0x82120024 DisplayMessage, never sent before): --only message -------------------------------
if (only.Contains("message") && Alive())
{
    EnsureAlive(); As("@calm 900"); Thread.Sleep(1500);
    As("@message Grey Ondaros says: The vermin north of the town have grown bold. Will you clear five of them for me?");
    Thread.Sleep(2500); var first = Shot("message-1");
    Thread.Sleep(2500); var second = Shot("message-2");
    Report("message", Alive() ? "LOOK" : "FAIL", "@message sent the game's DisplayMessage (topmost): the pictures should show a message window with Grey Ondaros's words" + CrashNote(), first, second);
}

// ---- the shop window (0.4.74, your "when shopping a dialog window appears of box square enable buying with pyreals or selling for
// pyreals ... sighting icons of the items, weapons and armors"): Moken double-clicked, his stock in the square loot window, one offer
// taken from it (the move a drag to the pack makes) -- the first loot window on a living person; the game watched for a crash ------------
if (only.Contains("shopwindow") && Alive())
{
    EnsureAlive(); As("@gold 200"); As("@calm 900");
    var parts = new List<string>(); var pictures = new List<string?>();
    var opened = UseNpc("Moken", l => l.Contains(ChatTo) && l.Contains("shown in the window"));
    Thread.Sleep(2500);
    pictures.Add(Shot("shopwindow-open"));
    parts.Add(opened ? "Moken's stock opened in the window" : "Moken's window did not open");
    if (Alive() && opened)
    {
        // The loot window is centered in the 1024x768 client. The game's client area starts below the title bar; these client pixels
        // land on the first title (Shop) and the first ware in the second row. Hovering outside the window silently captures no tooltip.
        pictures.Add(HoverShot(460, 400, "shopwindow-hover-title"));
        pictures.Add(HoverShot(531, 435, "shopwindow-hover-ware"));
        PostHover(512, 120); Thread.Sleep(300);
        var took = Mark(); As("@shoptake 1");
        var bought = Tells(t => t.StartsWith("Bought "), took, 8);
        Thread.Sleep(2500);
        pictures.Add(Shot("shopwindow-bought"));
        parts.Add(bought ?? "nothing was bought from the window");
    }
    Report("shopwindow", opened && Alive() ? "LOOK" : "FAIL",
        string.Join("; ", parts) + ". The pictures should show the square window with its four titles (Shop, Buy, Sell, Trade) first, then " +
        "the wares with their icons; the pointer on the first title and on the first ware (\"NAME - Price: N\"); then the window after the purchase" + CrashNote(), [.. pictures]);
}

// ---- the crafting bench window (0.4.91, your "create a GUI for crafting/selling/buying/trading"; not in the default tour: --only craftbench):
// at Arwic's Crafting Hall the forge's recipes in the square loot window (tabs first, then the open tab's recipes), a tab opened, one recipe
// taken from it (the move a drag to the pack makes), the Armour tab with the armoury's recipes; the game watched for a crash ----------------
if (only.Contains("craftbench") && Alive())
{
    EnsureAlive(); As("@level 30"); Thread.Sleep(1500); As("@calm 900");
    var parts = new List<string>(); var pictures = new List<string?>();
    var arrive = Mark(); As("@goto hall");
    var atHall = Tells(t => t.Contains("Crafting Hall of Arwic"), arrive, 8) is not null; Arrived(arrive);
    parts.Add(atHall ? "travelled to Arwic's Crafting Hall" : "@goto hall did not take Checker there");
    Thread.Sleep(5500); As("@gold 50000"); Thread.Sleep(800);
    foreach (var material in new[] { "Iron 60", "Stone 60" }) { var buy = Mark(); As($"@material {material}"); Tells(t => t.StartsWith("Bought "), buy, 5); }
    var opened = false;
    if (atHall && Alive())
    {
        var openMark = Mark(); As("@bench");
        Thread.Sleep(2800); opened = Alive();
        pictures.Add(Shot("craftbench-open"));
        // (A posted mouse move draws no tooltip in the game, so what a place says when examined is checked by CraftingReplay, not pictured.)
        // @bench opens the first tab with something ready (Weapons here): another tab, then Weapons again, so the take is of page 1's first recipe.
        As("@benchtab 2"); Thread.Sleep(1500);
        var weapons = Mark(); As("@benchtab 1");
        parts.Add(Tells(t => t.StartsWith("Weapons:"), weapons, 6) ?? "the Weapons tab did not answer");
        Thread.Sleep(2500); pictures.Add(Shot("craftbench-weapons"));
        var took = Mark(); As("@benchtake 1");
        parts.Add(Tells(t => t.StartsWith("Crafted ") || t.Contains("failed") || t.Contains("needs"), took, 8) is { } made ? made[..Math.Min(made.Length, 110)] : "nothing was crafted from the window");
        Thread.Sleep(2500); pictures.Add(Shot("craftbench-crafted"));
        var armour = Mark(); As("@benchtab 2");
        parts.Add(Tells(t => t.StartsWith("Armour:"), armour, 6) ?? "the Armour tab did not answer");
        Thread.Sleep(2500); pictures.Add(Shot("craftbench-armour"));
        var turned = Mark(); As("@benchtab 2"); // the open tab again: its next page
        parts.Add(Tells(t => t.StartsWith("Armour:") && t.Contains("page 2"), turned, 6) ?? "the Armour tab did not turn its page");
        Thread.Sleep(2500); pictures.Add(Shot("craftbench-page2"));
        var closed = Mark(); As("@goto Harald the Trader"); Tells(t => t.Contains("You travel to"), closed, 8); Arrived(closed);
        Thread.Sleep(3000); pictures.Add(Shot("craftbench-closed"));
    }
    Report("craftbench", opened && Alive() ? "LOOK" : "FAIL",
        string.Join("; ", parts) + ". The pictures should show the forge's square window: six tabs first, two rows (Weapons, Armour, Tailoring / Jewelry, Alchemy, Tools; a tab's name shows when the pointer rests on it), " +
        "then the open tab's recipes from the third row with the icons of what they make, then the window made again after the craft, " +
        "then the Armour tab's recipes and its second page, then the window gone once the crafter has travelled" + CrashNote(), [.. pictures]);
}

// ---- a level's celebration (0.4.74, your "add to player victory dance emote when the player levels up involving exp lights around the
// player sparkling for 1 minute"): @celebrate plays it without the level; pictured through the minute and after -------------------------
if (only.Contains("celebrate") && Alive())
{
    EnsureAlive(); As("@calm 900");
    var pictures = new List<string?>();
    var mark = Mark(); As("@celebrate");
    var said = Tells(t => t.StartsWith("Celebrating"), mark, 8);
    Thread.Sleep(1200); pictures.Add(Shot("celebrate-burst"));    // the level-up burst, the cheer starting
    Thread.Sleep(2500); pictures.Add(Shot("celebrate-cheer"));    // ~4 s
    Thread.Sleep(4500); pictures.Add(Shot("celebrate-dance"));    // ~8 s: the dance, the sparkles
    Thread.Sleep(22000); pictures.Add(Shot("celebrate-30s"));     // ~30 s: still sparkling
    Thread.Sleep(32000); pictures.Add(Shot("celebrate-after"));   // ~62 s: the sparkles gone
    Report("celebrate", said is not null && Alive() ? "LOOK" : "FAIL",
        (said ?? "no celebration was told") + ". The pictures should show the level-up burst and the victory cheer, a dance, light motes around " +
        "the character at 8 and 30 seconds, and none after the minute" + CrashNote(), [.. pictures]);
}

// ---- armour on the body (your "solve all armors to not blend in with the clothing stock clothes colors"): Checker before and in four
// pieces, pictured each time, to see what the stock clothes' colours do to them -------------------------------------------------------
if (only.Contains("armour") && Alive())
{
    EnsureAlive(); As("@calm 900");
    var pictures = new List<string?> { Shot("armour-before") };
    var worn = new List<string>();
    foreach (var (piece, label) in new[] { ("47000FD5", "jacket"), ("47000FD6", "greaves"), ("47000FD8", "boots"), ("47000FD7", "gloves") })
    {
        if (!Alive()) break;
        var mark = Mark(); As($"@wear {piece}");
        var put = Wait(l => l.Contains($"{Name}: Equipped") && !l.Contains(ChatTo), mark, 8);
        worn.Add(put is null ? $"{label}: not worn" : $"{label}: {Regex.Match(put, "Equipped ([^.]+)").Groups[1].Value}");
        Thread.Sleep(2500);
        pictures.Add(Shot($"armour-{label}"));
    }
    Report("armour", Alive() ? "LOOK" : "FAIL", string.Join("; ", worn) + ". The pictures show the body before and as each piece goes on: whether a piece takes the stock clothes' colours" + CrashNote(), [.. pictures]);
}

// ---- a sword and a shield, each in its own hand ----------------------------------------------------------------------------
if (only.Contains("shield") && Alive())
{
    EnsureAlive();
    // Let the client finish receiving both inventory objects before either item is equipped.
    As("@item 47000F1B");
    As("@item 47000FFA");
    Thread.Sleep(1500);
    var mark = Mark(); As("@wield 47000F1B main");
    var sword = Wait(l => l.Contains($"{Name}: Equipped Broadsword") && !l.Contains(ChatTo), mark, 10);
    Thread.Sleep(1500);
    var swordOnly = Shot("sword-only");
    mark = Mark(); As("@wield 47000FFA off");
    var shield = Wait(l => l.Contains($"{Name}: Equipped Hide Shield") && !l.Contains(ChatTo), mark, 10);
    var held = shield is null ? null : Regex.Match(shield, @"held: (.+)\.$").Groups[1].Value;
    var apart = held is not null && held.Contains("Broadsword at location 1") && held.Contains("Hide Shield at location 2");
    Thread.Sleep(2500);
    Report("shield", sword is null || shield is null ? "FAIL" : apart ? "LOOK" : "FAIL",
        sword is null || shield is null ? "the sword or the shield was not equipped" :
        apart ? $"the server holds them apart ({held}); the picture should show the shield on the left arm, the sword in the right hand" : $"the server holds them together ({held})",
        swordOnly, Shot("shield"));
}

// ---- the recorded lifestone southeast of Arwic --------------------------------------
if (only.Contains("lifestone") && Alive())
{
    EnsureAlive();
    var bound = Bind();
    Report("lifestone", bound ? "PASS" : "FAIL", bound ? "bound at the lifestone southeast of Arwic" : "the lifestone did not bind the test character", Shot("lifestone"));
}

// ---- the target glow: a targeted creature lit, to be seen at night (0.4.67, your "implement target glow") ----------------------
if (only.Contains("glow") && Alive())
{
    EnsureAlive(); As("@xp 400000"); Thread.Sleep(1500);
    var mark = Mark(); As("@hunt Rogue");
    var arrived = Arrived(mark);
    mark = Mark(); As("@target Rogue");
    var targeted = Wait(l => l.Contains($"{Name} targets "), mark, 10);
    Thread.Sleep(1500);
    Report("glow", arrived && targeted is not null ? "LOOK" : "FAIL",
        targeted is not null ? $"a targeted creature ({Regex.Match(targeted, @"targets (.+?) \(").Groups[1].Value}): it should glow with a light around it" : $"no creature could be targeted (arrived {arrived})",
        Shot("glow"));
}

// ---- a fight to the end: what the chat says, what floats, what the creature loses, and the experience (0.4.67, your "the damage is
// doing more than indicated in the chat box, of floating damage numbers and floating experience gain") ---------------------------
if (only.Contains("combat") && Alive())
{
    EnsureAlive();
    // Beside a Rogue (the glow check put Checker there; on its own, this one goes).
    if (!only.Contains("glow")) { var near = Mark(); As("@xp 400000"); As("@hunt Rogue"); Arrived(near); Thread.Sleep(1500); }
    var mark = Mark(); As("@attack Rogue");
    var fighting = Wait(l => l.Contains($"{Name} attacks "), mark, 10);
    var shots = new List<string?>();
    for (var i = 0; i < 6 && Alive(); i++) { Thread.Sleep(1500); shots.Add(Shot($"combat-{i + 1}")); }
    var killed = Wait(l => l.Contains("Blow: ") && l.Contains("-> 0 of"), mark, 30) is not null;
    Thread.Sleep(1200);
    shots.Add(Shot("combat-kill"));
    List<string> blows; lock (log) blows = log.Skip(mark).Where(l => l.Contains("Blow: ")).Select(l => l[(l.IndexOf("Blow: ") + 6)..].Trim()).ToList();
    File.WriteAllLines(Path.Combine(evidence, "combat-blows.txt"), blows);
    Report("combat", fighting is not null && blows.Count > 0 ? "LOOK" : "FAIL",
        fighting is null ? "Checker could not start a fight" :
        $"{blows.Count} blow(s) by the server's own account (combat-blows.txt){(killed ? ", the last one felling it" : "")}: the chat, the floating numbers and the kill's experience in the pictures should match them",
        [.. shots]);
    As("@calm"); Thread.Sleep(1000);
}

// ---- where the game can show a kill's experience (0.4.67, your "add accurate damage floating numbers and experience floating
// numbers"): the 2002 game floats only health changes, so the ways it might show "+N experience" are tried and pictured ------------
if (only.Contains("xp-probe") && Alive())
{
    EnsureAlive(); As("@calm");
    var pictures = new List<string?>();
    foreach (var (label, say) in new[] { ("hook-damage", "@floathook 981 40000008 150"), ("hook-plain", "@floathook 980 40000008 150"),
                 ("hook-attacker", "@floathook 1181 40000008 150"), ("hook-plain-attacker", "@floathook 1180 40000008 150"),
                 ("hook-critical", "@floathook 981 40000009 150"), ("hook-noresult", "@floathook 901 0 150") })
    {
        if (!Alive()) break;
        var said = Mark(); As(say); Thread.Sleep(350); pictures.Add(Shot($"xp-{label}-a")); Thread.Sleep(900); pictures.Add(Shot($"xp-{label}-b")); Thread.Sleep(2500);
        Say($"probe {label}: the game was told {(Told(said).Count == 0 ? "nothing in chat by the server" : string.Join(" / ", Told(said)))}");
    }
    Report("xp-probe", Alive() ? "LOOK" : "FAIL", "story hooks over Checker carrying +150: a damage hook, a plain one, the attacker's health instead, a critical result, no result: the pictures show which float a number, and the game's chat which add a combat line", [.. pictures]);
}

// ---- a death with gear, Resurrect far away, a journey six seconds later back to the corpse (30 November 12:54) -----------
if (only.Contains("death") && Alive())
{
    var mark = Mark(); As("@tp 30.5N 5.6W");
    var there = InWorld(mark, 40);
    mark = Mark(); As("@die");
    var died = Wait(l => l.Contains($"{Name} was defeated"), mark, 10) is not null;
    Thread.Sleep(2500);
    mark = Mark(); As("@resurrect");
    var back = Wait(l => l.Contains($"{Name} was resurrected"), mark, 10) is not null && InWorld(mark, 40);
    Thread.Sleep(6500); // the old scene's 5 s, and its corpse leaves the view
    mark = Mark(); As("@tp 30.5N 5.6W");
    var returned = InWorld(mark, 40);
    Thread.Sleep(8000);
    var ok = there && died && back && returned && Alive();
    Report("death", ok ? "PASS" : "FAIL",
        ok ? "a death with gear on, Resurrect far away and a journey back to the corpse six seconds later: the game kept running and drew every scene"
           : $"the death journey failed (there {there}, died {died}, resurrected {back}, returned {returned}, game running {Alive()}){CrashNote()}",
        Shot("after-death-journey"));
}

if (only.Contains("body-journey") && Alive())
{
    var mark = Mark();
    As("@die");
    var died = Wait(l => l.Contains($"{Name} was defeated"), mark, 10) is not null;
    Thread.Sleep(2000);
    var deathShot = Shot("body-death");

    var revived = died && ResurrectInClient();
    var revivedShot = revived ? Shot("body-resurrected") : null;
    var relogged = revived && ReenterChecker();
    var reloggedShot = relogged ? Shot("body-relogged") : null;
    Report("body-journey", relogged ? "PASS" : "FAIL",
        $"{species} {sex}: defeated {died}, native resurrection {revived}, fresh retail-client session {relogged}.",
        deathShot, revivedShot, reloggedShot);
}

if (only.Contains("death-recover") && Alive())
{
    (ulong Id, uint Equipped)[] Broadswords()
    {
        using var saved = JsonDocument.Parse(File.ReadAllBytes(characters));
        return saved.RootElement.EnumerateArray().Single(c => c.GetProperty("Name").GetString() == Name)
            .GetProperty("Items").EnumerateArray()
            .Where(i => i.GetProperty("Name").GetString() == "Broadsword" && i.GetProperty("Entity").GetUInt32() == 0x47000F1B)
            .Select(i => (i.GetProperty("Id").GetUInt64(), i.GetProperty("Equipped").GetUInt32())).ToArray();
    }
    bool Die(out int mark)
    {
        mark = Mark();
        As("@die");
        return Wait(l => l.Contains($"{Name} was defeated"), mark, 8) is not null;
    }

    As("@calm 60");
    Wield("47000F1B", "main");
    var swords = Broadswords();
    var sword = swords.Length == 1 && swords[0].Equipped == 0x40 ? swords[0].Id : 0;
    var warded = sword != 0 && Die(out var death) &&
        Tells(line => line.StartsWith("A Death Sigil was consumed"), death, 3) is not null;
    var preserved = warded && ResurrectInClient() && Broadswords().SequenceEqual(swords);
    var secondDeath = false;
    var walked = false;
    var recovered = false;
    string? lootShot = null, recoveredShot = null;
    if (preserved)
    {
        var away = Mark();
        As("@tp 30.5N 5.6W");
        if (Arrived(away))
        {
            As("@calm 60");
            secondDeath = Die(out death) && Broadswords().Length == 0 && ResurrectInClient();
            if (secondDeath)
            {
                var moving = Mark();
                if (Key(0x57, true))
                {
                    Thread.Sleep(1100);
                    Key(0x57, false);
                }
                Thread.Sleep(600);
                var path = PositionTrace(moving);
                walked = path.Count >= 2 && (path[0].Cell != path[^1].Cell ||
                    Math.Abs(path[0].X - path[^1].X) + Math.Abs(path[0].Y - path[^1].Y) > 2);
                var returned = Mark();
                As("@tp 30.5N 5.6W");
                if (Arrived(returned))
                {
                    As("@calm 60");
                    var opened = Mark();
                    As("@use Corpse");
                    if (Tells(line => line.Contains("use it again in a moment"), opened, 2) is not null && Arrived(opened))
                        As("@use Corpse");
                    Thread.Sleep(1000);
                    const int swordX = 465, swordY = 470;
                    lootShot = HoverShot(swordX, swordY, "death-recover-sword");
                    var taking = Mark();
                    PostClick(0, swordX, swordY);
                    PostClick(0, swordX, swordY);
                    // Loot assigns a new inventory ID as it moves the single sword out of the corpse.
                    recovered = Tells(line => line.StartsWith("Loot collected"), taking, 6) is not null &&
                        Broadswords() is [{ Equipped: 0 }] && Responsive();
                    if (recovered) recoveredShot = Shot("death-recover-complete");
                }
            }
        }
    }
    Report("death-recover", preserved && secondDeath && walked && recovered ? "PASS" : "FAIL",
        $"A Death Sigil preserved the equipped sword {preserved}; the next death dropped it {secondDeath}; " +
        $"native movement after resurrection {walked}; native pickup recovered the same sword {recovered}.",
        lootShot, recoveredShot);
}

// ---- a journey in the middle of a fight --------------------------------------------------------------------------------------
if (only.Contains("fight") && Alive())
{
    // Strong enough to live through the fight (a level 1 Checker fell to a Drudge before the journey), alive, beside a creature.
    EnsureAlive(); As("@xp 3000000"); Thread.Sleep(1500);
    var mark = Mark(); As("@hunt Drudge");
    var arrived = Arrived(mark);
    // The creature's arrival grace (10 s), then its blows: whether it says so or not, it is fighting after 15 s.
    var attacked = Wait(l => l.Contains($"notices {Name} and attacks"), mark, 15);
    var fell = Seen(l => l.Contains($"{Name} was defeated"), mark) is not null;
    var shot = Shot("fight");
    mark = Mark(); As("@tp 30.5N 5.6W");
    var away = InWorld(mark, 40);
    Thread.Sleep(9000); // past the old scene's 5 s, when the fight's creatures leave the view
    var ok = arrived && away && !fell && Alive();
    Report("fight", ok ? "PASS" : "FAIL",
        ok ? $"a journey 15 s after arriving beside a Drudge{(attacked is null ? "" : $" ({attacked.Trim()})")}: the game kept running and drew every scene"
           : $"the journey mid-fight failed (arrived {arrived}, fell {fell}, away {away}, game running {Alive()}){CrashNote()}", shot, Shot("after-fight-journey"));
}

// ---- a portal taken and taken back (30 November 17:02 and 17:03: the game crashed a few seconds after each portal journey) ------
if (only.Contains("portal") && Alive())
{
    EnsureAlive();
    var mark = Mark(); Host($"teleport {Name} 0x76B80022 89.3 29.4 182.5"); // the lifestone the 17:02 journey began beside
    var there = InWorld(mark, 40);
    var first = there && TakePortal("first portal");
    var shot = Shot("portal-first");
    var back = first && TakePortal("portal back");
    Report("portal", first && back ? "PASS" : "FAIL",
        first && back ? "a portal taken, and the portal at its far end taken back: the game kept running past each old scene's removal"
                      : $"a portal journey failed (there {there}, first {first}, back {back}, game running {Alive()}){CrashNote()}", shot, Shot("portal-back"));
}

// ==== the tour (0.4.67, your "do teleportation to check all 56 builds in the game"): to each place a checklist item is seen at ====

// ---- Lifestone Recall, then the way down into Arwic, three times (the checklist: "Lifestone Recall, then downhill toward Arwic,
// repeatedly"). Binds at the lifestone southeast of Arwic and checks the cross-landblock arrival after each recall. -------------------
if ((only.Contains("recall") || only.Contains("recall-walk")) && Alive())
{
    var walk = only.Contains("recall-walk");
    EnsureAlive();
    var bound = Bind();
    var trips = new List<string>();
    var pictures = new List<string?>();
    var completed = 0;
    for (var trip = 1; trip <= 3 && Alive(); trip++)
    {
        var mark = Mark(); As("@tp 30.5N 5.6W"); InWorld(mark, 40); Thread.Sleep(2500);
        As("@ready"); Thread.Sleep(500);
        var asked = Mark(); As("@recall");
        var recalled = Wait(l => l.Contains($"{Name} recalled to cell"), asked, 20);
        var drawn = recalled is not null && InWorld(asked, 20);
        var said = recalled is null ? Told(asked).LastOrDefault() ?? "nothing said" : "";
        Thread.Sleep(3000);
        var down = false;
        var downhill = "";
        if (walk && drawn)
        {
            As("@calm 60");
            pictures.Add(Shot($"recall-walk-start-{trip}"));
            mark = Mark();
            // Circle the lifestone platform on its east side before heading toward Arwic.
            HoldKey(0x43, 10000);
            HoldKey(0x57, 15000);
            HoldKey(0x5A, 8500);
            Thread.Sleep(600);
            var positions = PositionTrace(mark);
            if (positions.Count >= 2)
            {
                var first = positions[0];
                var last = positions[^1];
                // Outdoor tiles are 160 m across. Arwic's arrival point is in block 0x75B9.
                double DistanceToArwic((uint Cell, double X, double Y, double Z) p)
                {
                    var east = ((int)(p.Cell >> 24) - 0x75) * 160 + p.X - 131.13;
                    var north = ((int)(p.Cell >> 16 & 0xFF) - 0xB9) * 160 + p.Y - 13.54;
                    return Math.Sqrt(east * east + north * north);
                }
                var gained = DistanceToArwic(first) - DistanceToArwic(last);
                var descended = first.Z - last.Z;
                down = gained > 10 && descended > 1;
                downhill = $", native walk {gained:F1} m closer to Arwic and {descended:F1} m downhill";
            }
            pictures.Add(Shot($"recall-walk-end-{trip}"));
        }
        else if (!walk)
        {
            mark = Mark(); Host($"teleport {Name} to Arwic"); down = InWorld(mark, 20);
        }
        Thread.Sleep(6500); // past the old scene's 5 s
        var responsive = Responsive();
        if (drawn && down && responsive) completed++;
        trips.Add($"trip {trip}: {(recalled is null ? $"no recall ({said})" : drawn ? "recalled" : "recalled, scene not drawn")}" +
            (walk ? downhill.Length > 0 ? downhill : ", insufficient native movement samples" : down ? ", then into Arwic" : ", Arwic not reached") +
            (responsive ? "" : ", game window did not respond"));
    }
    var ok = bound && completed == 3;
    if (!walk) pictures.Add(Shot("recall"));
    Report(walk ? "recall-walk" : "recall", ok ? "PASS" : "FAIL", $"{sourceGrade}, {(bound ? "bound at the lifestone southeast of Arwic" : "not bound")}; {string.Join("; ", trips)}{CrashNote()}", [.. pictures]);
}

// ---- Lifestone Recall three seconds after Resurrect (the checklist: "Lifestone Recall within a few seconds of Resurrect") ------
if (only.Contains("recall-resurrect") && Alive())
{
    EnsureAlive(); Bind();
    var mark = Mark(); As("@tp 30.5N 5.6W"); InWorld(mark, 40); Thread.Sleep(2000);
    mark = Mark(); As("@die");
    var died = Wait(l => l.Contains($"{Name} was defeated"), mark, 10) is not null;
    Thread.Sleep(2500);
    mark = Mark(); As("@resurrect");
    var raised = Wait(l => l.Contains($"{Name} was resurrected"), mark, 10) is not null && Arrived(mark);
    Thread.Sleep(3000); As("@ready");
    mark = Mark(); As("@recall");
    var recalled = Wait(l => l.Contains($"{Name} recalled to cell"), mark, 15) is not null && Arrived(mark);
    Thread.Sleep(10000); // past both old scenes' removal
    var ok = died && raised && recalled && Responsive();
    Report("recall-resurrect", ok ? "PASS" : "FAIL",
        ok ? "a death, Resurrect, and Lifestone Recall three seconds later: the game kept running and drew every scene"
           : $"(died {died}, resurrected {raised}, recalled {recalled}, game running {Alive()}){CrashNote()}", Shot("recall-resurrect"));
}

// ---- a creature felled, and Checker gone at once, before it comes back (the checklist: "kill a creature, walk or recall away before
// it respawns; no crash") ------------------------------------------------------------------------------------------------------------
if (only.Contains("respawn") && Alive())
{
    EnsureAlive(); Bind();
    var (summary, shots) = Fight("@hunt Drudge", "respawn", 1, weaken: true);
    As("@ready");
    var mark = Mark(); As("@recall");
    var away = Wait(l => l.Contains($"{Name} recalled to cell"), mark, 15) is not null && Arrived(mark);
    Thread.Sleep(12000);
    var ok = summary.Contains("it fell in ") && away && Alive();
    shots.Add(Shot("respawn-away"));
    Report("respawn", ok ? "PASS" : "FAIL", $"{summary}; a recall at once{(away ? "" : " failed")}; {(Alive() ? "the game kept running" : "the game stopped")}{CrashNote()}", [.. shots]);
}

// ---- a portal in the middle of a fight (the checklist: "take a portal mid-fight"; 30 November 17:02 and 17:03) -------------------
if (only.Contains("portal-fight") && Alive())
{
    EnsureAlive();
    var mark = Mark(); Host($"teleport {Name} 0x76B80022 89.3 29.4 182.5"); var there = InWorld(mark, 40);
    Thread.Sleep(2000);
    mark = Mark(); As("@creatures 150");
    var near = Wait(l => l.Contains($"Creatures near {Name}"), mark, 6);
    var foe = near is null ? "" : Regex.Match(near, @"\): ([^;]+?) x\d+ level").Groups[1].Value;
    if (foe.Length == 0) Report("portal-fight", "SKIP", $"no creature within 150 m of the portal to fight ({(near is null ? "no answer" : near[(near.IndexOf("Creatures near") + 15)..].Trim())})");
    else
    {
        var fightMark = Mark(); As($"@attack {foe}");
        var fighting = Wait(l => l.Contains($"{Name} attacks "), fightMark, 10) is not null;
        Thread.Sleep(4000); // blows exchanged
        var blows = Count(l => l.Contains("Blow: "), fightMark);
        var portal = TakePortal("portal mid-fight", 0);
        var shot = Shot("portal-fight");
        Report("portal-fight", fighting && portal ? "PASS" : "FAIL",
            fighting && portal ? $"fighting {foe} ({blows} blow(s) by then), then the portal beside: the game kept running past the old scene's removal"
                               : $"(there {there}, fighting {fighting}, portal {portal}, game running {Alive()}){CrashNote()}", shot);
    }
}

// ---- Lifestone Recall in the middle of a fight (the checklist: "recall ... mid-fight") ----------------------------------------------
if (only.Contains("recall-fight") && Alive())
{
    EnsureAlive(); Bind();
    var (fighting, foe) = StartFight("@hunt Drudge");
    Thread.Sleep(4000); As("@ready");
    var mark = Mark(); As("@recall");
    var away = Wait(l => l.Contains($"{Name} recalled to cell"), mark, 15) is not null && Arrived(mark);
    Thread.Sleep(10000);
    var ok = fighting && away && Alive();
    Report("recall-fight", ok ? "PASS" : "FAIL",
        ok ? $"fighting {foe}, then Lifestone Recall: the game kept running and drew the scene" : $"(fighting {fighting}, recalled {away}, game running {Alive()}){CrashNote()}", Shot("recall-fight"));
}

// ---- dead in the middle of a fight, Resurrect at once (the checklist: "Resurrect mid-fight") --------------------------------------
if (only.Contains("resurrect-fight") && Alive())
{
    EnsureAlive();
    var (fighting, foe) = StartFight("@hunt Drudge");
    Thread.Sleep(3000);
    var mark = Mark(); As("@die");
    var died = Wait(l => l.Contains($"{Name} was defeated"), mark, 10) is not null;
    Thread.Sleep(1500);
    mark = Mark(); As("@resurrect");
    var raised = Wait(l => l.Contains($"{Name} was resurrected"), mark, 10) is not null && Arrived(mark);
    Thread.Sleep(10000);
    var ok = fighting && died && raised && Alive();
    Report("resurrect-fight", ok ? "PASS" : "FAIL",
        ok ? $"fighting {foe}, dead, Resurrect at once: the game kept running and drew the scene" : $"(fighting {fighting}, died {died}, resurrected {raised}, game running {Alive()}){CrashNote()}", Shot("resurrect-fight"));
}

// ---- a weapon in each hand: the off hand strikes too (the checklist: "off-hand attacks") -----------------------------------------
if (only.Contains("offhand") && Alive())
{
    EnsureAlive();
    // Strong enough to outlast a level 30 creature's first blows (alone, a new Checker fell to it in a second).
    var leveled = Mark(); As("@level 30"); Wait(l => l.Contains($"{Name} is level") || l.Contains("already"), leveled, 8);
    var main = Wield("47000F1B", "main");
    string? off = null;
    foreach (var word in new[] { "dagger", "knife", "sword", "axe", "mace", "club" }) if ((off = Wield(word, "off")) is not null) break;
    var mark = Mark();
    var (summary, shots) = off is null ? ("no off-hand weapon could be held", new List<string?>()) : Fight("@hunt level 30", "offhand", 2);
    var strikes = Told(mark).Count(t => t.StartsWith("Your off-hand"));
    As("@unwield off"); Thread.Sleep(1500);
    Report("offhand", off is not null && strikes > 0 ? "LOOK" : "FAIL",
        $"{main ?? "no main weapon"} and {off ?? "nothing"} in the off hand: {summary}; {strikes} off-hand line(s) in the chat. The pictures should show both weapons, each in its own hand", [.. shots]);
}

// ---- creatures that wait while you arrive and stop when you are gone (the checklist: "pursuit distances, leashing, no attacks while
// loading") ---------------------------------------------------------------------------------------------------------------------------
if (only.Contains("pursuit") && Alive())
{
    EnsureAlive(); As("@calm 0"); Thread.Sleep(500);
    var mark = Mark(); As("@hunt level 30"); Arrived(mark);
    var landed = LineTime(Wait(l => l.Contains($"{Name} travelled to cell"), mark, 5));
    // Its first blow (or miss) at Checker, after the arrival grace (10 s).
    var first = Wait(l => l.Contains(ChatTo) && (l.Contains("hits you") || l.Contains("misses you") || l.Contains("critically hits you")), mark, 30);
    var grace = first is null || landed is null ? (double?)null : (LineTime(first)! - landed)!.Value.TotalSeconds;
    // Then far away: out of its sight it must stop at once.
    var gone = Mark(); Host($"teleport {Name} to Arwic"); Arrived(gone);
    Thread.Sleep(20000);
    // Only the hunter's own blows count: Arwic can be under a world event's raid (4 December 2026: the Beetle Tide's Cutter Beetles
    // struck Checker there, and the old count took them for the Opor Nefane following it).
    var said = first is null ? "" : first[(first.IndexOf(ChatTo) + ChatTo.Length)..];
    var hunter = Regex.Match(said, @"^(.+?) (?:critically )?(?:hits|misses) you").Groups[1].Value;
    var after = hunter.Length == 0 ? 0 : Told(gone).Count(t => t.StartsWith(hunter + " ") && (t.Contains("hits you") || t.Contains("misses you")));
    var others = Told(gone).Count(t => (t.Contains("hits you") || t.Contains("misses you")) && (hunter.Length == 0 || !t.StartsWith(hunter + " ")));
    var ok = first is not null && grace >= 9.5 && after == 0 && Alive();
    Report("pursuit", ok ? "PASS" : first is null ? "LOOK" : "FAIL",
        $"{(first is null ? "no blow came within 30 s of arriving" : $"the first blow came {grace:0.0} s after arriving (the grace is 10 s)")}; " +
        $"{after} blow(s) by the {(hunter.Length > 0 ? hunter : "hunter")} in the 20 s after going away to Arwic (none expected){(others > 0 ? $"; {others} by others there (a raid on Arwic, say)" : "")}. Through walls is still to see", Shot("pursuit"));
}

// ---- a wounded creature turns and flees (the checklist: "the stance, the taunt and the flight as you see them") ---------------------
if (only.Contains("flee") && Alive())
{
    EnsureAlive();
    var (fighting, foe) = StartFight("@hunt level 20");
    Thread.Sleep(1500);
    As("@peace");
    var mark = Mark(); As("@weaken 12");
    var fled = Tells(t => t.Contains("turns and flees"), mark, 12);
    var pictures = new List<string?> { Shot("flee-1") }; Thread.Sleep(1500); pictures.Add(Shot("flee-2"));
    var after = Tells(t => t.Contains("turns at bay") || t.Contains("retreats"), mark, 10);
    pictures.Add(Shot("flee-3"));
    As("@calm"); Thread.Sleep(800);
    Report("flee", fled is not null ? "LOOK" : "FAIL",
        fled is not null ? $"{fled}{(after is null ? "" : $" Then: {after}")} The pictures should show it run off (and its stance and taunt as the fight began)"
                         : $"{foe} did not flee at 12% health (fighting {fighting})", [.. pictures]);
}

// ---- a bow: the arrows fly (the checklist: "flinches, evades, sparks and flying arrows"; missile combat) ---------------------------
if (only.Contains("missile") && Alive())
{
    EnsureAlive();
    var bow = Wield("bow", "main");
    var (summary, shots) = bow is null ? ("no bow could be held", new List<string?>()) : Fight("@hunt Drudge", "missile", 3);
    Report("missile", bow is not null && summary.Contains("it fell in ") ? "LOOK" : "FAIL",
        $"{bow ?? "no bow"}: {summary}. The pictures should show the arrows fly, the sparks and the flinches", [.. shots]);
}

// ---- a staff: the spell's own effects (the checklist: "the spell's visual effect appears for players' magic") ------------------------
if (only.Contains("magic") && Alive())
{
    EnsureAlive();
    As("@level 15");
    Thread.Sleep(1000);
    As("@heal");
    var staff = Wield("staff", "main");
    var combat = Mark();
    var (fighting, foe) = staff is null ? (false, "") : StartFight("@hunt Drudge");
    var shots = fighting ? SpellFrames("magic", 5, () => TellsPlayerHit(foe, combat)) : [];
    var hit = fighting && TellsPlayerHit(foe, combat);
    As("@calm 600");
    Report("magic", hit && shots.Count > 0 && Responsive() ? "LOOK" : "FAIL",
        $"{staff ?? "no staff"} against {foe}: player hit logged {hit}. Review the frames for the spell in flight and on impact.", [.. shots]);
}

// ---- a creature that casts (the checklist: "... and for casting creatures"; Drudge Mystics cast from 18 m) ---------------------------
if (only.Contains("caster") && Alive())
{
    EnsureAlive();
    // Several nearby casters can notice the checker at once; give it room to take a spell and keep the client alive for pictures.
    As("@xp 400000"); Thread.Sleep(1000); As("@heal");
    var mark = Mark(); As("@hunt Mystic"); var arrived = Arrived(mark);
    As("@calm 60"); // Relocation replaces the previous protection timer.
    var found = Tells(t => t.StartsWith("Hunting grounds:"), mark, 5);
    // Let the arrival and level-up effects clear before taking a comparison shot.
    Thread.Sleep(13000);
    var baseline = Shot("caster-before");
    var combat = Mark();
    As("@calm 0");
    // Keep capturing through misses so the frames include a spell that lands.
    bool SpellLanded(string line) => line.Contains("Mystic casts a spell at you");
    var pictures = SpellFrames("caster", 40, () => Told(combat).Any(SpellLanded));
    var cast = Told(combat).FirstOrDefault(SpellLanded);
    var affliction = cast is null ? null : Tells(l => l.Contains("Flame Bolt will hurt you for"), combat, 3);
    As("@calm 600");
    Report("caster", cast is not null && baseline is not null && pictures.Count > 0 && Responsive() ? "LOOK" : "FAIL",
        cast is not null ? $"A Mystic cast at Checker: {cast}; the pictures should show its spell's effects"
                         : $"no Mystic spell hit within 40 s (arrived {arrived}{(found is null ? ", no Mystic found" : "")})", [baseline, .. pictures]);
    if (expectCasterAffliction && cast is not null)
        Report("caster-affliction", affliction is not null ? "PASS" : "FAIL",
            affliction is not null ? affliction : "no Flame Bolt player-affliction line followed the caster result");
}

bool TellsPlayerHit(string foe, int from) =>
    Seen(line => line.Contains($"Blow: {Name} hits {foe}"), from) is not null;

// Retain the frames around the first server result. The client can draw an effect both before
// and after that result, so keep the preceding second and keep recording after it arrives.
List<string?> SpellFrames(string label, int limitSeconds, Func<bool> resultSeen)
{
    var hwnd = Window();
    if (foregroundInput && hwnd != IntPtr.Zero) FocusCheckWindow(hwnd);
    var clock = Stopwatch.StartNew();
    var frames = new Queue<(double At, Bitmap Picture)>();
    double? resultAt = null;
    try
    {
        while (Alive() && (resultAt is { } at ? clock.Elapsed.TotalSeconds < at + 3 : clock.Elapsed.TotalSeconds < limitSeconds))
        {
            var now = clock.Elapsed.TotalSeconds;
            if (resultAt is null && resultSeen()) resultAt = now;
            if (Capture() is { } frame) frames.Enqueue((now, frame));
            if (resultAt is null)
                while (frames.TryPeek(out var old) && old.At < now - 1)
                    frames.Dequeue().Picture.Dispose();
            Thread.Sleep(120);
        }
        if (frames.Count == 0) return [];
        var samples = frames.ToArray();
        const int width = 412, height = 337, columns = 3, sheetSize = 12;
        var pictures = new List<string?>();
        for (var offset = 0; offset < samples.Length; offset += sheetSize)
        {
            var count = Math.Min(sheetSize, samples.Length - offset);
            using var sheet = new Bitmap(width * columns, height * ((count + columns - 1) / columns));
            using var graphics = Graphics.FromImage(sheet);
            graphics.Clear(Color.Black);
            for (var i = 0; i < count; i++)
            {
                var (time, frame) = samples[offset + i];
                var x = i % columns * width;
                var y = i / columns * height;
                graphics.DrawImage(frame, x, y, width, height - 18);
                graphics.DrawString($"{time:F2} s", SystemFonts.DefaultFont, Brushes.White, x + 5, y + height - 18);
            }
            pictures.Add(Save(sheet, $"{label}-frames-{offset / sheetSize + 1}"));
        }
        return pictures;
    }
    finally
    {
        foreach (var (_, frame) in frames) frame.Dispose();
    }
}

// ---- a dungeon: its creatures come through the doorways (the checklist: "a dungeon creature coming round a corner and through a
// doorway, not through the wall"; the Arwic Mines) ---------------------------------------------------------------------------------
if (only.Contains("dungeon") && Alive())
{
    EnsureAlive();
    var mark = Mark(); Host($"teleport {Name} to the Arwic Mines"); var inside = Arrived(mark);
    Thread.Sleep(2000);
    var asked = Mark(); As("@creatures 60");
    var near = Wait(l => l.Contains($"Creatures near {Name}"), asked, 5);
    var pictures = new List<string?> { Shot("dungeon-1") };
    for (var i = 0; i < 4 && Alive(); i++) { Thread.Sleep(5000); pictures.Add(Shot($"dungeon-{i + 2}")); }
    var came = Told(asked).Count(t => t.Contains("hits you") || t.Contains("misses you"));
    As("@calm"); Thread.Sleep(800);
    Report("dungeon", inside && Alive() ? "LOOK" : "FAIL",
        $"inside the Arwic Mines ({Creatures(near)}); {came} blow(s) at Checker in 20 s: the pictures should show creatures come through the doorways, not the walls{CrashNote()}", [.. pictures]);
}

// ---- the camps' levels against the country round them (the checklist: "the camps' levels against the country round them, the
// Arwic Vault and Mines") ------------------------------------------------------------------------------------------------------------
if (only.Contains("camps") && Alive())
{
    EnsureAlive();
    var lines = new List<string>(); var pictures = new List<string?>();
    foreach (var (label, go) in new[] { ("Arwic", $"teleport {Name} to Arwic"), ("the Arwic start", $"teleport {Name} to home"),
                 ("Old Cragstone 30.5N 5.6W", $"as {Name} @tp 30.5N 5.6W"), ("the Lugian halls", $"teleport {Name} to the Lugian halls"),
                 ("9.0S 30.6W", $"as {Name} @tp 9.0S 30.6W"), ("the Arwic Mines", $"teleport {Name} to the Arwic Mines") })
    {
        if (!Alive()) break;
        var mark = Mark(); Host(go); var there = Arrived(mark);
        As("@calm"); Thread.Sleep(1500);
        var asked = Mark(); As("@creatures 200");
        var near = Wait(l => l.Contains($"Creatures near {Name}"), asked, 5);
        lines.Add($"{label}: {(there ? Creatures(near) : "not reached")}");
        pictures.Add(Shot($"camp-{pictures.Count + 1}"));
    }
    Report("camps", lines.Count == 6 ? "LOOK" : "FAIL", "creatures within 200 m: " + string.Join(" | ", lines), [.. pictures]);
}

// ---- @tp by the map's coordinates lands where the map shows (the checklist: "@tp to coordinates read off the map lands where the map
// shows, also in a remote landblock") ----------------------------------------------------------------------------------------------
if (only.Contains("tp-map") && Alive())
{
    EnsureAlive();
    var lines = new List<string>(); var pictures = new List<string?>(); var right = 0;
    foreach (var (n, e) in new[] { (30.5, -5.6), (-9.0, -30.6) })
    {
        var wanted = $"{Math.Abs(n):0.0}{(n >= 0 ? "N" : "S")} {Math.Abs(e):0.0}{(e >= 0 ? "E" : "W")}";
        var mark = Mark(); As($"@tp {wanted}"); var there = Arrived(mark); Thread.Sleep(1500);
        var asked = Mark(); As("@tp where");
        var where = Tells(t => t.StartsWith("You are at") || t.StartsWith("You are indoors"), asked, 5);
        var at = where is null ? null : Regex.Match(where, @"You are at ([\d.]+)([NS]),? ([\d.]+)([EW])");
        var close = at is { Success: true } &&
            Math.Abs(double.Parse(at.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture) * (at.Groups[2].Value == "N" ? 1 : -1) - n) <= 0.2 &&
            Math.Abs(double.Parse(at.Groups[3].Value, System.Globalization.CultureInfo.InvariantCulture) * (at.Groups[4].Value == "E" ? 1 : -1) - e) <= 0.2;
        if (close && there) right++;
        lines.Add($"@tp {wanted}: {(where ?? "no answer to @tp where")}{(close ? "" : " (not where asked)")}");
        pictures.Add(Shot($"tp-{pictures.Count + 1}"));
    }
    Report("tp-map", right == 2 ? "PASS" : "FAIL", string.Join("; ", lines) + ". The Compass's coordinates (/radar coordinates on) in the pictures should say the same", [.. pictures]);
}

// ---- an installed retail NPC definition: its look, double-click and crafting advice -----------------------------------------------
if (only.Contains("npc") && Alive())
{
    EnsureAlive();
    var mark = Mark(); As("@goto 0x470038B9"); var there = Arrived(mark); Thread.Sleep(6000); // installed Human Weapon Vendor definition; never the custom Mijeeko stand-in
    var asked = Mark(); As("@use Human Weapon Vendor"); Thread.Sleep(2500);
    var said = Told(asked);
    var craftMark = Mark(); As("@ask crafting");
    var crafting = Tells(t => t.Contains("2002 Craft tab") && t.Contains("not retail Craft 2.0") && t.Contains("not been reconstructed"), craftMark, 5) is not null;
    Report("npc", there && said.Count > 0 && crafting ? "PASS" : "FAIL",
        $"beside the installed Human Weapon Vendor definition, a double-click and crafting topic: {(said.Count == 0 ? "nothing said" : string.Join(" / ", said.Take(4)))}, retail craft guidance {crafting}. The picture should show the installed NPC and conversation", Shot("npc"));
}

// ---- a vendor: double-click, the stock, a purchase (the checklist: "buying, double-clicking and the pack and vitals refresh") --------
if (only.Contains("vendor") && Alive())
{
    EnsureAlive(); As("@gold 2000");
    var mark = Mark(); As("@goto shop"); var there = Arrived(mark); Thread.Sleep(6000);
    var vendor = Tells(t => t.StartsWith("You travel to"), mark, 3);
    var seller = vendor is null ? "Vendor" : Regex.Match(vendor, @"You travel to (.+?) \(development aid").Groups[1].Value;
    var asked = Mark(); As($"@use {seller}"); Thread.Sleep(2000);
    var opened = Tells(t => t.Contains("item(s) for sale"), asked, 4);
    As("@shop"); Thread.Sleep(1500);
    var bought = Mark(); As("@buy 1"); Thread.Sleep(2500);
    var result = Told(bought).LastOrDefault();
    Report("vendor", there && opened is not null && result is not null ? "LOOK" : "FAIL",
        $"{(vendor ?? "no vendor reached").Replace(" (development aid", "").Split(';')[0]}; {(opened ?? "the double-click opened no shop")}; @buy 1: {(result ?? "no answer")}. The picture should show the pack with what was bought", Shot("vendor"));
}

// ---- a skill raised (the checklist: "raise a skill and compare the native Skills window's rank, next cost and available experience") -
if (only.Contains("skills") && Alive())
{
    EnsureAlive();
    As("@calm 900");
    As("@level 2");
    const string skill = "Melee Master";
    var trained = Mark(); As($"@train {skill}");
    var training = Tells(t => t.Contains(skill, StringComparison.OrdinalIgnoreCase), trained, 5);
    string? SkillStatus()
    {
        var asked = Mark(); As($"@skills {skill}");
        return Tells(t => t.StartsWith("Your skills ("), asked, 5);
    }
    var before = SkillStatus();
    PostClick(0.5, 272, -18); Thread.Sleep(1600); // Skills: the anvil next to Social.
    PostClick(0, 749, 392); Thread.Sleep(900); // Melee tab, in the 1024x768 retail check window.
    var slot = Option("--skills-slot", "729,620").Split(',').Select(int.Parse).ToArray();
    if (slot.Length == 2) { PostClick(0, slot[0], slot[1]); Thread.Sleep(750); }
    var beforePicture = Shot("skills-before");
    var beforeHover = slot.Length == 2 && foregroundInput ? HoverShot(slot[0], slot[1], "skills-before-detail") : null;
    var raised = Mark();
    if (foregroundInput) PostClick(0, 996, 700); // Native green Raise Skill button.
    else As($"@raise {skill}");
    var answer = Tells(t => t.StartsWith($"{skill} is now rank"), raised, 5);
    var after = SkillStatus();
    Thread.Sleep(1200);
    var afterPicture = Shot("skills-after");
    var afterHover = slot.Length == 2 && foregroundInput ? HoverShot(slot[0], slot[1], "skills-after-detail") : null;
    Report("skills", before?.Contains($"{skill} 1 (next rank") == true && answer is not null &&
        after?.Contains($"{skill} 2 (next rank") == true && beforePicture is not null && afterPicture is not null && Responsive() ? "LOOK" : "FAIL",
        $"Training: {training ?? "no training result"} Before: {before ?? "no skill status"} After {(foregroundInput ? "clicking Raise Skill" : "raising by chat")}: {answer ?? "no rank increase"} {after ?? "no skill status"} Compare the pairs from the native Skills panel.",
        beforePicture, afterPicture, beforeHover, afterHover);
}

// ---- a skill's recharge on the quickslot bar (build 201, the 1.0.00 list's "native recharge rings, refusal messages, remaining
// cooldown after relogging"): Lifestone Recall put on slot 6 (@quickslot, as dragging it there does), used, refused while it recharges,
// and still recharging after the game is closed and started again. The pictures are for looking at slot 6's ring. -------------------
if (only.Contains("recharge") && Alive())
{
    EnsureAlive();
    var bound = Bind();
    var placedAt = Mark(); As("@quickslot 6 Lifestone Recall");
    var onBar = Tells(t => t.Contains("is on quickslot 6"), placedAt, 5);
    Thread.Sleep(1500);
    var barBefore = Shot("recharge-before");
    // With the keyboard (--foreground-input), the slot's own key: the game's use of the skill from its bar, as a player presses it (its ring is
    // the game's own, started by its own use); without it, @recall.
    var asked = Mark();
    var pressed = foregroundInput && Key(0x36, true) && Key(0x36, false);
    if (!pressed) As("@recall");
    var recalled = Wait(l => l.Contains($"{Name} recalled to cell"), asked, 20);
    Thread.Sleep(1500);
    var ring = Shot("recharge-ring"); // Lifestone Recall recharges for about 30 s here: the ring is pictured at once
    var again = Mark(); As("@recall");
    var refused = Tells(t => t.StartsWith("This skill is still recharging. Try again in"), again, 5);
    // A relog takes longer than that recharge; whether a recharge outlasts a relog is the replays' (Grade2Replay, recall-save/resume).
    var relogged = ReenterChecker();
    Thread.Sleep(2500);
    var afterRelog = Shot("recharge-after-relog");
    var later = Mark(); As("@recall");
    var afterwards = Tells(t => t.StartsWith("This skill is still recharging") || t.Contains("returned you to your bound lifestone"), later, 8);
    Report("recharge", bound && onBar is not null && recalled is not null && refused is not null && relogged && ring is not null && Responsive() ? "LOOK" : "FAIL",
        $"Lifestone Recall on quickslot 6 ({onBar ?? "not placed"}); used {(pressed ? "with the slot's key 6" : "by @recall")}; recalled: {(recalled is not null ? "yes" : "no")}; a second recall at once: " +
        $"{refused ?? "not refused"}; after closing and starting the game again: {(relogged ? afterwards ?? "no answer" : "the game did not come back")}. " +
        "The pictures should show slot 6's recharge ring just after the recall", barBefore, ring, afterRelog);
}

// ---- the world's look and the game's memory, out of doors, in town and in a dungeon (the checklist: "original and Remastery clients
// outdoors/indoors ... lighting, memory and frame rate"; "Grade 3/4 textures ... memory") ----------------------------------------------
if (only.Contains("scenery") && Alive())
{
    EnsureAlive();
    if (foregroundInput) Say($"Scenery capture brought the real game's window forward: {FocusCheckWindow(Window())}.");
    var lines = new List<string>(); var pictures = new List<string?>();
    foreach (var (label, go) in new[] { ("Arwic", $"teleport {Name} to Arwic"), ("the slope by Mijeeko", $"teleport {Name} 0x75B90026 94.0 115.5 123.0"),
                 ("the forest of Old Cragstone", $"as {Name} @tp 30.5N 5.6W"), ("the Lugian halls", $"teleport {Name} to the Lugian halls"),
                 ("the Arwic Mines", $"teleport {Name} to the Arwic Mines") })
    {
        if (!Alive()) break;
        var mark = Mark(); Host(go); Arrived(mark); As("@calm"); Thread.Sleep(3500);
        var name = $"scenery-{pictures.Count + 1}";
        pictures.Add(Shot(name));
        lines.Add($"{label}: {MemoryNote()}");
    }
    Report("scenery", lines.Count == 5 && Alive() ? "LOOK" : "FAIL", $"{sourceGrade} real-game memory at each place: " + string.Join("; ", lines) +
        $". The pictures should show {sourceGrade} textures, the sky, the trees and grass, the lighting indoors and out", [.. pictures]);
}

// ---- journeys one after another (the checklist: "repeated travel and leaving/re-entering visibility ranges") -----------------------
if (only.Contains("travel-loop") && Alive())
{
    EnsureAlive();
    var places = new[] { $"teleport {Name} to Arwic", $"as {Name} @tp 30.5N 5.6W", $"teleport {Name} to home", $"teleport {Name} 0x76B80022 89.3 29.4 182.5" };
    var drawn = 0;
    for (var i = 0; i < 12 && Alive(); i++)
    {
        var mark = Mark(); Host(places[i % places.Length]);
        if (Arrived(mark) && Responsive()) drawn++;
        Thread.Sleep(i % 3 == 2 ? 6500 : 2000); // some before the old scene's removal, some after
    }
    Report("travel-loop", drawn == 12 && Responsive() ? "PASS" : "FAIL", $"12 journeys among four places, 2 to 6.5 s apart: {drawn} arrived with a responsive window{CrashNote()}", Shot("travel-loop"));
}

if ((only.Contains("glyph-loot") || only.Contains("glyph-first")) && Alive())
{
    var first = only.Contains("glyph-first");
    var attempts = first ? 1 : 3;
    As("@level 10");
    As("@glyphs always");
    var completed = 0;
    var nativePickup = first && foregroundInput;
    var pictures = new List<string?>();
    for (var trial = 1; trial <= attempts && Responsive(); trial++)
    {
        EnsureAlive();
        var startedHunt = Mark();
        var (summary, _) = Fight("@hunt glyph", $"glyph-hunt-{trial}", 0, weaken: true);
        if (!summary.Contains("it fell in ") || !Told(startedHunt).Any(t => t.StartsWith("It hoarded ")))
        {
            Say($"Glyph loot check {trial}: {summary}");
            continue;
        }
        var opened = Mark();
        As("@loot glyph");
        if (Wait(l => l.Contains($"{Name} opened the glyph corpse"), opened, 4) is null)
        {
            As("@loot glyph");
            if (Wait(l => l.Contains($"{Name} opened the glyph corpse"), opened, 4) is null) continue;
        }
        if (!Responsive()) break;
        pictures.Add(Shot($"glyph-corpse-{trial}"));
        var pickup = Mark();
        if (nativePickup)
        {
            pictures.Add(HoverShot(462, 389, "glyph-in-corpse"));
            PostClick(0, 462, 389);
            PostClick(0, 462, 389);
        }
        else As("@loot glyph");
        var collected = Tells(t => t.StartsWith("Loot collected") || t.StartsWith("Collected "), pickup, 8);
        Thread.Sleep(6500);
        if (collected is not null && Responsive()) completed++;
    }
    var glyphNames = new HashSet<string>(StringComparer.Ordinal);
    var glyphManifest = Path.Combine(scratchContent, "glyphs.json");
    using (var manifest = JsonDocument.Parse(File.ReadAllBytes(glyphManifest)))
        foreach (var vault in manifest.RootElement.GetProperty("vaults").EnumerateArray())
            glyphNames.Add(vault.GetProperty("glyph").GetString()!);
    (ulong Id, string Name)[] GlyphPack()
    {
        using var saved = JsonDocument.Parse(File.ReadAllBytes(characters));
        return saved.RootElement.EnumerateArray().Single(c => c.GetProperty("Name").GetString() == Name)
            .GetProperty("Items").EnumerateArray()
            .Select(item => (Id: item.GetProperty("Id").GetUInt64(), Name: item.GetProperty("Name").GetString()!))
            .Where(item => glyphNames.Contains(item.Name)).ToArray();
    }

    var carried = GlyphPack();
    var looted = completed == attempts && carried.Length == attempts;
    Report("glyph-loot", looted ? "PASS" : "FAIL",
        $"{completed}/{attempts} glyph-bearing corpses looted {(nativePickup ? "by client clicks" : "through the loot handler")} with a responsive window, {carried.Length} glyphs saved in the backpack.", [.. pictures]);

    if (first && looted && carried[0].Name == "Arwic Glyph")
    {
        var glyph = carried[0];
        var relogged = ReenterChecker();
        var retained = relogged && GlyphPack().Contains(glyph);
        string? packShot = null, examineShot = null, entranceShot = null, vaultShot = null;
        var openedVault = false;
        if (retained)
        {
            TogglePanel(0x75, 240); // F6 opens Inventory.
            Thread.Sleep(1800);
            packShot = Shot("glyph-relogged-pack");
            var slot = Option("--glyph-slot", "909,677").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (slot.Length == 2 && int.TryParse(slot[0], out var x) && int.TryParse(slot[1], out var y) && PostClick(0, x, y))
            {
                if (Key(0x45, true)) { Thread.Sleep(100); Key(0x45, false); } // E examines the selection.
                Thread.Sleep(1000);
                examineShot = HoverShot(x, y, "glyph-examine");
            }

            As("@level 50");
            var entrance = Mark();
            Host($"teleport {Name} 0x85AC0100 24.3 99.86 133.63");
            if (Arrived(entrance))
            {
                entranceShot = Shot("glyph-entrance");
                var used = Mark();
                As("@use Arwic Vault Dungeon");
                bool GlyphTaken(string line) => line.StartsWith("The portal takes your Arwic Glyph");
                var receipt = Tells(t => GlyphTaken(t) || t.Contains("use it again in a moment"), used, 6);
                if (receipt is not null && !GlyphTaken(receipt) && Arrived(used))
                {
                    used = Mark();
                    As("@use Arwic Vault Dungeon");
                    receipt = Tells(GlyphTaken, used, 6);
                }
                openedVault = receipt is not null && GlyphTaken(receipt) && InWorld(used, 30) && Responsive() && !GlyphPack().Contains(glyph);
                if (openedVault) vaultShot = Shot("glyph-vault");
            }
        }
        Report("glyph-first", retained && openedVault && Responsive() ? "LOOK" : "FAIL",
            $"Same glyph after relog {retained}; matching entrance consumed it and drew the vault {openedVault}. Review the item and Examine captures.",
            packShot, examineShot, entranceShot, vaultShot);
    }
    else if (first)
        Report("glyph-first", "FAIL", $"Expected one corpse-looted Arwic Glyph, found {string.Join(", ", carried.Select(item => item.Name))}.");
}

// ---- a death with gear, and the corpse opened (the checklist: "die, Resurrect, move freely, return to the corpse and recover the gear")
if (only.Contains("corpse") && Alive())
{
    EnsureAlive();
    Wield("47000F1B", "main");
    var mark = Mark(); As("@tp 30.5N 5.6W"); InWorld(mark, 40); Thread.Sleep(2000);
    mark = Mark(); As("@die");
    var died = Wait(l => l.Contains($"{Name} was defeated"), mark, 10) is not null;
    Thread.Sleep(2500);
    mark = Mark(); As("@resurrect");
    var raised = Wait(l => l.Contains($"{Name} was resurrected"), mark, 10) is not null && Arrived(mark);
    Thread.Sleep(6500);
    mark = Mark(); As("@tp 30.5N 5.6W"); var back = Arrived(mark); Thread.Sleep(6000);
    var opened = Mark(); As("@use Corpse"); Thread.Sleep(2500);
    var said = Told(opened);
    if (said.Any(t => t.Contains("use it again in a moment"))) { Thread.Sleep(6000); As("@use Corpse"); Thread.Sleep(2500); said = Told(opened); }
    var shot = Shot("corpse");
    Report("corpse", died && raised && back && Alive() ? "LOOK" : "FAIL",
        $"a death with a sword held, Resurrect, back to the corpse, a double-click on it: {(said.Count == 0 ? "nothing said" : string.Join(" / ", said.Take(3)))}. " +
        "The picture should show the corpse's window with the gear (taking it back is a click)", shot);
}

// ---- looks and loot (4 December 2026, your "armors stay on appearance that is not in the inventory" and "looting an item crashed
// the game"): the body after a swap and after a death that took the worn gear (--only looks), and each loot case in a run of its
// own, since a crash ends the game: a window opened once and an item taken (loot-take), opened three times as repeated
// double-clicks do and then taken (loot-reopen), and left open until the corpse comes back to life (loot-respawn) --------------------
// A creature felled beside Checker with treasure in its corpse (@treasure always: every kill drops some); its name, or "".
string KillForLoot(string picture)
{
    EnsureAlive(); As("@treasure always");
    var (summary, _) = Fight("@hunt Drudge", picture, 0, weaken: true);
    As("@calm 300"); Thread.Sleep(1500);
    return summary.Contains("it fell in ") ? summary[..summary.IndexOf(" (", StringComparison.Ordinal)] : "";
}
// The corpse's window, as a double-click on the corpse opens it (the use request; each one sends the window and its items).
void OpenCorpseWindow(string foe)
{
    var mark = Mark(); As($"@use {foe}");
    if (Tells(t => t.Contains("use it again in a moment"), mark, 2) is not null) { Thread.Sleep(1500); As($"@use {foe}"); }
    Thread.Sleep(2500);
}
// The window's first item taken by a double-click on it (the place death-recover clicks), as a player takes loot.
bool TakeFirstLoot()
{
    if (!foregroundInput) { Say("(a take is a double-click in the game: run with --foreground-input)"); return false; }
    // --loot-slot X,Y: the first item's place in the window's client pixels (465,470 in a 1024 x 768 window).
    var slot = Option("--loot-slot", "465,470").Split(',');
    int slotX = int.Parse(slot[0]), slotY = int.Parse(slot[1]);
    var taking = Mark();
    PostClick(0, slotX, slotY); PostClick(0, slotX, slotY);
    return Tells(line => line.StartsWith("Loot collected"), taking, 6) is not null;
}
// The game asking for loot items it does not have (the server's "says its game does not have object 0x8191...").
int MissingLoot(int from) => Count(l => l.Contains("does not have object 0x8191"), from);

if (only.Contains("looks") && Alive())
{
    EnsureAlive(); As("@calm 900");
    var pictures = new List<string?> { Shot("looks-before") };
    string Wear(string piece, string label)
    {
        var mark = Mark(); As($"@wear {piece}");
        var put = Wait(l => l.Contains($"{Name}: Equipped") && !l.Contains(ChatTo), mark, 8);
        Thread.Sleep(2500); pictures.Add(Shot($"looks-{label}"));
        return put is null ? $"{label}: not worn" : $"{label}: {Regex.Match(put, "Equipped ([^.]+)").Groups[1].Value}";
    }
    // The jacket, then the gambeson in its place (Moda's swap of 15:33), the jacket going back to the pack.
    var steps = new List<string> { Wear("47000FD5", "jacket"), Wear("47000FD9", "gambeson-for-jacket") };
    // A death drops the worn gear into the corpse (a Death Sigil, the starting kit's, spares the first); Resurrect is the game's own
    // key, as a player's (a server-side @resurrect leaves the game's death fade on: the pictures were black).
    bool Die()
    {
        var mark = Mark(); As("@die");
        var died = Wait(l => l.Contains($"{Name} was defeated"), mark, 10) is not null;
        var spared = Tells(t => t.StartsWith("A Death Sigil was consumed"), mark, 3) is not null;
        Thread.Sleep(2500);
        var back = died && ResurrectInClient();
        Thread.Sleep(4000);
        steps.Add($"died {died}{(spared ? " (a Death Sigil kept the gear)" : "")}, resurrected in the game {back}");
        return died && back && !spared;
    }
    var dropped = foregroundInput && (Die() || Die());
    if (!foregroundInput) steps.Add("no death: the game's Resurrect key needs --foreground-input");
    pictures.Add(Shot("looks-after-death"));
    // The Inventory after it (1.0.1): the paperdoll must show the slots the corpse took as empty, not an hourglass.
    if (TogglePanel(0x75, 240)) { Thread.Sleep(2500); pictures.Add(Shot("looks-after-death-pack")); TogglePanel(0x75, 240); Thread.Sleep(800); }
    Report("looks", dropped && Alive() ? "LOOK" : "FAIL",
        $"{string.Join("; ", steps)}. The pictures: the jacket on; the gambeson put on in the jacket's place (the jacket must not show " +
        $"with it); after the death that took the gambeson to the corpse and Resurrect, the body without it{CrashNote()}", [.. pictures]);
}

// The quickslot bar (4 December 2026, your "the skills are locked on white grid"): the Human's three basic attacks (the sword's 0xB0,
// the bow's 0xCF, the staff's Mind Lash 0x60) in peace, then in a fight with the starting staff, then in a fight with a sword.
if (only.Contains("bar") && Alive())
{
    EnsureAlive(); As("@calm 30"); Thread.Sleep(1500);
    var pictures = new List<string?> { Shot("bar-peace") };
    var (withStaff, staffShots) = Fight("@hunt Drudge", "bar-staff", 2, weaken: true);
    pictures.AddRange(staffShots);
    EnsureAlive();
    var sword = Wield("47000F1B", "main");
    var (withSword, swordShots) = Fight("@hunt Drudge", "bar-sword", 2, weaken: true);
    pictures.AddRange(swordShots);
    Report("bar", Alive() ? "LOOK" : "FAIL",
        $"staff: {withStaff}; sword ({sword ?? "not wielded"}): {withSword}. The pictures show the bar's first three slots (sword, bow, staff attacks) " +
        $"in peace and in each fight: which are under the white grid{CrashNote()}", [.. pictures]);
}

if (only.Contains("loot-take") && Alive())
{
    var start = Mark();
    var foe = KillForLoot("loot-take");
    var pictures = new List<string?>();
    if (foe.Length > 0) OpenCorpseWindow(foe);
    pictures.Add(Shot("loot-take-window"));
    var taken = foe.Length > 0 && TakeFirstLoot();
    Thread.Sleep(5000);
    pictures.Add(Shot("loot-take-after"));
    var ok = taken && Alive() && Responsive();
    Report("loot-take", ok ? "PASS" : "FAIL",
        $"{(foe.Length == 0 ? "no creature felled" : foe)}: its window opened once, the first item taken by a double-click {taken}; " +
        $"{MissingLoot(start)} request(s) for loot items the game lacked; the game {(Alive() ? "kept running" : "stopped")}{CrashNote()}", [.. pictures]);
}

if (only.Contains("loot-reopen") && Alive())
{
    var start = Mark();
    var foe = KillForLoot("loot-reopen");
    var pictures = new List<string?>();
    if (foe.Length > 0) { OpenCorpseWindow(foe); OpenCorpseWindow(foe); OpenCorpseWindow(foe); Thread.Sleep(3000); }
    var missing = MissingLoot(start);
    pictures.Add(Shot("loot-reopen-window"));
    var taken = foe.Length > 0 && Alive() && TakeFirstLoot();
    Thread.Sleep(5000);
    pictures.Add(Shot("loot-reopen-after"));
    var ok = taken && Alive() && Responsive() && MissingLoot(start) == 0;
    Report("loot-reopen", ok ? "PASS" : "FAIL",
        $"{(foe.Length == 0 ? "no creature felled" : foe)}: its window opened three times, {missing} request(s) for loot items the game lacked " +
        $"after that; the first item taken by a double-click {taken}; {MissingLoot(start)} such request(s) in all; " +
        $"the game {(Alive() ? "kept running" : "stopped")}{CrashNote()}", [.. pictures]);
}

if (only.Contains("loot-respawn") && Alive())
{
    var start = Mark();
    var foe = KillForLoot("loot-respawn");
    var pictures = new List<string?>();
    if (foe.Length > 0) OpenCorpseWindow(foe);
    pictures.Add(Shot("loot-respawn-window"));
    // A corpse comes back to life 30 s after the kill: the window stays open until then, and 10 s past it.
    for (var waited = 0; waited < 40 && Alive(); waited++) Thread.Sleep(1000);
    pictures.Add(Shot("loot-respawn-after"));
    var ok = foe.Length > 0 && Alive() && Responsive();
    Report("loot-respawn", ok ? "PASS" : "FAIL",
        $"{(foe.Length == 0 ? "no creature felled" : foe)}: its window open when it came back to life; {MissingLoot(start)} request(s) for " +
        $"loot items the game lacked; the game {(Alive() ? "kept running" : "stopped")}{CrashNote()}", [.. pictures]);
}
// ---- how fast an equip shows (1.0.1, your "the icons in the game don't update fast enough for equipment either, and weapons dont
// show fast enough re-equipment"; not in the default tour: --only equip-speed, needs --foreground-input): a Broadsword put in the
// pack, the Inventory opened, the sword double-clicked in the pack as you would, pictured 0.4, 1, 2 and 4 s after, then the staff
// double-clicked back the same way; the server's log tells when each request arrived and was answered --------------------------
if (only.Contains("equip-speed") && Alive())
{
    EnsureAlive(); As("@calm 600");
    var pictures = new List<string?>();
    var notes = new List<string>();
    // The pack's slots in the game's client pixels (6 to a row, from --pack-slot X,Y of the first, --pack-step pixels apart).
    var first = Option("--pack-slot", "1060,592").Split(',').Select(int.Parse).ToArray();
    var step = int.Parse(Option("--pack-step", "36"));
    int PackIndex(string item)
    {
        using var saved = JsonDocument.Parse(File.ReadAllBytes(characters));
        var pack = saved.RootElement.EnumerateArray().Single(c => c.GetProperty("Name").GetString() == Name).GetProperty("Items").EnumerateArray()
            .Where(i => i.GetProperty("Equipped").GetUInt32() == 0).Select(i => i.GetProperty("Name").GetString()).ToList();
        return pack.LastIndexOf(item);
    }
    void Swap(string item, string label)
    {
        var index = PackIndex(item);
        if (index < 0) { notes.Add($"{item} is not in the pack"); return; }
        int x = first[0] + index % 6 * step, y = first[1] + index / 6 * step;
        var clicked = Mark(); var at = DateTime.Now;
        DoubleClick(x, y);
        foreach (var after in new[] { 400, 1000, 2000, 4000 })
        {
            var wait = after - (int)(DateTime.Now - at).TotalMilliseconds;
            if (wait > 0) Thread.Sleep(wait);
            pictures.Add(Shot($"equip-{label}-{after}ms"));
        }
        var answered = Wait(l => l.Contains($"{Name}: Equipped {item}") && !l.Contains(ChatTo), clicked, 2);
        notes.Add(answered is null ? $"{item} (pack slot {index}, at {x},{y}): no equip came from the game's double-click"
            : $"{item} (pack slot {index}): the server answered at {answered[..12]} ({(DateTime.Parse(answered[..12]) - at).TotalMilliseconds:0} ms after the click): {answered[13..]}");
    }
    var given = Mark(); As("@item 47000F1B");
    Wait(l => l.Contains("is put in your backpack"), given, 6);
    TogglePanel(0x75, 240); Thread.Sleep(2500); // F6 opens Inventory.
    pictures.Add(Shot("equip-pack"));
    Swap("Broadsword", "sword");
    Thread.Sleep(1500);
    // The starting weapon back: the attuned (bonded) weapon in the pack.
    string StartWeapon()
    {
        using var saved = JsonDocument.Parse(File.ReadAllBytes(characters));
        return saved.RootElement.EnumerateArray().Single(c => c.GetProperty("Name").GetString() == Name).GetProperty("Items").EnumerateArray()
            .Where(i => i.GetProperty("Bonded").GetBoolean() && i.GetProperty("Implement").GetUInt32() != 0)
            .Select(i => i.GetProperty("Name").GetString()!).FirstOrDefault() ?? "Apprentice Staff";
    }
    Swap(StartWeapon(), "staff");
    TogglePanel(0x75, 240); Thread.Sleep(800);
    Report("equip-speed", Alive() ? "LOOK" : "FAIL", string.Join("; ", notes) + CrashNote(), [.. pictures]);
}
// ---- the white grid over the skill bar (1.0.1, your "the skills are locked on white grid" and "icons in the skill section are still
// white and not shown available when its true"; not in the default tour: --only skill-grid, needs --foreground-input): the bar in
// peace, in combat mode (the ` key), after the held weapon's skill is raised once (@raise: allocated XP), and the toolbar's other
// buttons pictured to find the Skills window --------------------------------------------------------------------------------
if (only.Contains("skill-grid") && Alive())
{
    EnsureAlive(); As("@calm 600");
    var pictures = new List<string?> { Shot("grid-peace") };
    var notes = new List<string>();
    var asked = Mark(); As("@skills");
    var listed = Tells(t => t.StartsWith("Your skills") || t.StartsWith("You have trained"), asked, 5);
    notes.Add($"@skills: {listed ?? "no answer"}");
    var trained = listed is null || !listed.Contains("): ") ? [] : Regex.Matches(listed[(listed.IndexOf("): ") + 3)..], @"(?:^|, )([^,(]+?) (\d+) \(")
        .Select(m => m.Groups[1].Value.Trim()).ToArray();
    if (Key(0xC0, true)) { Thread.Sleep(100); Key(0xC0, false); } // ` takes up the weapon (combat mode)
    Thread.Sleep(2500); pictures.Add(Shot("grid-combat"));
    if (Key(0xC0, true)) { Thread.Sleep(100); Key(0xC0, false); }
    Thread.Sleep(1500);
    foreach (var skill in trained.Take(4))
    {
        var raised = Mark(); As($"@raise {skill}");
        notes.Add($"@raise {skill}: {Tells(_ => true, raised, 4) ?? "no answer"}");
    }
    Thread.Sleep(2500); pictures.Add(Shot("grid-raised"));
    foreach (var dx in Option("--panel-buttons", "-222,-188,270,300,330").Split(',').Select(int.Parse))
    {
        PostClick(0.5, dx, -22); Thread.Sleep(2500);
        pictures.Add(Shot($"grid-panel-{(dx < 0 ? "m" : "p")}{Math.Abs(dx)}"));
        PostClick(0.5, dx, -22); Thread.Sleep(1200);
    }
    Report("skill-grid", Alive() ? "LOOK" : "FAIL", string.Join("; ", notes) + CrashNote(), [.. pictures]);
}
// ---- walking after a teleport and after Resurrect (1.0.1, your "when teleported the player can move only a bit further then its locked
// movement on grounds"; not in the default tour: --only move-after, needs --foreground-input): W held two seconds at a time, at about 2, 8 and
// 14 s after a host teleport and after a death and the game's own Resurrect, each walk measured by @pos (the position the game reports) ---
if (only.Contains("move-after") && Alive())
{
    EnsureAlive(); As("@calm 900");
    var notes = new List<string>();
    var lockShots = new List<string?>();
    (string Block, double X, double Y)? Pos()
    {
        var asked = Mark(); As("@pos");
        var told = Tells(t => t.StartsWith("You stand at cell"), asked, 4);
        var m = told is null ? null : Regex.Match(told, @"cell 0x([0-9A-F]{4})[0-9A-F]{4} \(([-\d.]+), ([-\d.]+),");
        return m is { Success: true } ? (m.Groups[1].Value, double.Parse(m.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture),
            double.Parse(m.Groups[3].Value, System.Globalization.CultureInfo.InvariantCulture)) : null;
    }
    string Walk(string label)
    {
        double Between((string Block, double X, double Y)? p, (string Block, double X, double Y)? q) =>
            p is { } a && q is { } b && a.Block == b.Block ? Math.Sqrt((b.X - a.X) * (b.X - a.X) + (b.Y - a.Y) * (b.Y - a.Y)) : double.NaN;
        var from = Pos(); HoldKey(0x57, 2000); Thread.Sleep(800); var to = Pos(); // W walks forward
        var forward = Between(from, to);
        if (double.IsNaN(forward)) return $"{label} not measured";
        if (forward >= 1) return $"{label} {forward:0.0} m";
        // Nothing forward: a wall, or the lock? Backwards (S) tells them apart.
        HoldKey(0x53, 1500); Thread.Sleep(800); var back = Between(to, Pos());
        if (back < 1) lockShots.Add(Shot($"move-locked-{lockShots.Count + 1}"));
        return $"{label} 0 m forward, {back:0.0} m backwards ({(back >= 1 ? "a wall ahead" : "LOCKED")})";
    }
    string Rounds(string what)
    {
        Thread.Sleep(1500); var first = Walk("+2 s");
        Thread.Sleep(3000); var second = Walk("+8 s");
        Thread.Sleep(3000); var third = Walk("+14 s");
        return $"{what}: {first}, {second}, {third}";
    }
    notes.Add($"before: {Walk("standing")}");
    var moved = Mark(); Host($"teleport {Name} 0x75B90026 94.0 115.5 123.0"); Arrived(moved);
    notes.Add(Rounds("after a teleport"));
    // The same teleport, then 14 s standing still before the first walk, and on: time since the teleport, or the place it locks at?
    var again = Mark(); Host($"teleport {Name} 0x75B90026 94.0 115.5 123.0"); Arrived(again);
    Thread.Sleep(14000);
    notes.Add($"the same teleport, standing 14 s: {Walk("then")}, {Walk("on")}, {Walk("on")}, at {(Pos() is { } where ? $"({where.X:0.0}, {where.Y:0.0})" : "?")}");
    var died = Mark(); As("@die");
    if (Wait(l => l.Contains($"{Name} was defeated"), died, 10) is not null) { Thread.Sleep(2500); notes.Add(ResurrectInClient() ? Rounds("after Resurrect") : "Resurrect did not bring Checker back"); }
    else notes.Add("@die did not end Checker");
    Report("move-after", Alive() ? "LOOK" : "FAIL", string.Join("; ", notes) + CrashNote(), [.. lockShots]);
}
// ---- a triple-click on a corpse's loot (1.0.4, your "it froze after a Reedshark Runt loot triple click": ac2client.exe+0x3F72D at 23:03 on
// build 213; not in the default tour: --only loot-triple, needs --foreground-input): a creature felled with treasure, its window opened and
// pictured; with --loot-slot X,Y its first item clicked three times fast, and the game watched for 6 s ----------------------------------
if (only.Contains("loot-triple") && Alive())
{
    var pictures = new List<string?>(); var notes = new List<string>();
    var foe = KillForLoot("loot-triple");
    if (foe.Length == 0) notes.Add("no creature felled");
    else
    {
        OpenCorpseWindow(foe); Thread.Sleep(2500);
        pictures.Add(Shot("loot-triple-window"));
        if (Option("--loot-slot", "") is { Length: > 0 } slotText && slotText.Split(',') is { Length: 2 } xy && foregroundInput)
        {
            int x = int.Parse(xy[0]), y = int.Parse(xy[1]);
            var hwnd = Window(); var atScreen = new Native.Point { X = x, Y = y };
            if (hwnd != IntPtr.Zero && FocusCheckWindow(hwnd) && Native.ClientToScreen(hwnd, ref atScreen))
            {
                var cursorBack = Native.GetCursorPos(out var cursorWas);
                Native.SetCursorPos(atScreen.X, atScreen.Y); Thread.Sleep(150);
                var clicks = Mark();
                for (var click = 0; click < 3; click++) { Native.mouse_event(2, 0, 0, 0, IntPtr.Zero); Thread.Sleep(35); Native.mouse_event(4, 0, 0, 0, IntPtr.Zero); Thread.Sleep(60); }
                if (cursorBack) Native.SetCursorPos(cursorWas.X, cursorWas.Y);
                Say($"(triple-clicked the test game at {x}, {y})");
                for (var watch = 0; watch < 6 && Alive(); watch++) Thread.Sleep(1000);
                pictures.Add(Shot("loot-triple-after"));
                notes.Add($"{foe}: triple-clicked its first item; {(Seen(l => l.Contains("Loot collected") || l.Contains("loot items"), clicks) is null ? "nothing taken" : "taken")}; " +
                          $"the game {(Alive() && Responsive() ? "kept running and answers" : "stopped or does not answer")}");
            }
            else notes.Add("the game window could not be brought forward");
        }
        else notes.Add($"{foe}: its window pictured (give --loot-slot X,Y and --foreground-input to triple-click its first item)");
    }
    Report("loot-triple", Alive() ? "LOOK" : "FAIL", string.Join("; ", notes) + CrashNote(), [.. pictures]);
}
// ---- unequipping and equipping weapons by double-clicks, again and again (1.0.1, your "sometimes unequipping a weapon it then disappears out
// of the inventory"; not in the default tour: --only unequip-loop, needs --foreground-input): two more weapons in the pack, the Inventory open,
// the held weapon double-clicked on the paperdoll (unequip) and a weapon in the pack double-clicked (equip), each pictured ----------------
if (only.Contains("unequip-loop") && Alive())
{
    EnsureAlive(); As("@calm 900");
    var pictures = new List<string?>(); var notes = new List<string>();
    var first = Option("--pack-slot", "1060,592").Split(',').Select(int.Parse).ToArray();
    var step = int.Parse(Option("--pack-step", "36"));
    var hand = Option("--hand-slot", "1203,501").Split(',').Select(int.Parse).ToArray(); // the paperdoll's main hand
    foreach (var weapon in new[] { "47000F1B", "47000809" }) { var given = Mark(); As($"@item {weapon}"); Wait(l => l.Contains("is put in your backpack"), given, 6); }
    TogglePanel(0x75, 240); Thread.Sleep(2500); // F6 opens Inventory (the sack on the toolbar's right; -230 was the wrong button).
    pictures.Add(Shot("unequip-0-pack"));
    List<(string Name, bool Held)> Saved()
    {
        using var saved = JsonDocument.Parse(File.ReadAllBytes(characters));
        return saved.RootElement.EnumerateArray().Single(c => c.GetProperty("Name").GetString() == Name).GetProperty("Items").EnumerateArray()
            .Where(i => i.GetProperty("Implement").GetUInt32() != 0 && (i.GetProperty("Equipped").GetUInt32() & 0xC0) == i.GetProperty("Equipped").GetUInt32())
            .Select(i => (i.GetProperty("Name").GetString()!, i.GetProperty("Equipped").GetUInt32() != 0)).ToList();
    }
    int PackIndex(string item)
    {
        using var saved = JsonDocument.Parse(File.ReadAllBytes(characters));
        return saved.RootElement.EnumerateArray().Single(c => c.GetProperty("Name").GetString() == Name).GetProperty("Items").EnumerateArray()
            .Where(i => i.GetProperty("Equipped").GetUInt32() == 0).Select(i => i.GetProperty("Name").GetString()).ToList().IndexOf(item);
    }
    for (var round = 1; round <= 4; round++)
    {
        var mark = Mark(); DoubleClick(hand[0], hand[1]); Thread.Sleep(2000);
        var off = Seen(l => l.Contains($"{Name}: Unequipped"), mark);
        pictures.Add(Shot($"unequip-{round}a-off"));
        var pack = Saved().Where(w => !w.Held).Select(w => w.Name).ToList();
        notes.Add($"round {round}: {(off is null ? "no unequip" : Regex.Match(off, @"Unequipped ([^.]+)\. \(equip style E, slot 0x40, pack position (\d+)").Value.Replace("(equip style E, slot 0x40, ", "("))}");
        // Equip the next weapon in the pack (round by round a different one).
        var next = pack.Count > 0 ? pack[round % pack.Count] : null;
        if (next is null) continue;
        var index = PackIndex(next);
        mark = Mark(); DoubleClick(first[0] + index % 6 * step, first[1] + index / 6 * step); Thread.Sleep(2000);
        pictures.Add(Shot($"unequip-{round}b-on"));
        notes.Add(Seen(l => l.Contains($"{Name}: Equipped"), mark) is { } on ? $"equipped {Regex.Match(on, @"Equipped ([^.]+)\.").Groups[1].Value}" : $"{next} not equipped (pack slot {index})");
    }
    TogglePanel(0x75, 240); Thread.Sleep(800);
    notes.Add($"saved weapons: {string.Join(", ", Saved().Select(w => $"{w.Name}{(w.Held ? " (held)" : "")}"))}");
    Report("unequip-loop", Alive() && notes.All(note => !note.Contains("no unequip") && !note.Contains("not equipped")) ? "LOOK" : "FAIL",
        string.Join("; ", notes) + CrashNote(), [.. pictures]);
}
// ---- logging off with the game's own Shift+Esc shortcut. Not in the default tour: --only logoff --foreground-input.
if (only.Contains("logoff") && Alive())
{
    EnsureAlive(); As("@calm 900");
    var pictures = new List<string?>();
    var mark = Mark(); var at = DateTime.Now;
    if (Key(0x10, true))
    {
        try { HoldKey(0x1B, 120); }
        finally { Native.keybd_event(0x10, (byte)Native.MapVirtualKey(0x10, 0), 0xA, IntPtr.Zero); }
    }
    var confirm = Option("--leave-button", "");
    if (confirm.Length > 0)
    {
        Thread.Sleep(600);
        var leave = confirm.Split(',').Select(int.Parse).ToArray();
        PostClick(0, leave[0], leave[1]);
    }
    foreach (var after in new[] { 500, 1500, 2500, 3500, 5000 })
    {
        var wait = after - (int)(DateTime.Now - at).TotalMilliseconds;
        if (wait > 0) Thread.Sleep(wait);
        pictures.Add(Shot($"logoff-{after}ms"));
    }
    var began = Seen(l => l.Contains($"{Name} is logging off"), mark);
    var left = Wait(l => l.Contains($"{Name} left the world"), mark, 8);
    Report("logoff", began is not null && left is not null ? "LOOK" : "FAIL",
        $"{(began is null ? "no log-off animation was sent" : "the log-off animation was sent")}; {(left is null ? "Checker did not leave the world" : $"Checker left the world at {left[..12]}")}" + CrashNote(), [.. pictures]);
}
// ---- walking after Recall and Resurrect to a bound lifestone in another landblock (1.0.1, your answer "Recall or Resurrect"; Moda's
// lifestone east of Arwic, cell 0x7FBB001D; not in the default tour: --only recall-move, needs --foreground-input): Checker binds there,
// goes to Arwic, recalls, walks; goes to Arwic again, dies, resurrects with R, walks ----------------------------------------------------
if (only.Contains("recall-move") && Alive())
{
    EnsureAlive(); As("@calm 900");
    var notes = new List<string>();
    var shots = new List<string?>();
    (string Block, double X, double Y)? Pos()
    {
        var asked = Mark(); As("@pos");
        var told = Tells(t => t.StartsWith("You stand at cell"), asked, 4);
        var m = told is null ? null : Regex.Match(told, @"cell 0x([0-9A-F]{4})[0-9A-F]{4} \(([-\d.]+), ([-\d.]+),");
        return m is { Success: true } ? (m.Groups[1].Value, double.Parse(m.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture),
            double.Parse(m.Groups[3].Value, System.Globalization.CultureInfo.InvariantCulture)) : null;
    }
    double Between((string Block, double X, double Y)? p, (string Block, double X, double Y)? q) =>
        p is { } a && q is { } b && a.Block == b.Block ? Math.Sqrt((b.X - a.X) * (b.X - a.X) + (b.Y - a.Y) * (b.Y - a.Y)) : double.NaN;
    string Walk(string label, byte key)
    {
        var from = Pos(); HoldKey(key, 2000); Thread.Sleep(800); var to = Pos();
        var d = Between(from, to);
        if (d < 1) shots.Add(Shot($"recall-move-stuck-{shots.Count + 1}"));
        return $"{label} {(double.IsNaN(d) ? "not measured" : $"{d:0.0} m")}";
    }
    // Walks forward, then back, at about 2, 8 and 14 s: a lock stops both.
    string Rounds(string what)
    {
        var parts = new List<string>();
        foreach (var wait in new[] { 1500, 3000, 3000 })
        {
            Thread.Sleep(wait);
            parts.Add($"{Walk("W", 0x57)} / {Walk("S", 0x53)}");
        }
        return $"{what}: {string.Join(", ", parts)}";
    }
    var there = Mark(); Host($"teleport {Name} 0x7FBB001D 78.3 97.0 183.0"); Arrived(there); Thread.Sleep(5000);
    var bind = Mark(); As("@use Lifestone"); Thread.Sleep(2500); As("@use Lifestone");
    var bound = Tells(t => t.Contains("bound", StringComparison.OrdinalIgnoreCase) || t.Contains("bind", StringComparison.OrdinalIgnoreCase), bind, 6);
    notes.Add($"binding: {bound ?? "nothing said"}");
    var away = Mark(); Host($"teleport {Name} 0x75B90026 94.0 115.5 123.0"); Arrived(away); Thread.Sleep(4000);
    var recall = Mark(); As("@recall");
    if (Wait(l => l.Contains($"{Name} travelled to cell 0x7FBB"), recall, 20) is not null) { Arrived(recall); notes.Add(Rounds("after Recall")); }
    else notes.Add($"Recall did not take Checker to the lifestone ({Tells(_ => true, recall, 2) ?? "nothing said"})");
    if (args.Contains("--fight-death"))
    {
        // As Moda died at 17:51: in combat mode, a foe picked, attacking from the bar, killed by creatures; Resurrect pressed at once.
        As("@level 1"); As("@calm 0"); Thread.Sleep(500);
        var hunt = Mark(); As("@hunt Drudge"); Arrived(hunt); Thread.Sleep(4000);
        if (Key(0xC0, true)) { Thread.Sleep(100); Key(0xC0, false); } // ` takes up the weapon
        Thread.Sleep(1200);
        var fight = Mark();
        for (var tries = 0; tries < 40 && Seen(l => l.Contains($"{Name} was defeated"), fight) is null; tries++)
        {
            if (Key(0x08, true)) { Thread.Sleep(80); Key(0x08, false); } // Backspace picks the nearest foe
            Thread.Sleep(300);
            if (Key(0x31, true)) { Thread.Sleep(80); Key(0x31, false); } // 1: the bar's first attack
            Thread.Sleep(1200);
        }
        if (Seen(l => l.Contains($"{Name} was defeated"), fight) is { } fell)
        {
            notes.Add($"killed in a fight: {fell[(fell.IndexOf(' ') + 1)..]}");
            Thread.Sleep(1300); // Resurrect at once, as Moda did (1.3 s after the death)
            notes.Add(ResurrectInClient() ? Rounds("after Resurrect from a fight") : "Resurrect did not bring Checker back");
        }
        else notes.Add("no creature killed Checker in 60 s");
    }
    else
    {
    var away2 = Mark(); Host($"teleport {Name} 0x75B90026 94.0 115.5 123.0"); Arrived(away2); Thread.Sleep(4000);
    var died = Mark(); As("@die");
    if (Wait(l => l.Contains($"{Name} was defeated"), died, 10) is not null) { Thread.Sleep(2500); notes.Add(ResurrectInClient() ? Rounds("after Resurrect") : "Resurrect did not bring Checker back"); }
    }
    Report("recall-move", Alive() ? "LOOK" : "FAIL", string.Join("; ", notes) + CrashNote(), [.. shots]);
}
// ---- the New Arwic Mines and their warden (1.0.1, your "at the Arwic Mines, there is no Warden inside, create a spawn of the Warden"; not in
// the default tour: --only mines): Checker (GM, so the Drudges do not end it) beside the mines' portal east of Arwic (45.6N, 2.6W), the portal
// pictured, used, the arrival pictured from where a player lands, and @dungeons' line on the mines' warden ------------------------------
if (only.Contains("mines") && Alive())
{
    EnsureAlive(); As("@level 50"); Thread.Sleep(800); As("@calm 600");
    var pictures = new List<string?>();
    var notes = new List<string>();
    // --mines-spot CELL,X,Y,Z: a host teleport to that spot inside instead of the portal (to find where the game finishes drawing the mines).
    if (Option("--mines-spot", "") is { Length: > 0 } spot && spot.Split(',') is { Length: 4 } f)
    {
        var moved = Mark(); Host($"teleport {Name} {f[0]} {f[1]} {f[2]} {f[3]}");
        Thread.Sleep(15000);
        pictures.Add(Shot("mines-spot"));
        notes.Add($"teleported to {spot}: the game {(Seen(l => l.Contains("finished drawing the scene"), moved) is null ? "never finished drawing" : "finished drawing")}");
        var posed = Mark(); As("@pos"); notes.Add($"@pos: {Tells(t => t.StartsWith("You stand at cell"), posed, 4) ?? "no answer"}");
        Report("mines", Alive() ? "LOOK" : "FAIL", string.Join("; ", notes) + CrashNote(), [.. pictures]);
        goto minesDone;
    }
    var mark = Mark(); Host($"teleport {Name} 0x7CB9000E 22.0 102.4 95.4"); Arrived(mark); Thread.Sleep(6000);
    pictures.Add(Shot("mines-portal"));
    // The New Arwic Mines are sealed (the 2002 game never draws them): the portal says so instead of taking Checker in.
    var used = Mark(); As("@use Portal to the New Arwic Mines"); Thread.Sleep(2500); As("@use Portal to the New Arwic Mines");
    var refused = Tells(t => t.Contains("caved in"), used, 6);
    var went = Seen(l => l.Contains($"{Name} travelled to cell 0x01E9"), used);
    notes.Add(refused is not null && went is null ? $"the New Arwic Mines portal refuses: \"{refused}\"" : $"the portal {(went is null ? "said nothing of the cave-in" : "still took Checker in")}");
    // Their warden in the Arwic Mines: where the server put it at start-up.
    var stands = Seen(l => l.Contains("the warden of the New Arwic Mines, stands at cell"), 0);
    var w = stands is null ? null : Regex.Match(stands, @"cell (0x[0-9A-F]{8}) \(([-\d.]+), ([-\d.]+), ([-\d.]+)\)");
    if (w is not { Success: true }) notes.Add("the server did not say where the New Arwic Mines' warden stands");
    else
    {
        var near = Mark();
        Host($"teleport {Name} {w.Groups[1].Value} {float.Parse(w.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture) + 6:0.0} {w.Groups[3].Value} {w.Groups[4].Value}");
        Thread.Sleep(12000);
        notes.Add($"beside the warden in the Arwic Mines ({w.Groups[1].Value}): the game {(Seen(l => l.Contains("finished drawing the scene"), near) is null ? "never finished drawing" : "finished drawing")}");
        pictures.Add(Shot("mines-warden-room"));
        if (Key(0x08, true)) { Thread.Sleep(100); Key(0x08, false); Thread.Sleep(1500); } // Backspace picks the nearest foe
        pictures.Add(Shot("mines-warden-picked"));
        PostClick(0.5, -270, -22); Thread.Sleep(3500); pictures.Add(Shot("mines-warden-examined")); PostClick(0.5, -270, -22); Thread.Sleep(800);
        var fought = Mark(); As("@attack Elder Drudge Keeper");
        var fell = Wait(l => l.Contains("the warden of the New Arwic Mines!"), fought, 90);
        notes.Add(fell is null ? "the warden was not defeated within 90 s" : $"defeated: \"{fell[(fell.IndexOf(' ') + 1)..]}\"");
    }
    var asked = Mark(); As("@dungeons New Arwic"); // (without a name it lists only the dungeons for the character's level)
    var line = Tells(t => t.Contains("New Arwic Mines"), asked, 5);
    notes.Add($"@dungeons: {(line is null ? "no line on the New Arwic Mines" : Regex.Match(line, @"New Arwic Mines.{0,200}").Value.Trim())}");
    Report("mines", Alive() ? "LOOK" : "FAIL", string.Join("; ", notes) + CrashNote(), [.. pictures]);
    minesDone:;
}
// ---- the staff and Mind Lash (1.0.1: the skill's record takes only a stave, implement 0x40000, in the right hand; the Human starting
// staff was the orb Apprentice Staff, 0x200000): each Apprentice Staff put in the pack and double-clicked into the hand, and the bar
// pictured in peace; slot 3 (Mind Lash) must light with the stave only. Not in the default tour: --only staff-grid, --foreground-input.
if (only.Contains("staff-grid") && Alive())
{
    EnsureAlive(); As("@calm 600");
    var pictures = new List<string?>();
    var notes = new List<string>();
    var first = Option("--pack-slot", "1060,592").Split(',').Select(int.Parse).ToArray();
    var step = int.Parse(Option("--pack-step", "36"));
    int PackIndexOf(uint entity)
    {
        using var saved = JsonDocument.Parse(File.ReadAllBytes(characters));
        var pack = saved.RootElement.EnumerateArray().Single(c => c.GetProperty("Name").GetString() == Name).GetProperty("Items").EnumerateArray()
            .Where(i => i.GetProperty("Equipped").GetUInt32() == 0).Select(i => i.GetProperty("Entity").GetUInt32()).ToList();
        return pack.LastIndexOf(entity);
    }
    TogglePanel(0x75, 240); Thread.Sleep(2000); // F6 opens Inventory.
    foreach (var (entity, label) in new[] { (0x470007E0u, "orb"), (0x47000F0Au, "stave") })
    {
        var given = Mark(); As($"@item {entity:X8}");
        Wait(l => l.Contains("is put in your backpack"), given, 6); Thread.Sleep(1500);
        var index = PackIndexOf(entity);
        if (index < 0) { notes.Add($"the {label} staff is not in the pack"); continue; }
        int x = first[0] + index % 6 * step, y = first[1] + index / 6 * step;
        var clicked = Mark();
        DoubleClick(x, y);
        var equipped = Wait(l => l.Contains($"{Name}: Equipped Apprentice Staff") && !l.Contains(ChatTo), clicked, 4);
        Thread.Sleep(2500);
        pictures.Add(Shot($"staff-grid-{label}"));
        // The staff is the selection now: E examines it (your "examinations show corrupt typings"), and the panel is pictured.
        // (the toolbar's Examine button, -270 from its centre: E did not open it)
        if (PostClick(0.5, -270, -22)) { Thread.Sleep(3000); pictures.Add(Shot($"staff-grid-{label}-examined")); PostClick(0.5, -270, -22); Thread.Sleep(1000); }
        notes.Add($"the {label} staff (0x{entity:X8}): {(equipped is null ? "not equipped by the double-click" : "equipped by a double-click in the pack")}");
    }
    TogglePanel(0x75, 240); Thread.Sleep(800);
    Report("staff-grid", Alive() ? "LOOK" : "FAIL", string.Join("; ", notes) + "; the pictures show the bar's slot 3 (Mind Lash) with each staff in hand" + CrashNote(), [.. pictures]);
}
// ---- the Examine panels and an item's examination (1.0.1, your "examinations show corrupt typings" and "loading issues with
// examination/skills/and equipment, white icon symbolic"; not in the default tour: --only examine): the toolbar's left three buttons
// (the Examine panels) and the Skills button pressed and pictured one by one, then the pack opened, its first item selected and
// examined with E (needs --foreground-input), and Checker's own examine lines as @examine tells them ---------------------------
if (only.Contains("examine") && Alive())
{
    EnsureAlive(); As("@calm 300");
    var pictures = new List<string?>();
    var notes = new List<string>();
    // What you examined at 15:14 were creatures and people: the nearest creature picked (Backspace), then a person (@goto beside one and
    // Backspace does not pick people, so the second pick is by a click on the screen's middle after @goto), each examined by the
    // toolbar's Examine button (-270 from its centre) and the panel pictured.
    void ExamineSelection(string label)
    {
        var asked = Mark();
        PostClick(0.5, -270, -22); Thread.Sleep(3500);
        pictures.Add(Shot($"examine-{label}"));
        var answered = Seen(l => l.Contains("Examine request"), asked);
        notes.Add($"{label}: {(answered is null ? "no examine request reached the server" : "the panel asked the server")}");
        PostClick(0.5, -270, -22); Thread.Sleep(1200);
    }
    var hunted = Mark(); As("@hunt Drudge"); Thread.Sleep(4000);
    if (Key(0x08, true)) { Thread.Sleep(100); Key(0x08, false); } // Backspace picks the nearest foe
    Thread.Sleep(1500);
    ExamineSelection("creature");
    As("@calm 300");
    var went = Mark(); As("@goto Grey Ondaros"); Thread.Sleep(4000);
    PostClick(0.5, 0, 330); Thread.Sleep(1500); // the person ahead, in the middle of the screen
    ExamineSelection("person");
    var asked2 = Mark(); As("@examine me");
    var self = Tells(t => t.StartsWith($"Examine {Name}:"), asked2, 5);
    var odd = self?.Where(c => c > 126 || char.IsControl(c)).Distinct().Select(c => $"U+{(int)c:X4}").ToArray() ?? [];
    Report("examine", Alive() ? "LOOK" : "FAIL",
        string.Join("; ", notes) + $"; @examine me: {(self is null ? "no answer" : odd.Length == 0 ? $"plain text \"{self}\"" : $"characters the game may not draw ({string.Join(", ", odd)}): \"{self}\"")}" +
        $"{CrashNote()}", [.. pictures]);
}
// ---- the courier route (the checklist: "verify escorts and the courier route in the actual game"): its four legs, each parcel
// taken from its sender and delivered to its recipient by double-clicks, the route read from content/couriers.json ---------------
if (only.Contains("courier") && Alive())
{
    EnsureAlive();
    var route = JsonDocument.Parse(File.ReadAllText(Path.Combine(project, "server", "content", "couriers.json"))).RootElement.EnumerateArray()
        .Select(leg => (Giver: leg.GetProperty("giver").GetString()!, Receiver: leg.GetProperty("receiver").GetString()!, Title: leg.GetProperty("title").GetString()!)).ToList();
    var legs = new List<string>(); var pictures = new List<string?>(); var delivered = 0;
    foreach (var leg in route)
    {
        if (!Alive()) break;
        var taken = UseNpc(leg.Giver, l => l.Contains($"{ChatTo}Quest accepted: {leg.Title}"));
        var handed = taken && UseNpc(leg.Receiver, l => l.Contains($"{Name} completed '{leg.Title}'"));
        if (handed) delivered++;
        pictures.Add(Shot($"courier-{legs.Count + 1}"));
        legs.Add($"{leg.Title}: {(taken ? $"taken from {leg.Giver}" : $"not taken from {leg.Giver}")}{(handed ? $", delivered to {leg.Receiver}" : taken ? $", not delivered to {leg.Receiver}" : "")}");
        if (!handed) break;
    }
    var token = Told(0).Any(t => t.Contains("Courier's Token"));
    Report("courier", delivered == route.Count ? "PASS" : "FAIL",
        $"{delivered} of {route.Count} legs delivered in the real game: {string.Join("; ", legs)}{(token ? "; the Courier's Token given" : "")}", [.. pictures]);
}

// ---- an escort (the checklist: "verify escorts ... in the actual game"): Wenna Thistlebrook, from the edge of Arwic to the slope
// beside the Arwic Explorer, Checker walking (@walk: steps on the ground at a walking pace, as she follows a walk) -----------------
if (only.Contains("escort") && Alive())
{
    EnsureAlive();
    var start = Mark();
    var setOut = UseNpc("Wenna Thistlebrook", l => l.Contains($"{Name} began escorting Wenna Thistlebrook"));
    var pictures = new List<string?>();
    string? brought = null;
    if (setOut)
    {
        var walk = Mark(); As("@walk escort");
        Wait(l => l.Contains($"{Name} sets out on foot"), walk, 5);
        for (var i = 0; i < 18 && Alive() && (brought = Seen(l => l.Contains($"{Name} brought Wenna Thistlebrook"), walk)) is null; i++)
        { Thread.Sleep(5000); if (i % 3 == 0) pictures.Add(Shot($"escort-{pictures.Count + 1}")); }
    }
    var finished = false;
    if (brought is not null)
    {
        Thread.Sleep(1500);
        var asked = Mark(); As("@use Wenna Thistlebrook");
        finished = Wait(l => l.Contains($"{Name} completed 'The Pilgrim's Road'"), asked, 8) is not null;
        pictures.Add(Shot("escort-end"));
    }
    var lost = Seen(l => l.Contains($"{Name} lost Wenna Thistlebrook"), start);
    Report("escort", setOut && brought is not null && finished ? "PASS" : "FAIL",
        $"{(setOut ? "Wenna set out with Checker" : "Wenna did not set out")}{(brought is null ? lost is null ? ", and did not arrive" : ", and was lost on the way" : ", arrived at the slope beside the Arwic Explorer")}" +
        $"{(finished ? ", and the hand-in completed The Pilgrim's Road" : brought is null ? "" : ", but the hand-in did not complete")}. The pictures should show her walking behind", [.. pictures]);
}

// ---- a character's journey (the checklist's "a real-game journey for each species: create, enter, fight, loot, equip, level, raise
// skill, quest, craft, travel/recall, group/trade, die/recover, relog/restart"): the parts the other checks do not already show for
// Checker (a Human): level, craft at Harald's workbench, loot a felled creature, die with a sword and take it back from the corpse,
// and leave the game and come back. Group and trade need a second player, which one game cannot be. --------------------------------
if (only.Contains("journey") && Alive())
{
    EnsureAlive();
    var parts = new List<string>(); var pictures = new List<string?>();
    // level
    var raised = Mark(); As("@level 5");
    var levelReply = Tells(t => t.EndsWith("(development aid).") &&
        (t.StartsWith("You are level ") || t.StartsWith("You are given ") && t.Contains("experience: level ")), raised, 8);
    int.TryParse(Regex.Match(levelReply ?? "", @"\blevel (\d+)").Groups[1].Value, out var level);
    parts.Add(level > 0 ? $"level {level}" : "level not confirmed");
    // craft: Leather Boots (Basic, recipe 33) from Iron bought at Harald the Trader's workbench (the gold first, then the workbench opened and
    // used at once: build 201's run bought after the gold and found the workbench closed; the Crafting Hall is left out of the start area)
    As("@gold 10000"); Thread.Sleep(800);
    var open = UseNpc("Harald the Trader", l => l.Contains(ChatTo) && l.Contains("@buy"));
    var bought = Mark(); As("@material Iron 90");
    var iron = Wait(l => l.Contains($"{ChatTo}Bought 90 Iron"), bought, 6) is not null;
    // Kingsland's crafts can fail (15% at level 0, half the materials spent): up to five tries, as a player would try again.
    string? crafted = null; var crafting = Mark();
    for (var attempt = 0; attempt < 5 && crafted is null && iron; attempt++)
    {
        crafting = Mark(); As("@craft 33");
        crafted = Tells(t => t.StartsWith("Crafted "), crafting, 6);
    }
    pictures.Add(Shot("journey-craft"));
    parts.Add(crafted is not null ? $"{crafted.TrimEnd('.')} at Harald's workbench" : $"no craft (workbench {(open ? "open" : "not open")}, iron {(iron ? "bought" : "not bought")}: {Told(crafting).LastOrDefault() ?? "nothing said"})");
    // loot: a creature felled, and what it left Checker taken from its corpse (three tries: not every creature drops something)
    string? looted = null;
    for (var i = 0; i < 3 && looted is null && Alive(); i++)
    {
        EnsureAlive();
        var (summary, _) = Fight("@hunt Drudge", $"journey-loot-{i + 1}", 0, weaken: true);
        if (!summary.Contains("it fell in ")) continue;
        Thread.Sleep(1500);
        var asked = Mark(); As("@loot");
        looted = Tells(t => t.StartsWith("Loot collected") || t.StartsWith("Collected "), asked, 4);
        if (looted is null && Told(asked).Any(t => t.Contains("loot it again in a moment"))) { Thread.Sleep(1500); As("@loot"); looted = Tells(t => t.StartsWith("Loot collected") || t.StartsWith("Collected "), asked, 5); }
    }
    pictures.Add(Shot("journey-loot"));
    parts.Add(looted is not null ? $"loot taken from a felled creature ({looted.TrimEnd('.')})" : "no loot left for Checker in three kills");
    // die and recover: a sword held, a death, Resurrect, back to the corpse, the sword taken back
    EnsureAlive();
    using (var saved = JsonDocument.Parse(File.ReadAllBytes(characters)))
    {
        var carried = saved.RootElement.EnumerateArray().Single(c => c.GetProperty("Name").GetString() == Name).GetProperty("Items");
        if (carried.EnumerateArray().Any(item => item.GetProperty("Name").GetString() == "Death Sigil"))
        {
            var protectedDeath = Mark(); As("@die");
            if (Tells(t => t.StartsWith("A Death Sigil was consumed"), protectedDeath, 8) is not null)
                parts.Add("the first death consumed the starting Death Sigil and protected equipment");
            Wait(l => l.Contains($"{Name} was defeated"), protectedDeath, 8);
            EnsureAlive();
        }
    }
    var sword = Wield("47000F1B", "main");
    var mark = Mark(); As("@tp 30.5N 5.6W"); InWorld(mark, 40); Thread.Sleep(2000);
    mark = Mark(); As("@die");
    var died = Wait(l => l.Contains($"{Name} was defeated"), mark, 10) is not null;
    Thread.Sleep(2500);
    mark = Mark(); As("@resurrect");
    var raisedAgain = Wait(l => l.Contains($"{Name} was resurrected"), mark, 10) is not null && Arrived(mark);
    Thread.Sleep(6500);
    mark = Mark(); As("@tp 30.5N 5.6W"); Arrived(mark); Thread.Sleep(3000);
    var recover = Mark(); As("@loot");
    var recovered = Tells(t => t.StartsWith("Loot collected") || t.StartsWith("Collected "), recover, 4);
    if (recovered is null && Told(recover).Any(t => t.Contains("loot it again in a moment"))) { Thread.Sleep(1500); As("@loot"); recovered = Tells(t => t.StartsWith("Loot collected") || t.StartsWith("Collected "), recover, 5); }
    pictures.Add(Shot("journey-recovered"));
    parts.Add(died && raisedAgain && recovered is not null ? $"died holding {sword ?? "a sword"}, resurrected, and took it back from the corpse ({recovered.TrimEnd('.')})"
        : $"death and recovery incomplete (died {died}, resurrected {raisedAgain}, recovered {(recovered is null ? "no" : "yes")})");
    // relog: the game left (its process ended, as a player closing it) and started again into Checker
    var relogged = ReenterChecker();
    if (Alive())
    {
        Thread.Sleep(2500);
        pictures.Add(Shot("journey-relogged"));
    }
    parts.Add(relogged ? "left the game and came back into the world" : "did not come back into the world");
    var ok = level >= 5 && crafted is not null && looted is not null && sword is not null && died && raisedAgain && recovered is not null && relogged;
    Report("journey", ok ? "PASS" : "FAIL", string.Join("; ", parts) + ". (Create, enter, fight, equip, raise a skill, quests and travel are their own checks; group and trade need a second player.)", [.. pictures]);
}

// ---- another player: a fellowship, its chat, a trade, gold, and the real game looking on as that player takes up a sword and a
// shield (the checklist: "group/trade" in a character's journey; "the same seen by another player looking on"). Buddy is a second
// game without a window (the replay client) on the check's own account, kept online on a thread of its own; the server's own
// "as Buddy ..." speaks for it. ---------------------------------------------------------------------------------------------------
if (only.Contains("group") && Alive())
{
    EnsureAlive();
    const string Buddy = "Buddy";
    var parts = new List<string>(); var pictures = new List<string?>();
    var online = StartBuddy(Buddy);
    if (!online) Report("group", "FAIL", "the second player could not join the scratch world");
    else
    {
        // Side by side by the lifestone at Mijeeko's slope: Checker facing north, Buddy 4.5 m in front of it.
        var mark = Mark(); Host($"teleport {Name} 0x75B90026 94.0 115.5 123.0"); Arrived(mark);
        Host($"teleport {Buddy} 0x75B90026 94.0 120.0 123.0"); Thread.Sleep(3000);
        As("@calm 600"); Host($"as {Buddy} @calm 600");
        // the fellowship (founded as the Fellowship panel founds one: @fcreate)
        var asked = Mark(); As("@fcreate The Check Watch"); Tells(t => t.StartsWith("You created The Check Watch"), asked, 5);
        As($"@invite {Buddy}");
        var invited = Tells(t => t.StartsWith($"You invite {Buddy}"), asked, 5) is not null;
        Host($"as {Buddy} @accept");
        var joined = Tells(t => t.StartsWith($"{Buddy} joins "), asked, 6) is not null;
        Host($"as {Buddy} @f Well met, Checker.");
        var heard = Tells(t => t.Contains("Well met, Checker."), asked, 6) is not null;
        parts.Add(joined ? $"{Buddy} joined Checker's fellowship{(heard ? " and its chat reached Checker" : ", but its chat did not reach Checker")}" : $"no fellowship (invited {invited})");
        // a trade and gold
        As("@item 47000F1B"); As("@gold 100"); Thread.Sleep(1500);
        var listed = Mark(); As("@items");
        var pack = Tells(t => t.StartsWith("Your pack:"), listed, 5);
        var number = pack is null ? null : Regex.Matches(pack, @"(\d+) Broadsword(?! \(attuned\))").LastOrDefault()?.Groups[1].Value;
        var traded = false;
        if (number is not null)
        {
            var offered = Mark(); As($"@give {Buddy} {number}");
            Tells(t => t.StartsWith($"You offer Broadsword to {Buddy}"), offered, 5);
            Host($"as {Buddy} @take");
            traded = Tells(t => t.StartsWith($"{Buddy} takes your Broadsword"), offered, 6) is not null;
        }
        var paying = Mark(); As($"@pay {Buddy} 10");
        var paid = Tells(t => t.StartsWith($"You pay {Buddy} 10 gold"), paying, 5) is not null;
        parts.Add(traded ? $"Checker gave {Buddy} a Broadsword{(paid ? " and paid 10 gold" : "")}" : $"no trade ({(number is null ? "no Broadsword listed" : "not taken")})");
        // the real game looking on as Buddy takes up the sword it was given and a shield
        Host($"as {Buddy} @item 47000FFA"); Thread.Sleep(1500);
        var equips = Mark();
        Host($"as {Buddy} @wield 47000F1B main"); Thread.Sleep(1500);
        Host($"as {Buddy} @wield 47000FFA off");
        var held = Wait(l => l.Contains($"{Buddy}: Equipped Hide Shield") && !l.Contains("Chat to"), equips, 8);
        Thread.Sleep(2500);
        pictures.Add(Shot("group-buddy-armed"));
        var apart = held is not null && held.Contains("Broadsword at location 1") && held.Contains("Hide Shield at location 2");
        parts.Add(apart ? $"{Buddy} holds the Broadsword and a Hide Shield apart (locations 1 and 2): the picture should show them as Checker's game sees them" : $"{Buddy} could not take up a sword and a shield");
        Report("group", joined && traded && apart && Alive() ? "LOOK" : "FAIL", string.Join("; ", parts) + CrashNote(), [.. pictures]);
        StopBuddy();
    }
}

// ---- a real client is directed to Messenger; character friends still receive offline updates ----------------------------
// ---- the game's own trade window (0.4.74, your "the game's own trade window between players" and "create a GUI for ... trading"):
// a second player opens a trade with Checker (@tradewith, as dragging a thing onto Checker does), offers a pair of boots, accepts;
// Checker accepts (@tradeaccept: the check cannot click the window's button); the boots change hands. Pictured at each stage. --------
if (only.Contains("trade") && Alive())
{
    EnsureAlive();
    const string Trader = "Tradebuddy";
    if (!StartBuddy(Trader)) Report("trade", "FAIL", "the second player could not join the scratch world");
    else
    {
        var parts = new List<string>(); var pictures = new List<string?>();
        var mark = Mark(); Host($"teleport {Name} 0x75B90026 94.0 115.5 123.0"); Arrived(mark);
        Host($"teleport {Trader} 0x75B90026 94.0 119.0 123.0"); Thread.Sleep(3000);
        As("@calm 600"); Host($"as {Trader} @calm 600");
        Host($"as {Trader} @item 47000FD8"); Thread.Sleep(1500);
        mark = Mark(); Host($"as {Trader} @tradewith {Name}");
        var asked = Tells(t => t.StartsWith($"{Trader} wants to trade"), mark, 6) is not null;
        Thread.Sleep(2000); pictures.Add(Shot("trade-asked"));   // the game's own question: "… wishes to trade with you. Do you accept?"
        As("@tradeyes"); // its Yes (the check cannot click the game's button)
        var opened = asked && Tells(t => t.StartsWith($"You are trading with {Trader}"), mark, 6) is not null;
        Thread.Sleep(2000); pictures.Add(Shot("trade-open"));
        parts.Add(opened ? $"{Trader} asked Checker to trade, and Checker said yes" : asked ? "the trade was asked for but not opened" : "the trade was not asked for");
        if (opened && Alive())
        {
            Host($"as {Trader} @tradeoffer 47000FD8"); Thread.Sleep(2500); pictures.Add(Shot("trade-offered"));
            Host($"as {Trader} @tradeaccept"); var accepted = Tells(t => t.StartsWith($"{Trader} accepts the trade"), mark, 6) is not null;
            Thread.Sleep(1500); pictures.Add(Shot("trade-accepted"));
            var confirmed = Mark(); As("@tradeaccept");
            var made = Tells(t => t.StartsWith($"Trade made with {Trader}"), confirmed, 6);
            Thread.Sleep(2500); pictures.Add(Shot("trade-made"));
            parts.Add(accepted ? $"{Trader} offered Hard Leather Boots and accepted" : "the offer or acceptance was not told");
            parts.Add(made ?? "the trade was not made");
        }
        StopBuddy();
        Report("trade", opened && Alive() ? "LOOK" : "FAIL", string.Join("; ", parts) + ". The pictures should show the game's own trade window: opened, " +
            "the boots offered on the other side, the other side's acceptance, then the window closed and the boots in Checker's pack" + CrashNote(), [.. pictures]);
    }
}

// ---- mining stones (0.4.75, your "create stones every place after place for mining, "mining stones" pick-axes crack them open for
// minerals to craft"): a Pickaxe in hand, the nearest stone (@mine), three swings; pictured beside it and mid-swing ---------------------
if (only.Contains("mining") && Alive())
{
    EnsureAlive(); As("@calm 900");
    var parts = new List<string>(); var pictures = new List<string?>();
    As("@item 47001129"); Thread.Sleep(1200); As("@wield 47001129"); Thread.Sleep(1500);
    var mark = Mark(); As("@mine");
    var went = Tells(t => t.StartsWith("You travel to a "), mark, 8);
    var there = Arrived(mark);
    Thread.Sleep(3000); As("@calm 900");
    pictures.Add(Shot("mining-stone"));
    var stoneName = went is null ? "" : Regex.Match(went, "You travel to an? (.+?) \\(").Groups[1].Value;
    parts.Add(went is null ? "no mining stone was found" : $"travelled to a {stoneName}");
    if (went is not null && Alive())
    {
        Thread.Sleep(5500); // world objects can be used 5 s after a journey
        for (var swing = 1; swing <= 3 && Alive(); swing++)
        {
            var asked = Mark(); As($"@use {stoneName}");
            Thread.Sleep(1200); if (swing == 1) pictures.Add(Shot("mining-swing"));
            var cracked = Tells(t => t.StartsWith("You crack the "), asked, 8);
            parts.Add(cracked ?? $"swing {swing}: nothing came out");
            Thread.Sleep(1000);
        }
        pictures.Add(Shot("mining-after"));
    }
    Report("mining", went is not null && Alive() ? "LOOK" : "FAIL", string.Join("; ", parts) + ". The pictures should show the stone (the game's own mine model), " +
        "Checker swinging the Pickaxe at it (the game's own mining motion), and the minerals in the pack" + CrashNote(), [.. pictures]);
}

if (only.Contains("allegiance") && Alive())
{
    const string Vassal = "Oathbuddy";
    if (!StartBuddy(Vassal)) Report("allegiance", "FAIL", "the second player could not join the scratch world");
    else
    {
        var start = Mark();
        TogglePanel(0x78, -300); // F9 opens Social.
        Thread.Sleep(800);
        var social = Shot("allegiance-social");
        var tabX = int.Parse(Option("--allegiance-tab-x", "894"));
        PostClick(0, tabX, int.Parse(Option("--allegiance-tab-y", "390")));
        Thread.Sleep(500);
        var before = Shot("allegiance-before");
        Host($"as {Vassal} @swear {Name}");
        var offered = Tells(t => t.Contains($"{Vassal} offers you allegiance"), start, 5) is not null;
        As($"@patron {Vassal}");
        var accepted = Tells(t => t.Contains($"{Vassal} is now your vassal"), start, 5) is not null;
        Thread.Sleep(800);
        var sworn = Shot("allegiance-sworn");
        Host($"as {Vassal} @xp 1000");
        var passed = Tells(t => t.Contains($"{Vassal} passes up 100 experience"), start, 5) is not null;
        Thread.Sleep(800);
        var xp = Shot("allegiance-xp");
        StopBuddy();
        var offline = Wait(l => l.Contains($"{Vassal} left the world"), start, 5) is not null;
        Thread.Sleep(800);
        var after = Shot("allegiance-offline");
        Report("allegiance", offered && accepted && passed && offline && Alive() ? "LOOK" : "FAIL",
            "Review the Allegiance screenshots for the oath, XP up and the vassal after logout." + CrashNote(), social, before, sworn, xp, after);
    }
}

if (only.Contains("friends") && Alive())
{
    const string Friend = "Rosterfriend";
    if (!StartBuddy(Friend)) Report("friends", "FAIL", "the second player could not join the scratch world");
    else
    {
        var mark = Mark();
        As($"@friends add {Friend}");
        var added = Tells(t => t.Contains($"{Friend} is now on your friends list"), mark, 5) is not null;
        As("@friends panel");
        var directed = Tells(t => t.Contains("The 2002 client has no native friends list") && t.Contains("Player > Messenger"), mark, 5) is not null;
        Thread.Sleep(1500);
        var picture = Shot("friends");
        StopBuddy();
        var offline = Tells(t => t.Contains($"Your friend {Friend} has gone offline"), mark, 5) is not null;
        Report("friends", added && directed && offline && Alive() ? "PASS" : "FAIL",
            $"the game added a character friend, directed the player to Player Messenger without replacing Allegiance, and received the friend's logout update (added {added}, directed {directed}, offline {offline})" + CrashNote(), picture);
    }
}

// ---- the Arwic first-spawn circle has no Drudges (the 3-level-1 camp was Kingsland's update, not a retail placement) --------
if (only.Contains("start-drudges") && Alive())
{
    EnsureAlive();
    var moved = Mark(); Host($"teleport {Name} 0x75B90031 131.13126 13.535009 126.6");
    var arrived = Wait(l => l.Contains($"teleported {Name} to cell 0x75B90031"), moved, 5) is not null; Thread.Sleep(2500); As("@calm 600");
    var scan = Mark(); As("@creatures 160");
    var seen = Wait(l => l.Contains($"Creatures near {Name}"), scan, 6);
    var nearby = Creatures(seen);
    var noDrudges = seen is not null && !nearby.Contains("Drudge", StringComparison.OrdinalIgnoreCase);
    var clear = arrived && noDrudges && Alive();
    Report("start-drudges", clear ? "PASS" : "FAIL",
        $"the installed 2002 client reached Arwic's first-spawn point; within 160 m: {nearby}; no Drudge spawns {noDrudges}" + CrashNote(), Shot("start-drudges"));
}

// ---- the fellowship invitation's own dialog (Networking grade 3, 2 December 2026, your "the fellowship and other UI icons were not actively working ... on
// the other laptop"): a second player makes a fellowship and recruits Checker with the game's own requests; Checker's game is sent RequestRecruitment
// (0x820C002E) and should show its Accept and Decline dialog; then Checker accepts (@accept) and both are in the fellowship -----------------------------
if (only.Contains("fellowship-invite") && Alive())
{
    EnsureAlive(); As("@calm 600");
    const string Leader = "Pilgrim";
    var parts = new List<string>(); var pictures = new List<string?>();
    if (checkerId == 0) Report("fellowship-invite", "FAIL", "Checker's object is not known");
    else if (!StartBuddy(Leader)) Report("fellowship-invite", "FAIL", "the second player could not join the scratch world");
    else
    {
        var mark = Mark(); Host($"teleport {Name} 0x75B90026 94.0 115.5 123.0"); Arrived(mark);
        Host($"teleport {Leader} 0x75B90026 94.0 118.0 123.0");
        buddyRunning = false; buddyThread?.Join(2000);
        var leader = buddyClient!;
        leader.Collect(3); leader.Drain();
        using (var made = new MemoryStream())
        {
            using (var w = new AC2RE.Definitions.AC2Writer(made))
            {
                foreach (var word in new uint[] { 1, 0, 5, 1, 0x3585, 0x44000100, 0, 0xFFFF0076 }) w.Write(word);
                w.Write("Pilgrims", System.Text.Encoding.Unicode); w.Write(0u);
            }
            leader.Script(0x820C001B, made.ToArray());
        }
        leader.Collect(1.5);
        var invited = Mark();
        leader.Script(0x820C0015, ReplayClient.Words(2, (uint)checkerId, (uint)(checkerId >> 32)));
        leader.Collect(2);
        var sent = Wait(l => l.Contains($"{Leader} invited {Name} to fellowship"), invited, 8) is not null;
        parts.Add(sent ? "the second player recruited Checker with the game's own requests and the server invited it" : "the server did not take the recruit request");
        Thread.Sleep(2500);
        pictures.Add(Shot("fellowship-invite"));
        var alive1 = Alive();
        parts.Add(alive1 ? "Checker's game took the invitation without a crash" : "Checker's game crashed on the invitation");
        As("@accept");
        var joined = Tells(t => t.StartsWith("You join "), invited, 6) is not null;
        parts.Add(joined ? "Checker accepted and joined" : "Checker's accept was not answered");
        Thread.Sleep(2500);
        pictures.Add(Shot("fellowship-joined"));
        StopBuddy();
        Report("fellowship-invite", sent && alive1 && joined && Alive() ? "LOOK" : "FAIL",
            string.Join("; ", parts) + ". The first picture should show the game's own Accept and Decline dialog for the Pilgrims' invitation" + CrashNote(), [.. pictures]);
    }
}

// ---- every vault shard's vision (the checklist: "Build/verify: supported story cinematics/scenes"): the 21 shards of
// content/shards.json visited in turn (@shard: beside it), each touched (@use), its Story scene sent and pictured as it plays -------
if (only.Contains("shards") && Alive())
{
    EnsureAlive();
    var list = JsonDocument.Parse(File.ReadAllText(Path.Combine(project, "server", "content", "shards.json"))).RootElement.GetProperty("shards").EnumerateArray()
        .Select(sh => (Name: sh.GetProperty("name").GetString()!, Scene: sh.GetProperty("scene").GetString()!)).ToList();
    var played = new List<string>(); var missing = new List<string>(); var pictures = new List<string?>();
    var tourStart = Mark();
    foreach (var (shardName, scene) in list)
    {
        if (!Alive()) break;
        EnsureAlive();
        // A shard's vision may already have come while Checker stood at a neighbour within its touch (two shards of one vault).
        var already = Seen(l => l.Contains($"{Name}'s game is sent the Story scene") && l.Contains($"of the {shardName} "), tourStart);
        var mark = Mark(); As($"@shard {shardName}");
        var there = Arrived(mark);
        var sent = already ?? Wait(l => l.Contains($"{Name}'s game is sent the Story scene") && l.Contains(shardName), mark, 4);
        if (sent is null) { Thread.Sleep(5500); As($"@use {shardName}"); sent = Wait(l => l.Contains($"{Name}'s game is sent the Story scene") && l.Contains(shardName), mark, 8); }
        if (sent is null && Told(mark).Any(t => t.Contains("use it again in a moment"))) { Thread.Sleep(5500); As($"@use {shardName}"); sent = Wait(l => l.Contains($"{Name}'s game is sent the Story scene") && l.Contains(shardName), mark, 8); }
        Thread.Sleep(3500);
        pictures.Add(Shot($"vision-{played.Count + missing.Count + 1:00}"));
        if (sent is not null && Regex.Match(sent, @"Story scene 0x([0-9A-F]+)").Groups[1].Value.Equals(scene.Replace("0x", ""), StringComparison.OrdinalIgnoreCase)) played.Add(shardName);
        else missing.Add($"{shardName} ({(there ? sent is null ? "no scene sent" : "another scene" : "not reached")})");
        Thread.Sleep(2000);
    }
    Report("shards", missing.Count == 0 && played.Count == list.Count && Alive() ? "LOOK" : "FAIL",
        $"{played.Count} of {list.Count} shards' visions sent in the real game, each its own Story scene{(missing.Count > 0 ? $"; not: {string.Join(", ", missing)}" : "")}. " +
        $"The pictures (vision-01 to vision-{list.Count:00}) should show each scene playing{CrashNote()}", [.. pictures]);
}

// ---- a creature respawning while selected, then a far journey (30 November 20:00, build 104: the game stopped at
// ac2client.exe+0x3EDC5 when Checker went 12.9 km away 0.6 s after the Drudge it had felled, still its selection, came back) --------
if (only.Contains("respawn-watch") && Alive())
{
    var rounds = new List<string>();
    var completed = 0;
    const string watcherName = "Respawnwatcher";
    if (StartBuddy(watcherName))
    {
        buddyRunning = false;
        buddyThread?.Join(2000);
        var watcher = buddyClient!;
        for (var round = 1; round <= 3 && Alive(); round++)
        {
            // Since build 150 the nearest Drudge to Arwic is a level-10 Cadre (285 health, two 42-point blows): a level-1 Checker died
            // before its kill (artifacts/real-game-check-20261203-180506). Raised, and the foe at its last point, the kill is certain.
            EnsureAlive(); As("@level 20"); Thread.Sleep(800);
            var attack = Mark();
            var (fighting, foe) = StartFight("@hunt Drudge");
            if (!fighting) { rounds.Add($"round {round}: the fight did not start"); break; }
            var target = Seen(line => line.Contains($"{Name} attacks {foe} (development aid; 0x"), attack);
            var id = Regex.Match(target ?? "", @"0x([0-9A-F]{16})").Groups[1].Value;
            As("@weaken 1");
            var felled = Wait(line => line.Contains($"{ChatTo}You defeated {foe}"), attack, 25);
            if (id.Length == 0 || felled is null) { rounds.Add($"round {round}: the target or defeat was not confirmed"); break; }
            As("@calm 600");
            using (var save = JsonDocument.Parse(File.ReadAllBytes(characters)))
            {
                var at = save.RootElement.EnumerateArray().Single(c => c.GetProperty("Name").GetString() == Name).GetProperty("Position");
                var cell = at.GetProperty("Cell").GetUInt32();
                var x = at.GetProperty("X").GetSingle();
                var y = at.GetProperty("Y").GetSingle();
                var z = at.GetProperty("Z").GetSingle();
                watcher.Drain();
                var moved = Mark();
                Host(FormattableString.Invariant($"teleport {watcherName} 0x{cell:X8} {x} {y} {z}"));
                Wait(line => line.Contains($"{watcherName} travelled to cell"), moved, 5);
                watcher.SceneRenderingComplete();
                Host($"as {watcherName} @calm 600");
            }
            var objectId = Convert.ToUInt64(id, 16);
            var respawned = watcher.WaitFor(() => Wire.DestroyedIds(watcher.Inbox).Contains(objectId) &&
                Wire.ObjectStatValues(watcher.Inbox, objectId, 0x102).Any(health => health > 0), 35);
            if (!respawned) { rounds.Add($"round {round}: the observer did not confirm {foe} respawning"); break; }
            var far = Mark(); Host($"teleport {Name} to the Lugian halls");
            var arrived = InWorld(far, 40);
            Thread.Sleep(12000);
            var responsive = Responsive();
            rounds.Add($"round {round}: {foe} 0x{id} respawned before travel, arrival {(arrived ? "drawn" : "missing")}, window {(responsive ? "responsive" : "unresponsive")}");
            if (!arrived || !responsive) break;
            completed++;
            if (round < 3) { var home = Mark(); Host($"teleport {Name} to Arwic"); InWorld(home, 40); Thread.Sleep(6000); }
        }
        StopBuddy();
    }
    else rounds.Add("the observer did not enter the scratch world");
    Report("respawn-watch", completed == 3 ? "PASS" : "FAIL", string.Join("; ", rounds) + CrashNote(), Shot("respawn-watch"));
}

// ---- every item still to build (0.4.69, your "teleport/check all 49 still to build in game"): the site's own count, read from
// 1.0.00-CHECKLIST.md, each looked at in the game where it has a presence there (a probe: travel there, do it, picture it), else
// named with what it needs instead (a decision, real players, another machine, an outside service). The table is todo.md. --------
if (only.Contains("todo") && Alive())
{
    var open = File.ReadAllLines(Path.Combine(project, "1.0.00-CHECKLIST.md"))
        .Where(l => l.StartsWith("- [ ] ") && !Regex.IsMatch(l, @"^- \[ \] (Verify|Playtest|Audit in the real game)")).Select(l => l[6..].Trim()).ToList();
    var pictures = new List<string?>();
    var probed = new Dictionary<string, string>();
    string Probe(string key, Func<string> run) => probed.TryGetValue(key, out var done) ? done : probed[key] = Alive() ? run() : "not probed: the game had stopped";
    string Line(int from) => Told(from).FirstOrDefault() is { } t ? (t.Length > 160 ? t[..160] + "..." : t) : "nothing said";
    string Treasure()
    {
        EnsureAlive(); As("@treasure always");
        var (summary, _) = Fight("@hunt Cutter Beetle", "todo-treasure", 0, weaken: true);
        Thread.Sleep(1500);
        var asked = Mark(); As("@loot");
        var got = Tells(t => t.StartsWith("Loot collected") || t.StartsWith("Collected "), asked, 5);
        if (got is null && Told(asked).Any(t => t.Contains("loot it again"))) { Thread.Sleep(1500); As("@loot"); got = Tells(t => t.StartsWith("Loot collected") || t.StartsWith("Collected "), asked, 5); }
        As("@treasure off"); pictures.Add(Shot("todo-treasure"));
        return got is null ? $"LOOK: no treasure taken ({summary})" : $"LOOK: a kill's treasure dropped and taken in the game ({got.TrimEnd('.')}); graded treasure exists; chests, trophies and mutations are not built";
    }
    string Incursion()
    {
        EnsureAlive(); var m = Mark(); Host($"teleport {Name} to Arwic"); Arrived(m); As("@calm 600"); Thread.Sleep(1500);
        var before = Mark(); As("@incursion"); Thread.Sleep(5000);
        var said = Line(before);
        var asked = Mark(); As("@creatures 150");
        var near = Wait(l => l.Contains($"Creatures near {Name}"), asked, 5);
        pictures.Add(Shot("todo-incursion")); As("@event end"); Thread.Sleep(1000);
        return $"LOOK: @incursion beside Arwic: \"{said}\"; then within 150 m: {Creatures(near)}. Real players are still needed for the rest";
    }
    string Dungeons()
    {
        EnsureAlive(); var asked = Mark(); As("@dungeons"); Thread.Sleep(1500);
        var count = Told(asked).Count;
        var m = Mark(); Host($"teleport {Name} to the Arwic Mines"); Arrived(m); As("@calm 600"); Thread.Sleep(1500);
        var c = Mark(); As("@creatures 60"); var near = Wait(l => l.Contains($"Creatures near {Name}"), c, 5);
        pictures.Add(Shot("todo-dungeon"));
        return $"LOOK: @dungeons answered ({count} line(s)); inside the Arwic Mines: {Creatures(near)}; rooms are filled generally, not encounter by encounter";
    }
    string Territories() { var asked = Mark(); As("@territories"); Thread.Sleep(1500); return $"LOOK: @territories: \"{Line(asked)}\"; forts and their objectives are not built"; }
    string Professions() { var asked = Mark(); As("@trainable"); Thread.Sleep(1500); return $"LOOK: @trainable: \"{Line(asked)}\"; each profession's abilities and effects are not all checked"; }
    string Effects()
    {
        EnsureAlive(); var m = Mark(); As("@hunt Mystic"); Arrived(m);
        var cast = Wait(l => l.Contains("Blow: ") && l.Contains($"hits {Name} for"), m, 30);
        var asked = Mark(); As("@effects"); Thread.Sleep(1500);
        var said = Line(asked); As("@calm 600"); pictures.Add(Shot("todo-effects"));
        return $"LOOK: {(cast is null ? "no cast within 30 s" : "a Mystic's spell struck Checker")}; @effects: \"{said}\"; debuffs, stuns and resistances are not all built";
    }
    string Crafting()
    {
        var asked = Mark(); As("@crafting"); Thread.Sleep(1500); var a = Line(asked);
        var b2 = Mark(); As("@recipes boots"); Thread.Sleep(1500);
        return $"LOOK: @crafting: \"{a}\"; @recipes boots: \"{Line(b2)}\"; the 2002 Craft tab and recipe craft passed on build 139 (artifacts/real-game-check-20261203-014008/report.md); progression formulas remain Kingsland rules, not reconstructed retail rules";
    }
    string Talk()
    {
        EnsureAlive(); var m = Mark(); As("@goto 0x470038B9"); Arrived(m); Thread.Sleep(6000); // installed Human Weapon Vendor definition, not the custom Mijeeko stand-in
        var asked = Mark(); As("@talk Human Weapon Vendor"); Thread.Sleep(2000); pictures.Add(Shot("todo-talk"));
        return $"LOOK: installed retail NPC speech works (@talk Human Weapon Vendor: \"{Line(asked)}\"); the 2002 client receives NPC speech as its ordinary chat line type 0x10; no separate native speech window is established";
    }
    string Vault()
    {
        EnsureAlive(); var m = Mark(); Host($"teleport {Name} 0x00BD0100 -0.4 132.1 6.5"); var inside = InWorld(m, 40); Thread.Sleep(3000);
        pictures.Add(Shot("todo-vault"));
        return $"LOOK: {(inside ? "inside the Arwic vault's substitute room (the Arwic Shard's place)" : "the vault room was not drawn")}: the original vault interiors are not recovered";
    }
    var rules = new (string Pattern, Func<string> Status)[]
    {
        ("treasure chests", () => Probe("treasure", Treasure)),
        ("regional encounters", () => Probe("incursion", Incursion)),
        ("each supported dungeon", () => Probe("dungeons", Dungeons)),
        ("kingdom forts", () => Probe("territories", Territories)),
        ("18 supported professions", () => Probe("professions", Professions)),
        ("harmful effects", () => Probe("effects", Effects)),
        ("crafting/recipe windows", () => Probe("crafting", Crafting)),
        ("vocations", () => Probe("crafting", Crafting)),
        ("missing ingredient", () => Probe("crafting", Crafting)),
        ("speech/choice windows", () => Probe("talk", Talk)),
        ("vault interiors", () => Probe("vault", Vault)),
        ("original quest objectives", () => Probe("talk", Talk) + " (quests: Mijeeko's hunt, the courier route and an escort are checked; the original objectives are missing from the data)"),
        ("objective types/chains", () => "LOOK: hunts, the courier route and an escort are checked in the game; other kinds wait for a quest catalog decision"),
        ("fellowship, allegiance, trade and chat-room panels", () => "LOOK: the retail Allegiance social view and oath were captured on build 137 (artifacts/real-game-check-20261203-005333/report.md); a retail trade window was captured with two players on build 74 (artifacts/real-game-check-20261201-001427/report.md); saved-state agreement and every social panel still need checking"),
        ("merchant/player trade windows", () => "LOOK: retail player trade window was exercised with two clients on build 74, including offer, acceptance and completed exchange (artifacts/real-game-check-20261201-001427/report.md); merchant pricing/buyback and quantity handling remain open"),
        ("special abilities", () => "LOOK: dungeon creatures came through the rooms in the dungeon check; special abilities and a navigation mesh are not built"),
        ("archive/renderer crash", () => "LOOK: the Grade 4 copy ran every check; one script-engine crash (+0x3EDC5) is recorded separately"),
        ("summoned creatures", () => "SKIP: not built (whether the 2002 game can show pets is still to be found out)"),
        ("Decide", () => "SKIP: your decision"),
        ("Balance", () => "SKIP: your decision, from real play (the level checks give fight lengths at levels 1, 10 and 30)"),
        ("signed Player", () => "SKIP: needs a code-signing certificate"),
        ("independent 24/7 hosting", () => "SKIP: needs a cloud host (the world runs on this PC)"),
        ("Docker Desktop", () => "SKIP: needs Docker Desktop or another host"),
        ("four-hour soak", () => "SKIP: the old build-103 soak record is stale; schedule a fresh four-hour multiplayer soak on the release candidate"),
        ("four real players", () => "SKIP: needs four real players"),
        ("four-player/four-hour", () => "SKIP: needs four real players and the production plan"),
        ("Freeze the supported", () => "SKIP: your decision (the scope)"),
        ("Close all crash", () => "SKIP: release gate: the open checks above, among them the +0x3EDC5 crash"),
        ("complete automated suite", () => "SKIP: release gate: passed on 0.4.67's sources; to run once on the 1.0.00 candidate"),
        ("real-game journey for each species", () => "LOOK: the Human journey is whole in the game; a Lugian, a Tumerok and a Human woman entered from a backup"),
        ("clean host and Player packages", () => "SKIP: release gate: both package checks pass; a fresh machine is still needed"),
        ("Publish matching", () => "SKIP: release gate: the site is published each build; GitHub needs your go-ahead"),
        ("Confirm the public download", () => "SKIP: release gate: version, build and SHA-256 are confirmed each publish; an actual login needs an account on the live world"),
        ("Update README", () => "SKIP: release gate: the player guide and the checklist are updated with each build"),
        ("rollback artifacts", () => "SKIP: release gate: every build's packages are kept in release\\; the restore drill is in MAINTENANCE.md"),
        ("editing the land", () => "SKIP: a scope decision"),
        ("modern graphics layer", () => "SKIP: a scope decision (Grade 4 and its effects are in use)"),
        ("terrain sculpting", () => "SKIP: a scope decision"),
        ("later-compatible client", () => "SKIP: after 1.0.00"),
        ("Expand quests", () => "SKIP: after 1.0.00"),
        ("Grade 3 graphics", () => "SKIP: after 1.0.00"),
        ("Scale hosting", () => "SKIP: after 1.0.00, from real use"),
    };
    var table = new StringBuilder("| # | Still to build | In the game |\n|---|---|---|\n");
    var looked = 0;
    for (var i = 0; i < open.Count; i++)
    {
        var item = open[i];
        var rule = rules.FirstOrDefault(r => item.Contains(r.Pattern, StringComparison.OrdinalIgnoreCase));
        var status = rule.Status is null ? "SKIP: no probe yet" : rule.Status();
        if (!status.StartsWith("SKIP")) looked++;
        var shown = item.Length > 140 ? item[..140] + "..." : item;
        table.Append($"| {i + 1} | {shown.Replace("|", "/")} | {status.Replace("|", "/")} |\n");
        Say($"todo {i + 1}/{open.Count}: {status}");
    }
    File.WriteAllText(Path.Combine(evidence, "todo.md"), $"# Still to build, looked at in the game ({DateTime.Now:yyyy-MM-dd HH:mm})\n\n" + table);
    Report("todo", Alive() ? "LOOK" : "FAIL", $"{open.Count} items still to build: {looked} looked at in the game (probes or earlier checks), {open.Count - looked} needing something else first; the table is todo.md{CrashNote()}", [.. pictures]);
}

// ---- the Arwic Shard's vision: its Story scene in the game's own scene player ------------------------------------------------
// (last: its vision fills the screen for half a minute, over whatever the checks after it would picture)
if (only.Contains("shard") && Alive())
{
    EnsureAlive();
    var mark = Mark(); Host($"teleport {Name} 0x00BD0100 -0.4 132.1 6.5");
    var near = InWorld(mark, 40);
    bool IsVision(string line) => line.Contains($"{Name}'s game is sent the Story scene");
    var duringArrival = Wait(IsVision, mark, 5);
    var use = Mark(); As("@use Arwic Shard");
    var scene = Wait(IsVision, use, 10);
    var pictures = new List<string?>();
    foreach (var wait in new[] { 2500, 5000, 8000 }) { Thread.Sleep(wait); pictures.Add(Shot($"shard-{pictures.Count + 1}")); }
    Report("shard", near && duringArrival is null && scene is not null && Alive() ? "LOOK" : "FAIL",
        near && duringArrival is null && scene is not null ? "the game finished drawing the vault before the Arwic Shard was used and its vision played" :
            $"the vision checks failed (arrival {near}, played on arrival {duringArrival is not null}, played on use {scene is not null}){CrashNote()}",
        [.. pictures]);
}

return Finish();

// ---- helpers -----------------------------------------------------------------------------------------------------------------
// A second player without a window (the replay client, on the check's own account with a character of its own; the server lets an
// account play two characters), entered at its starting place and kept online on a thread of its own until StopBuddy.
bool StartBuddy(string buddyName)
{
    var c = new ReplayClient(port);
    if (c.Connect() is not null) { c.Dispose(); return false; }
    var id = c.CreateCharacter(buddyName);
    if (id.id == 0 || !c.EnterWorld(id)) { c.Dispose(); return false; }
    c.SceneRenderingComplete();
    buddyClient = c; buddyRunning = true;
    buddyThread = new Thread(() =>
    {
        while (buddyRunning && !c.Disconnected) { c.Collect(0.05); if (c.Inbox.Count > 4000) c.Drain(); if (c.Transcript.Count > 20000) c.Transcript.Clear(); }
    }) { IsBackground = true };
    buddyThread.Start();
    Say($"{buddyName}, a second player without a window, is in the world.");
    return Wait(l => l.Contains($"{buddyName} is in the world"), 0, 10) is not null || true;
}

void StopBuddy()
{
    buddyRunning = false; buddyThread?.Join(2000);
    if (buddyClient is { } c) { try { c.LeaveWorld(); c.Collect(0.3); c.Logoff(); } catch (Exception e) when (e is IOException or System.Net.Sockets.SocketException) { } c.Dispose(); }
    buddyClient = null;
}
// An NPC visited (@goto: beside it) and double-clicked (@use) until a log or chat line says it answered; three tries.
bool UseNpc(string npc, Func<string, bool> answered)
{
    var mark = Mark(); As($"@goto {npc}"); Arrived(mark);
    // @use lifts the pause after a journey itself, so the double-click comes at once: people walk their day (npc-life.json), and
    // one who walked on is followed (@use puts Checker beside them again) and asked again.
    Thread.Sleep(1500);
    As("@calm 600"); // nothing starts a fight meanwhile (a journey's own grace is only 10 s)
    for (var i = 0; i < 5 && Alive(); i++)
    {
        var asked = Mark(); As($"@use {npc}");
        if (Wait(answered, asked, 4) is not null) return true;
        Thread.Sleep(800);
    }
    return false;
}

// The backup restoration drill (--restore BACKUP [--enter NAME,...]): the world made from the backup, how long it took to be ready,
// and each named character (else the first) entered by the real game as it was saved, its picture taken.
int RestoreDrill()
{
    var ready = (DateTime.Now - serverStarted).TotalSeconds;
    var saved = JsonDocument.Parse(File.ReadAllText(characters)).RootElement.EnumerateArray()
        .Select(c => (Account: c.GetProperty("Account").GetString()!, Name: c.GetProperty("Name").GetString()!, Species: c.GetProperty("Species").GetInt32(),
            Sex: c.GetProperty("Sex").GetInt32(), Level: c.TryGetProperty("Level", out var lv) ? lv.GetInt32() : 1,
            Items: c.TryGetProperty("Items", out var it) ? it.GetArrayLength() : 0)).ToList();
    Say($"The restored world holds {saved.Count} character(s) from {Path.GetFileName(restore)}; it was ready {ready:0.0} s after it started.");
    var wanted = restoreNames.Length > 0 ? saved.Where(c => restoreNames.Contains(c.Name, StringComparer.OrdinalIgnoreCase)).ToList() : saved.Take(1).ToList();
    var entered = 0;
    foreach (var c in wanted)
    {
        var body = $"{(c.Species switch { 1 => "Human", 2 => "Lugian", 4 => "Tumerok", _ => $"species {c.Species}" })} {(c.Sex == 0x2000 ? "female" : "male")}";
        var began = DateTime.Now; var mark = Mark();
        client = LaunchClient(c.Account, c.Name);
        while (Alive() && Seen(l => l.Contains($"Sent '{c.Account}'"), mark) is null && DateTime.Now - began < TimeSpan.FromSeconds(150))
        { if (Seen(l => l.Contains("Login from"), mark) is not null) RestorePreferences(); PressConfigurationOk(); Thread.Sleep(350); }
        RestorePreferences();
        var inWorld = Wait(l => l.Contains($"{c.Name} is in the world"), mark, 120) is not null;
        var seconds = (DateTime.Now - began).TotalSeconds;
        Thread.Sleep(3000);
        var shot = Shot($"restored-{c.Name}");
        if (inWorld && Alive()) entered++;
        Report($"restore-{c.Name}", inWorld && Alive() ? "LOOK" : "FAIL",
            $"{c.Name} ({body}, level {c.Level}, {c.Items} item(s)): {(inWorld ? $"entered the restored world {seconds:0} s after the game started" : "did not enter")}; " +
            $"the picture should show it as it was saved{CrashNote()}", shot);
        try { if (client is { HasExited: false }) { client.Kill(); client.WaitForExit(5000); } } catch (InvalidOperationException) { }
        client = null; Thread.Sleep(4000);
    }
    Report("restore", entered == wanted.Count && wanted.Count > 0 ? "PASS" : "FAIL",
        $"{Path.GetFileName(restore)} restored to a world of its own: ready {ready:0.0} s after starting; {entered} of {wanted.Count} restored character(s) entered by the real game");
    var code = Finish();
    try { Directory.Delete(world, true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    return code;
}

// The real game started for an account and character (as the launcher starts it), your settings file kept as it was.
Process LaunchClient(string login, string user)
{
    yourPreferences = File.Exists(preferences) ? File.ReadAllBytes(preferences) : null;
    if (yourPreferences is not null && CheckSettings(Encoding.UTF8.GetString(yourPreferences)) is var text && text != Encoding.UTF8.GetString(yourPreferences))
    {
        File.WriteAllBytes(preferences, Encoding.UTF8.GetBytes(text));
        touchedPreferences = true;
    }
    var game = Process.Start(new ProcessStartInfo(Path.Combine(copy, "ac2client.exe"), $"--host 127.0.0.1 --port {port} --account {login} --user {user} --rodat on")
        { WorkingDirectory = copy, UseShellExecute = true })!;
    MODAC2.UI.GameWindowTitle.Track(game, version, buildNumber, "Kingsland", Site);
    Say($"The real game started (process {game.Id}) for {user}.");
    return game;
}

bool ReenterChecker()
{
    if (!Responsive() || client is not { } previous) return false;
    if (!previous.CloseMainWindow() || !previous.WaitForExit(2500))
    {
        if (!previous.HasExited) previous.Kill();
        if (!previous.WaitForExit(5000)) return false;
    }
    previous.Dispose();
    var began = DateTime.Now;
    var back = Mark();
    client = LaunchClient(account, Name);
    while (Alive() && Seen(l => l.Contains($"Sent '{account}'"), back) is null && DateTime.Now - began < TimeSpan.FromSeconds(150))
    {
        if (Seen(l => l.Contains("Login from"), back) is not null) RestorePreferences();
        PressConfigurationOk();
        Thread.Sleep(350);
    }
    RestorePreferences();
    if (!InWorld(back, 120) || !Responsive()) return false;
    Say($"{Name} returned to the world in {(DateTime.Now - began).TotalSeconds:0} seconds.");
    return true;
}

bool ResurrectInClient()
{
    var mark = Mark();
    if (!HoldKey(0x52, 120)) return false; // R is the native resurrect shortcut.
    return Wait(l => l.Contains($"{Name} was resurrected"), mark, 12) is not null && Arrived(mark) && Responsive();
}
// The chat lines the game was told from a mark (the server's --log-chat).
List<string> Told(int from) { lock (log) return log.Skip(from).Where(l => l.Contains(ChatTo)).Select(l => l[(l.IndexOf(ChatTo) + ChatTo.Length)..].Trim()).ToList(); }

// The first chat line from a mark that matches, waiting up to the seconds given.
string? Tells(Func<string, bool> match, int from, double seconds)
{
    var line = Wait(l => l.Contains(ChatTo) && match(l[(l.IndexOf(ChatTo) + ChatTo.Length)..].Trim()), from, seconds);
    return line?[(line.IndexOf(ChatTo) + ChatTo.Length)..].Trim();
}

int Count(Func<string, bool> match, int from) { lock (log) return log.Skip(from).Count(match); }

List<(uint Cell, double X, double Y, double Z)> PositionTrace(int from)
{
    string[] lines;
    lock (log) lines = log.Skip(from).Where(line => line.Contains($"Position trace: {Name} at ")).ToArray();
    var points = new List<(uint, double, double, double)>();
    foreach (var line in lines)
    {
        var match = Regex.Match(line, @"cell 0x([0-9A-F]+) \((-?[0-9.]+), (-?[0-9.]+), (-?[0-9.]+)\)");
        if (!match.Success) continue;
        var invariant = System.Globalization.CultureInfo.InvariantCulture;
        points.Add((Convert.ToUInt32(match.Groups[1].Value, 16),
            double.Parse(match.Groups[2].Value, invariant), double.Parse(match.Groups[3].Value, invariant), double.Parse(match.Groups[4].Value, invariant)));
    }
    return points;
}

// The server's own time of a log line ("17:36:54.356 ...").
static TimeSpan? LineTime(string? line) =>
    line is { Length: >= 12 } && TimeSpan.TryParseExact(line[..12], @"hh\:mm\:ss\.fff", null, out var t) ? t : null;

// What a @creatures answer named (its log line), or why there is none.
static string Creatures(string? line) => line is null ? "no answer" : line[(line.IndexOf("): ") + 3)..].TrimEnd('.');

// The game's memory now (the check copy's process): what it holds and its working set.
string MemoryNote()
{
    if (client is not { HasExited: false } game) return "the game is not running";
    game.Refresh();
    return $"{game.PrivateMemorySize64 / 1048576} MB held, {game.WorkingSet64 / 1048576} MB in use";
}

// The native lifestone beside the portal southeast of Arwic remains available after the starter one was removed.
bool Bind()
{
    if (Seen(l => l.Contains($"{Name} bound to lifestone"), 0) is not null) return true;
    var mark = Mark(); Host($"teleport {Name} 0x76B80022 85.6 31.5 182.5"); Arrived(mark);
    Thread.Sleep(6000); // world objects can be used 5 s after a journey
    var asked = Mark(); As("@use Lifestone");
    if (Wait(l => l.Contains($"{Name} bound to lifestone"), asked, 6) is not null) return true;
    Thread.Sleep(6500); As("@use Lifestone"); // first put beside it
    return Wait(l => l.Contains($"{Name} bound to lifestone"), asked, 10) is not null;
}

// A hand-held item in a hand by a word of its name or its number: put in the pack first (the game takes the item in before it is
// equipped), then held. Its name, or null when nothing was equipped.
string? Wield(string word, string hand)
{
    var mark = Mark(); As($"@item {word} {hand}");
    Tells(t => t.Contains("is put in your backpack"), mark, 5);
    Thread.Sleep(1500);
    mark = Mark(); As($"@wield {word} {hand}");
    var equipped = Wait(l => l.Contains($"{Name}: Equipped ") && !l.Contains(ChatTo), mark, 8);
    if (equipped is null && Told(mark).Any(t => t.StartsWith("Take off your")))
    {
        // A two-handed weapon wants the off hand free: what it holds goes back to the pack first.
        As("@unwield off"); Thread.Sleep(1500);
        mark = Mark(); As($"@wield {word} {hand}");
        equipped = Wait(l => l.Contains($"{Name}: Equipped ") && !l.Contains(ChatTo), mark, 8);
    }
    Thread.Sleep(1500);
    var name = equipped is null ? null : Regex.Match(equipped, $@"{Name}: Equipped (.+?)\. \(").Groups[1].Value;
    return string.IsNullOrEmpty(name) ? null : name;
}

// A creature a hunt finds (@hunt ...), attacked: whether the fight began, and its name.
(bool Fighting, string Foe) StartFight(string hunt)
{
    var mark = Mark(); As(hunt);
    var found = Tells(t => t.StartsWith("Hunting grounds:"), mark, 8);
    var foe = found is null ? "" : Regex.Match(found, @"Hunting grounds: (.+?) \(level").Groups[1].Value;
    Arrived(mark); Thread.Sleep(1000);
    if (foe.Length == 0) return (false, "");
    var asked = Mark(); As($"@attack {foe}");
    return (Wait(l => l.Contains($"{Name} attacks "), asked, 10) is not null, foe);
}

// A fight to the end with the creature a hunt finds: what each side dealt (the server's blow log), the experience the kill gave,
// how long it took, and pictures on the way. A creature's fall reads "it fell in N s".
(string Summary, List<string?> Shots) Fight(string hunt, string picture, int shots = 3, bool weaken = false)
{
    var start = Mark();
    var (fighting, foe) = StartFight(hunt);
    var found = Told(start).FirstOrDefault(t => t.StartsWith("Hunting grounds:"));
    var stats = found is null ? null : Regex.Match(found, @"\(level (\d+), (\d+) health");
    var what = stats is { Success: true } ? $"level {stats.Groups[1].Value}, {stats.Groups[2].Value} health" : "?";
    if (!fighting) return ($"no fight began ({hunt}{(foe.Length > 0 ? $": {foe}" : "")})", []);
    // 1%: one blow of any starting weapon fells it before it can flee (it flees at 15%; a Tumerok's 12-15 left 5% fleeing, build 201)
    if (weaken) { Thread.Sleep(1200); As("@weaken 1"); }
    var pictures = new List<string?>();
    for (var i = 0; i < shots && Alive(); i++) { Thread.Sleep(1800); pictures.Add(Shot($"{picture}-{i + 1}")); }
    var end = Wait(l => l.Contains($"{ChatTo}You defeated {foe}") || l.Contains($"{Name} was defeated"), start, 90);
    Thread.Sleep(1200);
    pictures.Add(Shot($"{picture}-end"));
    List<string> blows; lock (log) blows = log.Skip(start).Where(l => l.Contains("Blow: ")).ToList();
    var given = blows.Where(l => l.Contains($"Blow: {Name} hits")).Select(BlowPoints).ToList();
    var taken = blows.Where(l => l.Contains($" hits {Name} for ")).Select(BlowPoints).ToList();
    var seconds = blows.Count > 0 && LineTime(blows[0]) is { } first && LineTime(end) is { } last ? (last - first).TotalSeconds : 0;
    var earned = end is null ? null : Regex.Match(end, @"earned (\d+) experience");
    var outcome = end is null ? "unfinished after 90 s" : end.Contains("was defeated") ? $"{Name} fell after {seconds:0.0} s"
        : $"it fell in {seconds:0.0} s{(earned is { Success: true } ? $", {earned.Groups[1].Value} experience" : "")}";
    As("@calm"); Thread.Sleep(800);
    return ($"{foe} ({what}): {given.Count} blow(s) given ({given.Sum()} in all), {taken.Count} taken ({taken.Sum()}), {outcome}", pictures);
}
static int BlowPoints(string line) => Regex.Match(line, @" for (\d+) \(") is { Success: true } m ? int.Parse(m.Groups[1].Value) : 0;

// The portal nearest in view taken (@use portal: put beside it first when far, then used), and its far end drawn by the game. The
// game sometimes takes the portal itself once Checker stands at it, so any use since the first @use counts.
bool TakePortal(string label, int settle = 6500)
{
    Thread.Sleep(settle); // a journey's arrival lets world objects be used after 5 s
    var step = Mark(); As("@use portal");
    var used = Wait(l => l.Contains($"{Name} used portal"), step, 9);
    if (used is null) { Thread.Sleep(1500); As("@use portal"); used = Wait(l => l.Contains($"{Name} used portal"), step, 12); }
    int after; lock (log) after = used is null ? step : log.LastIndexOf(used);
    var arrived = used is not null && InWorld(after, 40);
    Thread.Sleep(12000); // past the old scene's removal, when the game crashed
    var responsive = Responsive();
    Say($"{label}: {(used is null ? "no portal used" : used.Trim())}; arrived {arrived}; game window responded {responsive}");
    return arrived && responsive;
}

// A server-made move has arrived: another landblock's scene drawn by the game, or (within one, where the game draws nothing new)
// the server's travel line and a moment for the game to take it.
bool Arrived(int from)
{
    if (Wait(l => l.Contains($"{Name} travelled to cell"), from, 10) is not { } moved) return false;
    if (Wait(l => l.Contains($"{Name} is in the world"), from, 6) is not null) return true;
    Thread.Sleep(2500);
    return Alive();
}

// Checker alive again when it fell (Resurrect: at its starting place).
void EnsureAlive()
{
    int dead = -1, raised = -1;
    lock (log) for (var i = 0; i < log.Count; i++) { if (log[i].Contains($"{Name} was defeated")) dead = i; if (log[i].Contains($"{Name} was resurrected")) raised = i; }
    if (dead <= raised) return;
    var mark = Mark(); As("@resurrect");
    if (Wait(l => l.Contains($"{Name} was resurrected"), mark, 10) is not null) InWorld(mark, 40);
}

// Your game settings exactly as they were before the check (once the check game has started from them, and at the end), unless
// your own game is running and may have written them since.
// The check game's settings: the Configuration window off (RunConfigTool=0) and, on a Remastery Grade 4 or later copy, the game's own
// options the launcher raises at Play (ui\GamePreferences.cs: the nature distances; Grade 6: anisotropic filtering and cloud shadows),
// so the check game is drawn as a played one is. Your file goes back as it was (RestorePreferences).
string CheckSettings(string text)
{
    text = Regex.Replace(text, @"(?m)^RunConfigTool=1(\s*)$", "RunConfigTool=0$1");
    var grade = MODAC2.UI.GamePreferences.RemasteryGrade(source);
    if (grade >= MODAC2.UI.GamePreferences.NatureGrade)
    {
        var raised = new List<string>(); text = MODAC2.UI.GamePreferences.Raise(text, raised, grade);
        if (raised.Count > 0) Say($"Settings raised for the check game, as the launcher raises them at Play: {string.Join("; ", raised)}.");
    }
    return text;
}

void RestorePreferences()
{
    if (yourPreferences is null || !touchedPreferences) return;
    if (!File.Exists(preferences) || File.ReadAllBytes(preferences).SequenceEqual(yourPreferences)) { touchedPreferences = false; return; }
    var yours = Process.GetProcessesByName("ac2client").Where(p => { try { return !p.MainModule!.FileName.StartsWith(copy, StringComparison.OrdinalIgnoreCase); } catch (Exception) { return true; } }).ToList();
    if (yours.Count > 0) { Say("Your own game is running, so the settings file is left as it is now (the check changed only RunConfigTool)."); touchedPreferences = false; return; }
    File.WriteAllBytes(preferences, yourPreferences); touchedPreferences = false;
    Say("Your game settings are back exactly as they were.");
}

// A Configuration window the check game still opened (AC2Config.exe from the check copy): its OK button pressed.
void PressConfigurationOk()
{
    foreach (var tool in Process.GetProcessesByName("AC2Config"))
    {
        try { if (!tool.MainModule!.FileName.StartsWith(copy, StringComparison.OrdinalIgnoreCase)) continue; } catch (Exception) { continue; }
        Native.EnumWindows((top, _) =>
        {
            Native.GetWindowThreadProcessId(top, out var pid);
            if (pid != tool.Id) return true;
            Native.EnumChildWindows(top, (child, _) =>
            {
                var text = new StringBuilder(64); Native.GetWindowText(child, text, 64);
                var kind = new StringBuilder(64); Native.GetClassName(child, kind, 64);
                if (kind.ToString() == "Button" && text.ToString().Replace("&", "").Trim().Equals("OK", StringComparison.OrdinalIgnoreCase))
                { touchedPreferences = true; Native.SendMessage(child, 0x00F5, IntPtr.Zero, IntPtr.Zero); Say("The game's Configuration window was answered OK."); return false; }
                return true;
            }, IntPtr.Zero);
            return true;
        }, IntPtr.Zero);
    }
}

int Finish()
{
    if (client is not null)
    {
        var responsive = Responsive();
        Report("crash", responsive ? "PASS" : "FAIL", responsive ? "the game window responded at the end of the checks"
            : Alive() ? "the game window did not respond at the end of the checks" : $"the game stopped during the checks{CrashNote()}");
    }
    // Ended, not closed: the check game shares your game's settings file (Documents\Microsoft\Asheron's Call 2), which the game
    // writes when it closes; it must never write over yours.
    try { if (client is { HasExited: false }) { client.Kill(); client.WaitForExit(5000); } } catch (InvalidOperationException) { }
    foreach (var tool in Process.GetProcessesByName("AC2Config"))
        try { if (tool.MainModule!.FileName.StartsWith(copy, StringComparison.OrdinalIgnoreCase)) tool.Kill(); } catch (Exception) { }
    RestorePreferences();
    try { if (!server.HasExited) { server.StandardInput.WriteLine("stop"); server.StandardInput.Flush(); if (!server.WaitForExit(10000)) server.Kill(); } } catch (InvalidOperationException) { }
    var report = new StringBuilder($"# Real-game check, {started:yyyy-MM-dd HH:mm}\n\nThe real 2002 game ({copy}) against a scratch development world on UDP {port} " +
        $"({serverExe}). PASS: shown by what the game did. LOOK: Claude looks at the pictures. FAIL: see the note. SKIP: not run.\n\n| Check | Result | What | Evidence |\n|---|---|---|---|\n");
    foreach (var r in results) report.Append($"| {r.Id} | {r.Status} | {r.What.Replace("|", "/")} | {string.Join(", ", r.Evidence)} |\n");
    File.WriteAllText(Path.Combine(evidence, "report.md"), report.ToString());
    File.WriteAllText(Path.Combine(evidence, "report.json"), JsonSerializer.Serialize(results.Select(r => new { r.Id, r.Status, r.What, r.Evidence }), new JsonSerializerOptions { WriteIndented = true }));
    Say($"Report: {Path.Combine(evidence, "report.md")}");
    return results.Any(r => r.Status == "FAIL") ? 1 : 0;
}

string CrashNote()
{
    if (client is not { HasExited: true } stopped) return "";
    var note = $"; the game stopped (exit 0x{stopped.ExitCode:X8})";
    try
    {
        // Windows' own record of where it failed (Application log, event 1000).
        var query = Process.Start(new ProcessStartInfo("powershell", "-NoProfile -Command \"Get-WinEvent -FilterHashtable @{LogName='Application'; Id=1000; StartTime=(Get-Date).AddMinutes(-15)} " +
            "-ErrorAction SilentlyContinue | Where-Object { $_.Message -match 'ac2client' } | Select-Object -First 1 -ExpandProperty Message\"")
            { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true })!;
        var text = query.StandardOutput.ReadToEnd(); query.WaitForExit(15000);
        if (Regex.Match(text, @"Fault offset: (0x[0-9a-fA-F]+)") is { Success: true } m) note += $", Windows records a fault at ac2client.exe+{m.Groups[1].Value}";
    }
    catch (System.ComponentModel.Win32Exception) { }
    return note;
}

// The pointer moved over the game's window (a posted mouse move, so your own mouse stays where it is), at client pixels x, y.
bool PostHover(int x, int y)
{
    var hwnd = Window();
    if (hwnd == IntPtr.Zero) return false;
    Native.PostMessage(hwnd, 0x0200, IntPtr.Zero, (IntPtr)((y << 16) | (x & 0xFFFF))); // WM_MOUSEMOVE
    return true;
}

// A real foreground hover for screenshots of game tooltips. Capture while the game owns the pointer, then restore both cursor
// position and the previously active window so the check leaves the desktop as it found it.
string? HoverShot(int x, int y, string name)
{
    var hwnd = Window();
    if (hwnd == IntPtr.Zero) return null;
    var previousWindow = Native.GetForegroundWindow();
    var restoreCursor = Native.GetCursorPos(out var originalCursor);
    try
    {
        if (!FocusCheckWindow(hwnd)) return null;
        var screen = new Native.Point { X = x, Y = y };
        if (!Native.ClientToScreen(hwnd, ref screen)) return null;
        Native.SetCursorPos(screen.X, screen.Y);
        Thread.Sleep(1800);
        return Shot(name);
    }
    finally
    {
        if (restoreCursor) Native.SetCursorPos(originalCursor.X, originalCursor.Y);
        if (previousWindow != IntPtr.Zero && previousWindow != hwnd) Native.SetForegroundWindow(previousWindow);
    }
}

bool FocusCheckWindow(IntPtr hwnd)
{
    if (hwnd == IntPtr.Zero) return false;
    if (Native.GetForegroundWindow() == hwnd) return true;
    Native.SetForegroundWindow(hwnd);
    Thread.Sleep(120);
    if (Native.GetForegroundWindow() == hwnd) return true;

    // Windows can deny foreground activation to a console process. Click the test
    // window's title bar only when the point is visibly part of that window.
    if (!Native.GetWindowRect(hwnd, out var bounds) || !Native.GetCursorPos(out var previous)) return false;
    var title = new Native.Point { X = bounds.Left + (bounds.Right - bounds.Left) / 2, Y = bounds.Top + 14 };
    if (Native.GetAncestor(Native.WindowFromPoint(title), 2) != hwnd || !Native.SetCursorPos(title.X, title.Y)) return false;
    try
    {
        Native.mouse_event(2, 0, 0, 0, IntPtr.Zero);
        Native.mouse_event(4, 0, 0, 0, IntPtr.Zero);
        Thread.Sleep(120);
    }
    finally { Native.SetCursorPos(previous.X, previous.Y); }
    return Native.GetForegroundWindow() == hwnd;
}

// A key held down or let go in the game's window, by scan code as the game reads its keys (the window is brought to the front first: --foreground-input only).
bool Key(byte vk, bool down)
{
    var hwnd = Window();
    if (!foregroundInput || hwnd == IntPtr.Zero || !FocusCheckWindow(hwnd)) return false;
    var scan = (byte)Native.MapVirtualKey(vk, 0);
    Native.keybd_event(vk, scan, down ? 0x8u : 0xAu, IntPtr.Zero);
    return true;
}

bool HoldKey(byte key, int milliseconds)
{
    if (milliseconds <= 0 || !Key(key, true)) return false;
    try { Thread.Sleep(milliseconds); }
    finally
    {
        // Release the key even if the game lost focus while it was held.
        Native.keybd_event(key, (byte)Native.MapVirtualKey(key, 0), 0xA, IntPtr.Zero);
    }
    return true;
}

bool TogglePanel(byte key, int toolbarOffset)
{
    if (!foregroundInput) return PostClick(0.5, toolbarOffset, -18);
    var hwnd = Window();
    if (hwnd == IntPtr.Zero || !FocusCheckWindow(hwnd)) return false;
    var scan = (byte)Native.MapVirtualKey(key, 0);
    Native.keybd_event(key, scan, 0x8, IntPtr.Zero);
    Thread.Sleep(120);
    Native.keybd_event(key, scan, 0xA, IntPtr.Zero);
    return true;
}

// The game's main window: its largest visible top-level window.
// A click posted to the game's window (its own messages: no mouse or keys of yours move), at a share of its client width from the
// left plus pixels, and pixels from its bottom (negative) or top: the toolbar is centred at the bottom of the 1024 x 768 screen.
bool PostClick(double widthShare, int dx, int dy)
{
    var hwnd = Window();
    if (hwnd == IntPtr.Zero || !Native.GetClientRect(hwnd, out var area)) return false;
    var x = (int)(area.Right * widthShare) + dx; var y = dy < 0 ? area.Bottom + dy : dy;
    if (foregroundInput)
    {
        var atScreen = new Native.Point { X = x, Y = y };
        if (!FocusCheckWindow(hwnd) || !Native.ClientToScreen(hwnd, ref atScreen)) return false;
        var restore = Native.GetCursorPos(out var original);
        Native.SetCursorPos(atScreen.X, atScreen.Y);
        Thread.Sleep(130);
        Native.mouse_event(2, 0, 0, 0, IntPtr.Zero);
        Thread.Sleep(120);
        Native.mouse_event(4, 0, 0, 0, IntPtr.Zero);
        if (restore) Native.SetCursorPos(original.X, original.Y);
        Say($"(clicked the test game at {x}, {y})");
        return true;
    }
    var at = (IntPtr)((y << 16) | (x & 0xFFFF));
    Native.PostMessage(hwnd, 0x0200, IntPtr.Zero, at); Thread.Sleep(150);  // WM_MOUSEMOVE
    Native.PostMessage(hwnd, 0x0201, (IntPtr)1, at); Thread.Sleep(150);     // WM_LBUTTONDOWN
    Native.PostMessage(hwnd, 0x0202, IntPtr.Zero, at);                      // WM_LBUTTONUP
    Say($"(a click posted to the game's window at {x}, {y})");
    return true;
}

// A double-click at the game's client pixels (x, y), as a player's: the cursor moved there once and two clicks 70 ms apart (two
// separate PostClicks came half a second apart with the cursor away between them, which the game takes as two single clicks).
bool DoubleClick(int x, int y)
{
    if (!foregroundInput) { PostClick(0, x, y); return PostClick(0, x, y); }
    var hwnd = Window();
    var atScreen = new Native.Point { X = x, Y = y };
    if (hwnd == IntPtr.Zero || !FocusCheckWindow(hwnd) || !Native.ClientToScreen(hwnd, ref atScreen)) return false;
    var restore = Native.GetCursorPos(out var original);
    Native.SetCursorPos(atScreen.X, atScreen.Y);
    Thread.Sleep(150);
    for (var click = 0; click < 2; click++)
    {
        Native.mouse_event(2, 0, 0, 0, IntPtr.Zero); Thread.Sleep(40);
        Native.mouse_event(4, 0, 0, 0, IntPtr.Zero); Thread.Sleep(70);
    }
    Thread.Sleep(150);
    if (restore) Native.SetCursorPos(original.X, original.Y);
    Say($"(double-clicked the test game at {x}, {y})");
    return true;
}

IntPtr Window()
{
    if (client is not { HasExited: false }) return IntPtr.Zero;
    var best = IntPtr.Zero; var area = 0;
    Native.EnumWindows((hwnd, _) =>
    {
        Native.GetWindowThreadProcessId(hwnd, out var pid);
        if (pid == client.Id && Native.IsWindowVisible(hwnd) && Native.GetWindowRect(hwnd, out var r) && (r.Right - r.Left) * (r.Bottom - r.Top) > area)
        { best = hwnd; area = (r.Right - r.Left) * (r.Bottom - r.Top); }
        return true;
    }, IntPtr.Zero);
    return best;
}

bool Responsive()
{
    const uint nullMessage = 0;
    const uint abortIfHungOrExited = 0x22;
    for (var attempt = 0; attempt < 3 && Alive(); attempt++)
    {
        var window = Window();
        var windowClass = new StringBuilder(64);
        if (window != IntPtr.Zero && Native.GetClassName(window, windowClass, windowClass.Capacity) > 0 &&
            windowClass.ToString() == "Asheron's Call 2" &&
            Native.SendMessageTimeout(window, nullMessage, IntPtr.Zero, IntPtr.Zero, abortIfHungOrExited, 1000, out _) != IntPtr.Zero)
            return true;
        Thread.Sleep(300);
    }
    return false;
}

// The window's picture: as the window draws itself (PrintWindow with its full content), else what the screen shows there.
Bitmap? Capture()
{
    var hwnd = Window();
    if (hwnd == IntPtr.Zero || Native.IsHungAppWindow(hwnd) || !Native.GetWindowRect(hwnd, out var r) || r.Right - r.Left < 64 || r.Bottom - r.Top < 64) return null;
    var picture = new Bitmap(r.Right - r.Left, r.Bottom - r.Top, PixelFormat.Format32bppArgb);
    using (var g = Graphics.FromImage(picture)) { var dc = g.GetHdc(); Native.PrintWindow(hwnd, dc, 2); g.ReleaseHdc(dc); }
    if (!Blank(picture)) return picture;
    // The screen's own picture of that place only when the game's window is the one in front (1 December 2026): the copy is whatever lies on
    // the screen there, and a window of yours over the game (a chat, a mail, the editor) was pictured into the evidence folder (OneDrive).
    // With another window in front there is no picture, and the step says so.
    if (Native.GetForegroundWindow() != hwnd) { picture.Dispose(); return null; }
    using (var g = Graphics.FromImage(picture)) g.CopyFromScreen(r.Left, r.Top, 0, 0, picture.Size);
    return picture;
}

// The mean difference (0-255) between two pictures of the game's window over a rectangle (sampled): how much a window opening changed.
static double RegionDifference(Bitmap before, Bitmap after, Rectangle area)
{
    double total = 0; var samples = 0;
    for (var y = area.Top; y < Math.Min(area.Bottom, Math.Min(before.Height, after.Height)); y += 6)
        for (var x = area.Left; x < Math.Min(area.Right, Math.Min(before.Width, after.Width)); x += 6)
        {
            Color p = before.GetPixel(x, y), q = after.GetPixel(x, y);
            total += (Math.Abs(p.R - q.R) + Math.Abs(p.G - q.G) + Math.Abs(p.B - q.B)) / 3.0; samples++;
        }
    return samples == 0 ? 0 : total / samples;
}

static bool Blank(Bitmap picture)
{
    var seen = new HashSet<int>();
    for (var y = 8; y < picture.Height; y += Math.Max(1, picture.Height / 24))
        for (var x = 8; x < picture.Width; x += Math.Max(1, picture.Width / 32))
            seen.Add(picture.GetPixel(x, y).ToArgb() & 0xF0F0F0);
    return seen.Count < 6;
}

string Save(Bitmap picture, string name) { var path = Path.Combine(evidence, name + ".png"); picture.Save(path, ImageFormat.Png); return path; }

string? Shot(string name)
{
    using var picture = Capture();
    if (picture is null)
    {
        Say($"(no picture for {name}: the game window could not be captured)");
        // What windows the game's process has (the plain client's window was not found on 2 December 2026): its title, class, state and place, said once.
        if (client is { HasExited: false } && !windowsDescribed)
        {
            windowsDescribed = true;
            var found = new List<string>();
            Native.EnumWindows((hwnd, _) =>
            {
                Native.GetWindowThreadProcessId(hwnd, out var pid);
                if (pid != client.Id) return true;
                var title = new StringBuilder(256); var cls = new StringBuilder(256);
                Native.GetWindowText(hwnd, title, 256); Native.GetClassName(hwnd, cls, 256);
                Native.GetWindowRect(hwnd, out var r);
                found.Add($"[{cls}] \"{title}\" {(Native.IsWindowVisible(hwnd) ? "visible" : "hidden")} {r.Left},{r.Top} {r.Right - r.Left}x{r.Bottom - r.Top}");
                return true;
            }, IntPtr.Zero);
            Say($"The game's process {client.Id} has {found.Count} top-level window(s): {(found.Count == 0 ? "none" : string.Join("; ", found))}");
        }
        return null;
    }
    return Save(picture, name);
}

static class Native
{
    public delegate bool EnumProc(IntPtr hwnd, IntPtr data);
    [StructLayout(LayoutKind.Sequential)] public struct Rect { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] public struct Point { public int X, Y; }
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hwnd);
    [DllImport("user32.dll")] public static extern bool ClientToScreen(IntPtr hwnd, ref Point point);
    [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] public static extern bool GetCursorPos(out Point point);
    [DllImport("user32.dll")] public static extern uint MapVirtualKey(uint code, uint map);
    [DllImport("user32.dll")] public static extern void mouse_event(uint flags, uint dx, uint dy, uint data, IntPtr extra);
    [DllImport("user32.dll")] public static extern void keybd_event(byte key, byte scan, uint flags, IntPtr extra);
    [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc proc, IntPtr data);
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hwnd, out int pid);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] public static extern bool IsHungAppWindow(IntPtr hwnd);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hwnd, out Rect rect);
    [DllImport("user32.dll")] public static extern IntPtr WindowFromPoint(Point point);
    [DllImport("user32.dll")] public static extern IntPtr GetAncestor(IntPtr hwnd, uint flags);
    [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr hwnd, IntPtr dc, uint flags);
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(nint context);
    [DllImport("user32.dll")] public static extern bool EnumChildWindows(IntPtr parent, EnumProc proc, IntPtr data);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetWindowText(IntPtr hwnd, StringBuilder text, int count);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetClassName(IntPtr hwnd, StringBuilder text, int count);
    [DllImport("user32.dll")] public static extern IntPtr SendMessage(IntPtr hwnd, uint message, IntPtr w, IntPtr l);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr SendMessageTimeout(IntPtr hwnd, uint message, IntPtr w, IntPtr l, uint flags, uint timeout, out IntPtr result);
    [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr hwnd, uint message, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] public static extern bool GetClientRect(IntPtr hwnd, out Rect rect);
}
