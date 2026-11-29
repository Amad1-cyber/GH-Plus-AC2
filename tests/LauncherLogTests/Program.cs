using System.Collections;
using System.Reflection;
using System.Windows.Forms;

internal static class Program
{
    [STAThread]
    private static int Main()
    {
        var failures = 0;
        void Check(bool ok, string what) { Console.WriteLine($"{(ok ? "PASS" : "FAIL")}  {what}"); if (!ok) failures++; }
        var assembly = Assembly.Load("MOD-AC2S");
        var type = assembly.GetType("MODAC2.MainForm", throwOnError: true)!;
        using var form = (Form)Activator.CreateInstance(type, [false])!;
        object Field(string name) => type.GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(form)!;
        var log = (RichTextBox)Field("_log");
        var method = type.GetMethod("Log", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var kind = Enum.Parse(assembly.GetType("MODAC2.LogKind")!, "Info");
        var at = new DateTime(2002, 11, 22, 0, 33, 23);
        void Record(string text, DateTime timestamp) => method.Invoke(form, [text, kind, timestamp]);
        Check(!log.IsHandleCreated, "Activity starts hidden with its text control not yet created");
        Record("queued-first-marker", at);
        Record("queued-second-marker", at.AddMinutes(1));
        Check(((ICollection)Field("_pendingLog")).Count >= 2, "messages queue while Activity is hidden");
        _ = log.Handle; // creates the native text control off screen and flushes through the real HandleCreated event
        Check(log.Text.Contains("00:33:23  queued-first-marker"), "opening Activity keeps the first message's original timestamp");
        Check(log.Text.Contains("00:34:23  queued-second-marker"), "queued messages retain distinct original timestamps");
        Check(log.Text.IndexOf("queued-first-marker", StringComparison.Ordinal) < log.Text.IndexOf("queued-second-marker", StringComparison.Ordinal),
            "the queued messages keep their order");
        Check(((ICollection)Field("_pendingLog")).Count == 0, "flushing empties the pending queue");
        type.GetMethod("FlushPendingLog", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(form, null);
        Check(log.Text.Split("queued-first-marker").Length == 2, "opening or flushing again does not duplicate old messages");
        Record("immediate-marker", at.AddMinutes(2));
        Check(log.Text.Contains("00:35:23  immediate-marker"), "messages written after Activity opens use their supplied timestamp too");

        // The watchdog (0.4.44): at most three automatic restarts in ten minutes, then the host decides; later, it may again.
        var may = type.GetMethod("WatchdogMayRestart", BindingFlags.Static | BindingFlags.NonPublic)!;
        var restarts = new Queue<DateTime>();
        bool Allowed(DateTime now) => (bool)may.Invoke(null, [restarts, now])!;
        Check(Allowed(at) && Allowed(at.AddMinutes(1)) && Allowed(at.AddMinutes(2)) && !Allowed(at.AddMinutes(3)),
            "the watchdog restarts a crashed server at most three times in ten minutes");
        Check(Allowed(at.AddMinutes(11)) && restarts.Count == 3, "after ten quiet minutes it may restart again (only the last ten minutes count)");
        Console.WriteLine(failures == 0 ? "ALL LAUNCHER LOG CHECKS PASSED" : $"{failures} FAILED");
        return failures;
    }
}
