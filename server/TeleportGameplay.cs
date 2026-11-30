namespace MODAC2.Server;

/// <summary>
/// The host's own teleport (0.4.54): <c>@tp PLACE</c> takes a character the host allows, and only that character on its own
/// account, to a town, next to a person (any townsperson or NPC whose name holds PLACE), to a conflict zone, or home to the
/// lifestone it is bound to. The allowed pairs are "account/character" in <c>teleporters.json</c> beside the saved characters
/// (read at every use, like admins.json; never in a package or the source). Nobody else can use it. The 2002 game draws its map
/// itself and sends the server nothing when the map is clicked (its script library has no map package), so the server cannot
/// see a map click or the T key.
/// </summary>
internal sealed partial class GameServer
{
    private AdminList? _teleporters;
    private AdminList Teleporters => _teleporters ??= new AdminList(Path.Combine(Path.GetDirectoryName(_characters.FilePath)!, "teleporters.json"));

    private bool HandleTeleportCommand(Connection client, string text)
    {
        var command = text.Trim();
        if (!command.StartsWith("@tp", StringComparison.OrdinalIgnoreCase) || command.Length > 3 && command[3] != ' ') return false;
        if (client.Playing is not { } character || _world is null) return true;
        if (!Teleporters.Contains($"{client.Account}/{character.Name}"))
        { client.Send(Script2002.Chat("Only the host's own character can teleport.")); return true; }
        var wanted = command.Length > 3 ? command[3..].Trim() : "";
        if (wanted.Length == 0)
        { client.Send(Script2002.Chat("Use @tp followed by a place: a town, a person, a conflict zone, or home.")); return true; }
        if (character.Health == 0) { client.Send(Script2002.Chat("You must be alive to teleport.")); return true; }

        if (wanted.Equals("home", StringComparison.OrdinalIgnoreCase) || wanted.Equals("lifestone", StringComparison.OrdinalIgnoreCase))
        {
            Relocate(client, character.Binding ?? Appearance.Find(character.Species, character.Sex)!.Start);
            client.Send(Script2002.Chat(character.Binding is null ? "You teleport to your starting place." : "You teleport to your lifestone.", 8));
            return true;
        }
        if (Events.Towns.FirstOrDefault(t => t.Name.Contains(wanted, StringComparison.OrdinalIgnoreCase)) is { } town)
        {
            var arrival = new Placement(town.Cell, town.X, town.Y, town.Z, 0);
            Relocate(client, _world.Population.Surfaces.NearestGround(arrival) ?? arrival);
            client.Send(Script2002.Chat($"You teleport to {town.Name}.", 8));
            return true;
        }
        if (GoToZone(client, wanted)) return true; // a conflict zone (PvpGameplay.cs), with its own word
        var from = Position(character);
        var npc = _world.Population.Actors.Values.Where(a => a.IsNpc && a.Name.Contains(wanted, StringComparison.OrdinalIgnoreCase))
            .OrderBy(a => a.Name.Equals(wanted, StringComparison.OrdinalIgnoreCase) ? 0 : 1)
            .ThenBy(a => WorldPopulation.Distance(from, a.At) is var d && float.IsFinite(d) ? d : float.MaxValue).FirstOrDefault();
        if (npc is null) { client.Send(Script2002.Chat($"No place or person matches \"{wanted}\".")); return true; }
        var beside = OutdoorGrid.IsOutdoor(npc.At.Cell)
            ? OutdoorGrid.Offset(npc.At.Cell, npc.At.X, npc.At.Y, -2, 0) is var (cell, x, y) ? new Placement(cell, x, y, npc.At.Z, 64) : npc.At
            : npc.At with { X = npc.At.X - 1.5f, Heading = 64 };
        Relocate(client, beside);
        client.Send(Script2002.Chat($"You teleport to {npc.Name}.", 8));
        return true;
    }
}
