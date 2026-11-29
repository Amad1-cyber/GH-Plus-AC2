// SPDX-License-Identifier: AGPL-3.0-only
using System.Text.Json;
using AC2RE.Definitions;

namespace MODAC2.Server;

/// <summary>
/// Kingsland's dungeon portals (<c>content/dungeons.json</c>, editable by the host). In the 2002 game files no portal leads from
/// the surface into a dungeon (of the routes that end underground, every one starts underground), so each town listed as a
/// hall gets a portal hall beside it with a portal to every dungeon, and every dungeon gets an exit portal back. A dungeon
/// is the indoor rooms of one landblock that hold creatures. The portals are drawn with the 2002 portal model most of the
/// world's portals use, stand on ground sampled from the 2002 terrain, and ask for at least the dungeon's weakest creature
/// level minus a margin. Arrival is at a place where something of the dungeon already stands (its own exit portal when the
/// data has one, else beside its weakest creature).
/// </summary>
internal static class DungeonPortals
{
    /// <summary>A dungeon: its creatures' lowest, typical (median) and highest level, and its portals.</summary>
    internal sealed record Dungeon(uint Landblock, string Name, uint MinLevel, uint TypicalLevel, uint MaxLevel, int Creatures, Placement Inside,
        List<(string Hall, WorldActor Portal)> Entrances, WorldActor Exit);

    private const ulong PortalIds = 0x8140EC0000000000UL;

    /// <summary>Names for dungeons a live-world update opened (LiveWorld), by landblock.</summary>
    internal static readonly Dictionary<uint, string> ExtraNames = new();
    private static readonly (string Name, Placement At)[] Towns =
    [
        ("Arwic", new(0x75B90031, 131.13126f, 13.535009f, 126.6f, 0)),
        ("the Lugian halls", new(0x58740039, 147.74f, 15.13f, 161.75f, 0)),
    ];

