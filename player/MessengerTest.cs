using System.Collections.Concurrent;
using System.Text.Json;
using System.Windows.Forms;
using MODAC2.Online;
using MODAC2.Server;

namespace MODAC2.Player;

/// <summary>
/// The messenger over a real bridge, without a window (<c>tests\Run-MessengerTest.ps1</c>): <c>--messenger-test --link LINK --accounts DIR --report FILE</c>. The accounts alice, bob and
/// dora get passwords in DIR's accounts.json (the bridge's own folder), then the checks run through the same bridge client the Player's Messenger window uses. PASS/FAIL lines go to the
/// report file; the exit code is the number of failures.
/// </summary>
internal static class MessengerTest
{
    private sealed class Seat(MessengerClient client)
    {
        public MessengerClient Client { get; } = client;
        public ConcurrentQueue<JsonElement> Pushes { get; } = new();
    }

    public static int Run(string[] args)
    {
        string Arg(string name) { var i = Array.IndexOf(args, name); return i >= 0 && i + 1 < args.Length ? args[i + 1] : ""; }
        var report = Arg("--report");
        var lines = new List<string>(); var failures = 0;
        void Check(bool ok, string what) { lines.Add($"{(ok ? "PASS" : "FAIL")}  {what}"); if (!ok) failures++; if (report.Length > 0) File.WriteAllLines(report, lines); }
        try { Go(Arg("--link"), Arg("--accounts"), Check); Windows(Arg("--link"), Arg("--accounts"), Check); }
        catch (Exception ex) { Check(false, $"the messenger checks stopped: {ex.GetType().Name}: {ex.Message}"); }
        if (report.Length > 0) File.WriteAllLines(report, lines);
        return failures;
    }

