namespace GameplayReplay;

/// <summary>
/// A look into a running test server, not a test: enters the world with a new character, says each chat command given (for
/// example <c>"@xp 1000|@npcs|@goto Arwic"</c>, separated by <c>|</c>), and prints every chat line the server answers with.
/// <c>GameplayReplay probe PORT world.json "COMMANDS"</c>.
/// </summary>
internal static class ProbeScenario
{
    public static int Run(int port, string commands)
    {
        using var c = new ReplayClient(port);
        if (c.Connect() is { } error) { Console.WriteLine($"login failed: {error}"); return 1; }
        var id = c.CreateCharacter("Prober");
        if (id.id == 0 || !c.EnterWorld(id)) { Console.WriteLine("could not enter the world"); return 1; }
        c.SceneRenderingComplete(); c.Collect(1.5);
        foreach (var command in commands.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            c.Drain();
            c.Script(Wire.SayRequest, Wire.Text(command));
            c.Collect(1.5);
            Console.WriteLine($"> {command}");
            foreach (var line in Wire.Chats(c.Inbox)) Console.WriteLine($"  {line}");
        }
        c.Drain();
        c.LeaveWorld(); c.Collect(0.5); c.Drain();
        c.DeleteCharacter(id); c.Collect(0.5);
        c.Logoff();
        return 0;
    }
}