    internal static List<Dungeon> Add(WorldPopulation population, DatReader portal, DatReader cells, string contentPath)
    {
        var names = new Dictionary<uint, string>();
        var halls = Towns.Select(t => t.Name).ToList();
        uint margin = 3;
        if (File.Exists(contentPath))
            try
            {
                using var document = JsonDocument.Parse(File.ReadAllText(contentPath));
                var root = document.RootElement;
                if (root.TryGetProperty("names", out var named) && named.ValueKind == JsonValueKind.Object)
                    foreach (var entry in named.EnumerateObject())
                        if (uint.TryParse(entry.Name.Replace("0x", "", StringComparison.OrdinalIgnoreCase), System.Globalization.NumberStyles.HexNumber, null, out var block) &&
                            block <= 0xFFFF && entry.Value.ValueKind == JsonValueKind.String && entry.Value.GetString() is { Length: > 0 } name)
                            names[block] = name;
                        else Log.Warn($"Dungeons: the name for '{entry.Name}' is left out: it needs a landblock such as \"0x7CB9\" and a name.");
                if (root.TryGetProperty("halls", out var listed) && listed.ValueKind == JsonValueKind.Array)
                {
                    halls = listed.EnumerateArray().Select(v => v.GetString() ?? "").Where(n => Towns.Any(t => t.Name.Equals(n, StringComparison.OrdinalIgnoreCase))).ToList();
                    foreach (var unknown in listed.EnumerateArray().Select(v => v.GetString() ?? "").Where(n => !Towns.Any(t => t.Name.Equals(n, StringComparison.OrdinalIgnoreCase))))
                        Log.Warn($"Dungeons: no portal hall for '{unknown}': a hall can stand beside a town of events.json (Kingsland keeps one, beside the Lugian halls).");
                }
                if (root.TryGetProperty("levelMargin", out var m) && m.TryGetUInt32(out var parsed) && parsed <= 100) margin = parsed;
            }
            catch (JsonException ex) { Log.Warn($"Dungeons: content/dungeons.json could not be read ({ex.Message}); generated names are used."); }

        var model = population.Actors.Values.Where(a => a.IsPortal).GroupBy(a => (a.Entity, a.Visual)).OrderByDescending(g => g.Count()).FirstOrDefault()?.First();
        if (model is null || halls.Count == 0) { Log.Warn("Dungeons: no portal model or no hall, so no dungeon portals."); return []; }

        var dungeons = new List<Dungeon>();
        var ground = new TerrainGround(portal, cells);
        var slot = new int[Towns.Length];
        var underground = population.Actors.Values.Where(a => !a.Temporary && OutdoorGrid.IsIndoor(a.At.Cell))
            .GroupBy(a => a.At.Cell >> 16).Where(g => g.Any(a => a.IsCreature)).OrderBy(g => g.Key).ToList();
        foreach (var group in underground)
        {
            var block = group.Key;
            var creatures = group.Where(a => a.IsCreature).ToList();
            var exitName = group.Where(a => a.IsPortal && a.Name.StartsWith("Exit from ", StringComparison.OrdinalIgnoreCase)).Select(a => a.Name[10..].Trim()).FirstOrDefault();
            var most = creatures.GroupBy(a => a.Name).OrderByDescending(g => g.Count()).ThenBy(g => g.Key).First().Key;
            var name = names.GetValueOrDefault(block) ?? ExtraNames.GetValueOrDefault(block) ??
                       (exitName is { Length: > 0 } ? exitName : $"the lair of the {WorldEventsContent.Plural(most)}");
            var arrival = ArrivalIn(population, group.ToList(), creatures);
            var inside = population.Surfaces.NearestGround(arrival) ?? arrival;
            var low = creatures.Min(a => a.Level); var high = creatures.Max(a => a.Level);
            // The typical creature decides who may go in: one weak straggler does not make a deep dungeon a beginner's.
            var typical = creatures.Select(a => a.Level).Order().ElementAt(creatures.Count / 2);
            var required = Math.Max(1, typical > margin ? typical - margin : 1);
            var entrances = new List<(string, WorldActor)>();
            foreach (var hall in halls)
            {
                var townIndex = Array.FindIndex(Towns, t => t.Name.Equals(hall, StringComparison.OrdinalIgnoreCase));
                var town = Towns[townIndex];
                Placement? at = null;
                // A grid on the other side of the arrival point from the NPCs' gathering place, four metres apart.
                while (at is null && slot[townIndex] < 400)
                {
                    var s = slot[townIndex]++;
                    var (cell, x, y) = OutdoorGrid.Offset(town.At.Cell, town.At.X, town.At.Y, 6 + 4 * (s % 6), 6 + 4 * (s / 6));
                    if (ground.At(cell, x, y) is not { } z) continue;
                    var spot = new Placement(cell, x, y, z + 0.05f, 0);
                    if (population.Near(spot, 3).Any(a => WorldPopulation.Distance(spot, a.At) < 2.5f)) continue;
                    at = spot;
                }
                if (at is null) { Log.Warn($"Dungeons: no free place in the portal hall beside {town.Name} for {name}."); continue; }
                var entrance = new WorldActor
                {
                    Id = PortalIds | ((ulong)townIndex << 32) | block, Entity = model.Entity, Visual = model.Visual, Type = model.Type,
                    At = at, SpawnAt = at, Orientation = model.Orientation, Scale = model.Scale,
                    Name = $"Portal to {name}", Destination = inside, RequiredLevel = required,
                    Description = $"Leads into {name}: {creatures.Count} creature(s), level {low}{(high > low ? $" to {high}, mostly {typical}" : "")}." +
                                  (required > 1 ? $" For level {required} and above." : "")
                };
                population.Add(entrance);
                entrances.Add((town.Name, entrance));
            }
            if (entrances.Count == 0) continue;
            // Out again: to the hall beside the traveller's own town (GameServer picks it), else the first hall.
            var exit = new WorldActor
            {
                Id = PortalIds | 0xFF00000000UL | block, Entity = model.Entity, Visual = model.Visual, Type = model.Type,
                At = inside, SpawnAt = inside, Orientation = model.Orientation, Scale = model.Scale,
                Name = "Exit to the portal hall", Destination = Beside(entrances[0].Item2.At, population.Surfaces),
                HallExits = entrances.Select(e => (e.Item1, Beside(e.Item2.At, population.Surfaces))).ToList(),
                Description = $"Leads out of {name}, back to the portal hall."
            };
            population.Add(exit);
            dungeons.Add(new Dungeon(block, name, low, typical, high, creatures.Count, inside, entrances, exit));
        }
        // Recorded exits whose destination the captures lack (0.4.50, found by the world audit: "Quick Exit to Lost Wish",
        // "Quick Exit to the Esper Reaches", "Exit from Fiery Crypt"): they lead out to the portal hall as the dungeon's own exit
        // does, the hall beside the traveller's town (their own dungeon's exit when it has one, else any dungeon's).
        // Only recorded exits ("… Exit …"): vault entrances stand in one-room buildings too, and the vaults give them their own
        // destinations later (VaultGlyphs).
        foreach (var stray in population.Actors.Values.Where(a => a.IsPortal && a.Destination is null && a.HallExits is null && OutdoorGrid.IsIndoor(a.At.Cell) &&
                     a.RequiredGlyph is null && a.Name.Contains("Exit", StringComparison.OrdinalIgnoreCase)).ToList())
        {
            var exit = dungeons.FirstOrDefault(d => d.Landblock == stray.At.Cell >> 16)?.Exit ?? dungeons.FirstOrDefault()?.Exit;
            if (exit is null) break;
            stray.Destination = exit.Destination; stray.HallExits = exit.HallExits;
            if (stray.Description.Length == 0) stray.Description = "Leads out, back to the portal hall.";
        }
        return dungeons;
    }

    /// <summary>Two metres in front of a hall portal (the traveller does not land on it).</summary>
    private static Placement Beside(Placement portal, SurfacePlacement surfaces)
    {
        var (cell, x, y) = OutdoorGrid.Offset(portal.Cell, portal.X, portal.Y, 0, -2);
        var arrival = new Placement(cell, x, y, portal.Z, 0);
        return surfaces.NearestGround(arrival) ?? arrival;
    }

    /// <summary>
    /// Where a traveller arrives in a dungeon: at its own exit portal when the data places one (that is where the game had
    /// people come in), else at another of its non-creature objects, else beside its weakest creature, a step towards the
    /// middle of that creature's room. Every one of these is a place the 2002 data puts something on the floor.
    /// </summary>
    private static Placement ArrivalIn(WorldPopulation population, List<WorldActor> placed, List<WorldActor> creatures)
    {
        var exit = placed.FirstOrDefault(a => a.IsPortal && a.Name.StartsWith("Exit", StringComparison.OrdinalIgnoreCase));
        if (exit is not null) return exit.At with { Heading = 0 };
        var thing = placed.FirstOrDefault(a => !a.IsCreature);
        if (thing is not null) return thing.At with { Heading = 0 };
        var weakest = creatures.OrderBy(a => a.Level).ThenBy(a => a.Id).First();
        var at = weakest.SpawnAt;
        if (population.Dungeons[at.Cell] is { } room)
        {
            var dx = room.X - at.X; var dy = room.Y - at.Y;
            var length = MathF.Sqrt(dx * dx + dy * dy);
            if (length > 2) return at with { X = at.X + dx / length * 1.5f, Y = at.Y + dy / length * 1.5f, Heading = 0 };
        }
        return at with { Heading = 0 };
    }
}
