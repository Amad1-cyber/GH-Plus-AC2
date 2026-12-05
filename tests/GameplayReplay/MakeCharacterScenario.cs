namespace GameplayReplay;

/// <summary>
/// Not a replay phase: makes one character for the account in REPLAY_ACCOUNT and signs off (1.0.00's one-click Play check, build
/// 205: "an existing account that needs its first password set" is an account with characters and no password, and the launcher's
/// Play has to let it choose one). Run against the world's own loopback port on the host PC, where the bridge itself signs in; the
/// account gets no password that way, as accounts made before passwords had none.
/// </summary>
internal static class MakeCharacterScenario
{
    public static int Run(int port, string name)
    {
        using var c = new ReplayClient(port);
        var error = c.Connect();
        if (error is not null) { Console.WriteLine($"FAIL  sign-in as {ReplayClient.Account}: {error}"); return 1; }
        var existing = c.Characters.FirstOrDefault(x => x.name == name);
        if (existing is not null) { Console.WriteLine($"PASS  {ReplayClient.Account} already has {name}"); c.Logoff(); return 0; }
        var id = c.CreateCharacter(name);
        c.Collect(0.5);
        Console.WriteLine(id.id != 0 ? $"PASS  {ReplayClient.Account} now has the character {name} (0x{id.id:X16})" : $"FAIL  {name} was not created");
        c.Logoff();
        return id.id != 0 ? 0 : 1;
    }

    /// <summary>Deletes that character again once the check is done.</summary>
    public static int Remove(int port, string name)
    {
        using var c = new ReplayClient(port);
        var error = c.Connect();
        if (error is not null) { Console.WriteLine($"FAIL  sign-in as {ReplayClient.Account}: {error}"); return 1; }
        var existing = c.Characters.FirstOrDefault(x => x.name == name);
        if (existing is null) { Console.WriteLine($"PASS  {ReplayClient.Account} has no {name}"); c.Logoff(); return 0; }
        c.DeleteCharacter(existing.id); c.Collect(0.5); c.Logoff();
        Console.WriteLine($"PASS  {name} deleted from {ReplayClient.Account}");
        return 0;
    }
}
