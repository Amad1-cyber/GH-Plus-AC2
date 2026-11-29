// SPDX-License-Identifier: AGPL-3.0-only
using System.Globalization;

namespace MODAC2.Server;

internal sealed partial class GameServer
{
    /// <summary>
    /// <c>@dungeons</c>: the dungeons that suit the player's level best, with where their nearest hall portal stands;
    /// <c>@dungeons NAME</c> searches them all. Available to every player.
    /// </summary>
    private bool HandleDungeonCommand(Connection client, string text)
    {
        var command = text.Trim();
        if (!command.Equals("@dungeons", StringComparison.OrdinalIgnoreCase) && !command.StartsWith("@dungeons ", StringComparison.OrdinalIgnoreCase)) return false;
        if (_world is null || client.Playing is not { } character) return true;
        var dungeons = _world.Population.DungeonList;
        if (dungeons.Count == 0) { client.Send(Script2002.Chat("No dungeon portals are set up (content/dungeons.json).")); return true; }
        var name = command.Length > 9 ? command[9..].Trim() : "";
        var chosen = (name.Length > 0
                ? dungeons.Where(d => d.Name.Contains(name, StringComparison.OrdinalIgnoreCase))
                : dungeons.Where(d => d.Entrances[0].Portal.RequiredLevel <= character.Level)
                    .OrderBy(d => Math.Abs((long)d.TypicalLevel - character.Level)).ThenBy(d => d.TypicalLevel))
            .Take(8).ToList();
        if (chosen.Count == 0)
        {
            client.Send(Script2002.Chat(name.Length > 0 ? $"No dungeon matches \"{name}\"." : "No dungeon is open to your level yet.", 8));
            return true;
        }
        if (name.Length == 0)
            client.Send(Script2002.Chat($"{dungeons.Count} dungeons have portals in the halls beside {string.Join(" and ", dungeons[0].Entrances.Select(e => e.Hall))}. " +
                                        "These suit your level best (@dungeons NAME searches them all):", 8));
        var at = Position(character);
        foreach (var dungeon in chosen)
        {
            var (hall, portal) = dungeon.Entrances.OrderBy(e => WorldPopulation.Distance(at, e.Portal.At) is var d && float.IsFinite(d) ? d : float.MaxValue).First();
            var distance = WorldPopulation.Distance(at, portal.At);
            var where = $"its portal stands in the hall beside {hall}";
            if (float.IsFinite(distance) && OutdoorGrid.IsOutdoor(at.Cell))
            {
                var dx = portal.At.X - at.X + ((int)(portal.At.Cell >> 24) - (int)(at.Cell >> 24)) * OutdoorGrid.Block;
                var dy = portal.At.Y - at.Y + ((int)((portal.At.Cell >> 16) & 255) - (int)((at.Cell >> 16) & 255)) * OutdoorGrid.Block;
                where += distance < 5 ? ", right here" : $", {distance.ToString("0", CultureInfo.InvariantCulture)} m to the {WorldEventsContent.Compass(dx, dy)}";
            }
            var levels = dungeon.MaxLevel > dungeon.MinLevel ? $"levels {dungeon.MinLevel}-{dungeon.MaxLevel}, mostly {dungeon.TypicalLevel}" : $"level {dungeon.MinLevel}";
            client.Send(Script2002.Chat($"{char.ToUpperInvariant(dungeon.Name[0])}{dungeon.Name[1..]}: {levels}, {dungeon.Creatures} creature(s); {where}.{WardenLine(dungeon.Landblock)}", 8));
        }
        return true;
    }
}
