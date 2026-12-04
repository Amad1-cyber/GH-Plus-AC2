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

        // 0.4.53: Activity leaves out the server's raw request dumps (kept in server.log), but not the lines around them.
        var dump = type.GetMethod("IsRequestDump", BindingFlags.Static | BindingFlags.NonPublic)!;
        bool Dump(string line) => (bool)dump.Invoke(null, [line])!;
        Check(Dump("18:15:47.460   request 0x8212000E #509 from Muda, 184 bytes: 0500000001000000") &&
              Dump("02:28:19.640   Examine request (12 bytes): 020000000000000000000000"),
            "Activity leaves out the raw request dumps");
        Check(!Dump("18:23:34.812 Muda was defeated by Brave Crawlspace Vermin. Vitae 95%.") &&
              !Dump("18:21:00.923   Cutter Beetle (level 2) notices Muda and attacks.") && !Dump("Kingsland is online at https://www.mod-ac2.net/"),
            "and keeps every other server line");
        // 0.4.53: a background host started by an older MOD-AC2S is restarted by a newer launcher (its fixes never reached the game).
        var statusType = assembly.GetType("MODAC2.HostingStatus", throwOnError: true)!;
        var lineType = assembly.GetType("MODAC2.HostingLine", throwOnError: true)!;
        var info = assembly.GetType("MODAC2.AppInfo", throwOnError: true)!;
        var mine = (string)info.GetProperty("BuildNumber", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)!.GetValue(null)!;
        var older = assembly.GetType("MODAC2.BackgroundHost", throwOnError: true)!.GetMethod("IsOlder", BindingFlags.Static | BindingFlags.NonPublic)!;
        bool Older(string build) => (bool)older.Invoke(null, [Activator.CreateInstance(statusType, 1, 2, true, true, "Online", "0.4.47", build, Array.CreateInstance(lineType, 0))])!;
        Check(int.TryParse(mine, out var current) && Older((current - 8).ToString()) && !Older(mine) && !Older((current + 1).ToString()) && !Older("dev"),
            $"a host from an older build ({current - 8}) is restarted; one from this build ({mine}), a newer one or an unnumbered one is kept");
        // The connection's progress (0.9.0 build 204, the 1.0.00 list's "connection progress ends cleanly on success, timeout, cancellation and
        // disconnect; buttons become usable again"): the launcher's own view, as Play drives it.
        {
            var progress = (Control)Field("_connectionProgress");
            var view = progress.GetType();
            T Inner<T>(string name) => (T)view.GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(progress)!;
            void Call(string name, params object[] args) => view.GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(progress, args);
            var steps = (string[])type.GetField("ConnectionSteps", BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null)!;
            void Pump(double seconds) { var until = DateTime.UtcNow.AddSeconds(seconds); while (DateTime.UtcNow < until) { Application.DoEvents(); Thread.Sleep(20); } }
            Label Percent(string step) { var rows = (IDictionary)Inner<object>("_rows"); var row = rows[step]!; return (Label)row.GetType().GetProperty("Percent")!.GetValue(row)!; }
            _ = progress.Handle; // as the window shown: its timers run through the message loop
            // Its own visible flag (the window is not on screen here, so Control.Visible, which asks the parents too, would always say false).
            var getState = typeof(Control).GetMethods(BindingFlags.Instance | BindingFlags.NonPublic).First(m => m.Name == "GetState" && m.GetParameters().Length == 1);
            var visibleFlag = getState.GetParameters()[0].ParameterType is var flagType && flagType.IsEnum ? Enum.ToObject(flagType, 0x2) : (object)0x2;
            bool Shown() => (bool)getState.Invoke(progress, [visibleFlag])!;

            // Success: every step to 100, the state says so, and the view closes by itself, giving the window back.
            Call("Start", [steps]);
            var shown = Shown();
            foreach (var step in steps) Call("Set", step, 100, "done");
            var completed = Inner<Label>("_state").Text.StartsWith("Completed", StringComparison.Ordinal);
            Pump(2.2);
            Check(shown && completed && !Shown(), "a connection that completes says so and its progress closes by itself (success)");

            // A timeout or a disconnect: Play's failure path stops the running bars and says why; the title says the connection stopped.
            Call("Start", [steps]);
            Call("Set", steps[0], 100, "done"); Call("Set", steps[1], 40, "waiting for the world");
            Call("Fail", "The world did not become ready. See Activity.");
            Pump(2.2);
            Check(Inner<Label>("_title").Text == "CONNECTION STOPPED" && Percent(steps[1]).Text == "Stopped" && Percent(steps[0]).Text == "100%" &&
                  Shown() && Inner<Label>("_state").Text.Contains("did not become ready"),
                "a timeout or a lost connection stops the running bar and says why, and stays to be read (it does not close by itself)");

            // Cancelled: Close (the view's own Close link) hides it and the window's own content shows again.
            Call("Close");
            Check(!Shown() && Inner<Label>("_title").Text == "AUTHENTICATION & CONNECTION", "closing it (cancelling) hides it and resets its title");

            // Tried again after the failure: a fresh start shows every step waiting again.
            Call("Start", [steps]);
            Check(Shown() && steps.All(step => Percent(step).Text == "Waiting") && Inner<Label>("_title").Text == "AUTHENTICATION & CONNECTION",
                "Play again after a failure starts every step afresh");
            Call("Close");

            // The buttons: Play's end (its finally) is SetBusy(false), whatever happened; Play and the others are usable again.
            var setBusy = type.GetMethod("SetBusy", BindingFlags.Instance | BindingFlags.NonPublic)!;
            setBusy.Invoke(form, [true]);
            var play = type.GetFields(BindingFlags.Instance | BindingFlags.NonPublic).Where(f => typeof(Button).IsAssignableFrom(f.FieldType))
                .Select(f => (Button)f.GetValue(form)!).FirstOrDefault(b => b.Text.Contains("Play", StringComparison.OrdinalIgnoreCase));
            var busy = play is not null && !play.Enabled;
            setBusy.Invoke(form, [false]);
            Check(play is not null && busy && play.Enabled, $"while Play runs its button is off; when it ends, success or not, it is usable again ({play?.Text})");
        }

        Console.WriteLine(failures == 0 ? "ALL LAUNCHER LOG CHECKS PASSED" : $"{failures} FAILED");
        return failures;
    }
}