    /// <summary>The Messenger window itself against the bridge: two windows (erin's and finn's), driven through their own actions, with their conversations kept in files.</summary>
    private static void Windows(string link, string accountsFolder, Action<bool, string> check)
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        var accounts = new AccountPasswords(Path.Combine(accountsFolder, "accounts.json"));
        foreach (var name in new[] { "erin", "finn" }) accounts.Set(name, name + "-secret-1", DateTimeOffset.Now);
        var folders = new[] { "erin", "finn" }.ToDictionary(n => n, n => Directory.CreateDirectory(Path.Combine(accountsFolder, "window-" + n)).FullName);
        bool Pump(Func<bool> done, double seconds = 10)
        {
            var until = DateTime.UtcNow.AddSeconds(seconds);
            while (DateTime.UtcNow < until) { Application.DoEvents(); if (done()) return true; Thread.Sleep(30); }
            Application.DoEvents();
            return done();
        }
        MessengerForm Open(string name)
        {
            var form = new MessengerForm(new PlayerVault.Secret(name + "-secret-1", link), name, folders[name]) { StartPosition = FormStartPosition.Manual, Location = new System.Drawing.Point(-3000, -3000), ShowInTaskbar = false };
            form.Show();
            return form;
        }
        void Do(Task task) { Pump(() => task.IsCompleted); }
        var erin = Open("erin"); var finn = Open("finn");
        check(Pump(() => erin.Connected && finn.Connected && erin.StatusText.StartsWith("Signed in as erin") && finn.StatusText.StartsWith("Signed in as finn")), $"two Messenger windows sign in and say so ({erin.StatusText} | {finn.StatusText})");
        Do(erin.AddFriendForTestAsync("finn"));
        check(erin.Lists("finn") && erin.StateOf("finn") == "online" && erin.StatusText.Contains("finn is on your friends list"), $"erin adds finn in her window and sees him online ({erin.StatusText})");
        check(Pump(() => finn.UnreadOf(MessengerForm.NoticesName) == 1) && finn.Said(MessengerForm.NoticesName).Any(l => l.Contains("erin added you")), "finn's window shows the note that erin added him, as unread");
        Do(erin.SendForTestAsync("finn", "hello finn"));
        check(Pump(() => finn.Said("erin").Contains("hello finn")) && finn.Lists("erin") && finn.UnreadOf("erin") == 1 && erin.Said("finn").Contains("me: hello finn"),
            "erin's message arrives in finn's window at once, from someone not yet his friend, unread; erin's own shows it as hers");
        Do(finn.AddFriendForTestAsync("erin"));
        Do(finn.SendForTestAsync("erin", "hello erin"));
        check(Pump(() => erin.Said("finn").Contains("hello erin")), "finn adds her and answers; it arrives in erin's window");
        finn.Close(); finn.Dispose();
        check(Pump(() => erin.StateOf("finn") == "offline"), "when finn closes his window erin's list shows him offline");
        Do(erin.SendForTestAsync("finn", "are you back?"));
        check(erin.StatusText.Contains("waits for them"), $"a message to a friend whose window is closed says it waits ({erin.StatusText})");
        finn = Open("finn");
        check(Pump(() => finn.Connected && finn.Said("erin").Contains("are you back?")), "finn's window, opened again, brings the message that waited");
        check(finn.Said("erin").Contains("hello erin") || finn.Said("erin").Contains("me: hello erin"), "and his earlier talk with erin is still there, kept in his own file on this PC");
        check(Pump(() => erin.StateOf("finn") == "online"), "erin's list shows him online again");
        erin.Close(); finn.Close(); erin.Dispose(); finn.Dispose();
    }

    private static void Go(string link, string accountsFolder, Action<bool, string> check)
    {
        if (!TunnelLink.TryParse(link, out var endpoint, out var token)) { check(false, "the bridge's link could not be read"); return; }
        var store = new AccountPasswords(Path.Combine(accountsFolder, "accounts.json"));
        foreach (var name in new[] { "alice", "bob", "dora" }) store.Set(name, name + "-secret-1", DateTimeOffset.Now);
        string Password(string account) => account + "-secret-1";

        Seat? Open(string account, out string? problem, string? password = null)
        {
            var (client, why) = new TunnelClient(endpoint, token, 0, account, password ?? Password(account), lan: false).OpenMessengerAsync(CancellationToken.None).GetAwaiter().GetResult();
            problem = why;
            if (client is null) return null;
            var seat = new Seat(client);
            client.Pushed += push => seat.Pushes.Enqueue(push);
            return seat;
        }
        bool WaitFor(Func<bool> done, double seconds = 5)
        {
            var until = DateTime.UtcNow.AddSeconds(seconds);
            while (DateTime.UtcNow < until) { if (done()) return true; Thread.Sleep(50); }
            return done();
        }
        JsonElement Ask(Seat seat, string op, params (string Key, object? Value)[] fields) =>
            seat.Client.RequestAsync(op, fields.ToDictionary(f => f.Key, f => f.Value)).GetAwaiter().GetResult();
        bool Ok(JsonElement answer) => answer.TryGetProperty("ok", out var ok) && ok.ValueKind == JsonValueKind.True;
        string Error(JsonElement answer) => answer.TryGetProperty("error", out var e) ? e.GetString() ?? "" : "";
        bool Pushed(Seat seat, Func<JsonElement, bool> match) => seat.Pushes.Any(match);
        bool Message(JsonElement p, string from, string text) => p.TryGetProperty("push", out var k) && k.GetString() == "message" && p.GetProperty("from").GetString() == from && p.GetProperty("text").GetString() == text;
        bool Presence(JsonElement p, string name, string state) => p.TryGetProperty("push", out var k) && k.GetString() == "presence" && p.GetProperty("name").GetString() == name && p.GetProperty("state").GetString() == state;

        // ---- signing in ----
        var wrong = Open("alice", out var wrongWhy, password: "not-the-password");
        check(wrong is null && wrongWhy is not null && wrongWhy.Contains("Wrong password"), $"a wrong password is refused with the host's words ({wrongWhy})");
        var stranger = Open("nobody-here", out var strangerWhy);
        check(stranger is null && strangerWhy is not null && strangerWhy.Contains("no password"), $"an account that has no password cannot open the messenger ({strangerWhy})");
        var al = Open("alice", out var aliceWhy);
        check(al is not null, "alice signs in to the messenger" + (aliceWhy is null ? "" : $": {aliceWhy}"));
        if (al is null) return;
        var second = Open("alice", out _); // (a second session of the same account: another PC)
        check(second is not null, "the same account may hold a second messenger session");
        second?.Client.Dispose();
        var bo = Open("bob", out var bobWhy);
        check(bo is not null, "bob signs in to the messenger" + (bobWhy is null ? "" : $": {bobWhy}"));
        if (bo is null) return;

        // ---- the friends list ----
        var empty = Ask(al, "contacts");
        check(Ok(empty) && empty.GetProperty("contacts").GetArrayLength() == 0, "a new account's friends list is empty");
        var add = Ask(al, "add", ("name", "bob"));
        check(Ok(add) && add.GetProperty("name").GetString() == "bob" && add.GetProperty("state").GetString() == "online", "alice adds bob, who is online");
        check(WaitFor(() => Pushed(bo, p => Message(p, "", "alice added you to their friends list."))), "bob is told at once that alice added him");
        check(!Ok(Ask(al, "add", ("name", "bob"))) && Error(Ask(al, "add", ("name", "BOB"))).Contains("already"), "a friend cannot be added twice (names are not case-sensitive)");
        check(Error(Ask(al, "add", ("name", "alice"))).Contains("own account"), "one's own account cannot be added");
        check(Error(Ask(al, "add", ("name", "ghost"))).Contains("no account named 'ghost'"), "an account the world does not have cannot be added");
        var listed = Ask(al, "contacts");
        check(Ok(listed) && listed.GetProperty("contacts").EnumerateArray().Any(c => c.GetProperty("name").GetString() == "bob" && c.GetProperty("state").GetString() == "online"), "the friends list shows bob online");

        // ---- messages ----
        var sent = Ask(al, "send", ("to", "bob"), ("text", "hello bob"));
        check(Ok(sent) && sent.GetProperty("delivered").GetBoolean(), "a message to an account that is signed in is delivered");
        check(WaitFor(() => Pushed(bo, p => Message(p, "alice", "hello bob"))), "and bob's messenger receives it at once");
        check(!Ok(Ask(al, "send", ("to", "bob"), ("text", ""))) && Error(Ask(al, "send", ("to", "bob"), ("text", new string('x', 501)))).Contains("500"), "an empty message, and one of over 500 characters, are refused");
        check(Error(Ask(al, "send", ("to", "ghost"), ("text", "hi"))).Contains("no account"), "a message to an account the world does not have is refused");
        var waitingBob = Ask(bo, "waiting");
        var ids = waitingBob.GetProperty("messages").EnumerateArray().Select(m => m.GetProperty("id").GetInt64()).ToList();
        check(Ok(waitingBob) && ids.Count == 2, $"what bob's Player has not confirmed waits for him ({ids.Count} messages)");
        check(Ok(Ask(bo, "ack", ("ids", ids))) && Ask(bo, "waiting").GetProperty("messages").GetArrayLength() == 0, "and stops waiting once he confirms it");

        // ---- presence ----
        bo.Client.Dispose();
        check(WaitFor(() => Pushed(al, p => Presence(p, "bob", "offline"))), "alice is told when bob closes his messenger");
        var offline = Ask(al, "send", ("to", "bob"), ("text", "are you there?"));
        check(Ok(offline) && !offline.GetProperty("delivered").GetBoolean() && offline.GetProperty("state").GetString() == "offline", "a message to an account that is not signed in is kept, and alice is told he is offline");
        bo = Open("bob", out _)!;
        check(WaitFor(() => Pushed(al, p => Presence(p, "bob", "online"))), "alice is told when bob comes back");
        var back = Ask(bo, "waiting");
        check(Ok(back) && back.GetProperty("messages").EnumerateArray().Any(m => m.GetProperty("text").GetString() == "are you there?" && m.GetProperty("from").GetString() == "alice"), "and the message sent while he was away is there at his next sign-in");

        // ---- removing a friend and the limits ----
        check(Ok(Ask(al, "remove", ("name", "bob"))) && !Ok(Ask(al, "remove", ("name", "bob"))), "a friend is removed once");
        var refused = 0; var accepted = 0;
        for (var i = 0; i < 40; i++) { if (Ok(Ask(al, "send", ("to", "bob"), ("text", $"flood {i}")))) accepted++; else refused++; }
        check(accepted <= 30 && refused > 0, $"an account cannot flood: {accepted} of 40 messages in a moment went through, {refused} were refused");
        var friends = 0;
        foreach (var name in new[] { "bob", "dora" }) if (Ok(Ask(al, "add", ("name", name)))) friends++;
        check(friends == 2, "friends can be added again, several of them");
        al.Client.Dispose(); bo.Client.Dispose();
    }
}
