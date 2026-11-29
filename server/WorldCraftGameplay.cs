using System.Text.Json;
using AC2RE.Definitions;
using MODAC2.WorldCraft;

namespace MODAC2.Server;

internal sealed partial class GameServer
{
    private static string CraftPath => Path.Combine(AppContext.BaseDirectory, "content", "world-craft.json");
    private static string CraftRuntime => Path.Combine(AppContext.BaseDirectory, "editor-runtime");
    private CraftDocument _craft = new();
    private Dictionary<ulong, WorldActor> _craftTemplates = new();
    private HashSet<ulong> _craftApplied = new();
    private DateTime _craftStamp;
    private float _nextCraftPoll;

    private static CraftActor CraftRecord(WorldActor a) => new() {
        Id = $"{a.Id:X16}", TemplateId = $"{a.Id:X16}", Name = a.Name.Length > 0 ? a.Name : $"Object {a.Entity:X8}",
        Kind = a.IsCreature ? "Enemy" : a.IsNpc ? "NPC" : a.IsPortal ? "Portal" : a.IsLifestone ? "Lifestone" : "Prop",
        Cell = $"{a.At.Cell:X8}", X = a.At.X, Y = a.At.Y, Z = a.At.Z, Heading = a.At.Heading, Scale = a.Scale,
        Level = a.Level, Health = Math.Max(1, a.Maximum), Damage = a.Damage, Experience = a.Xp, Perception = a.Perception,
        Leash = a.Homesick, Description = a.Description };

    private void ActivateWorldCraft()
    {
        if (_world is null) return;
        _craftTemplates = _world.Population.Actors.ToDictionary(p => p.Key, p => p.Value.CraftCopy());
        Directory.CreateDirectory(CraftRuntime);
        var catalog = Path.Combine(CraftRuntime, "catalog.json");
        File.WriteAllText(catalog + ".tmp", JsonSerializer.Serialize(_craftTemplates.Values.Select(CraftRecord).OrderBy(a => a.Name), CraftDocument.Json));
        File.Move(catalog + ".tmp", catalog, true);
        // The land beneath the placements, for the editor's map (written once per change of the world's data). In the
        // background, with its own readers: the world is open to players while it is written (about 1.5 s the first time).
        var gameDirectory = _world.GameDirectory;
        _ = Task.Run(() =>
        {
            try { Log.Info(CraftTerrain.Write(gameDirectory, CraftRuntime)); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException)
            { Log.Info($"World Craft land map: not written ({ex.Message}); the map shows placements only."); }
        });
        ReloadWorldCraft();
        if (_craft.Climate.OverrideStartHour) _clockStart = _craft.Climate.StartHour / 24 * WorldClock.DayLength;
    }

    private void ReloadWorldCraft()
    {
        if (_world is null) return;
        try
        {
            var next = CraftDocument.Load(CraftPath);
            var replacements = new Dictionary<ulong, WorldActor>();
            foreach (var edit in next.Actors)
            {
                var id = CraftActor.ParseId(edit.Id); var templateId = CraftActor.ParseId(edit.TemplateId);
                if (!_craftTemplates.TryGetValue(templateId, out var template)) throw new InvalidDataException($"Missing installed template {edit.TemplateId}.");
                if (id != templateId && ((id >> 32) != 0x8140FC00 || _craftTemplates.ContainsKey(id)))
                    throw new InvalidDataException("New placements must use the editor's reserved 8140FC00 namespace.");
                if (_craftTemplates.ContainsKey(id) && id != templateId) throw new InvalidDataException("A placement cannot replace another template identity.");
                if (!edit.Enabled) continue;
                var actor = template.CraftCopy(); actor.Id = id;
                actor.At = actor.SpawnAt = new(edit.Point.CellId, edit.X, edit.Y, edit.Z, edit.Heading);
                var half = edit.Heading * MathF.PI / 255; actor.Orientation = [MathF.Cos(half), 0, 0, -MathF.Sin(half)];
                actor.Name = edit.Name; actor.NativeName = null; actor.Scale = edit.Scale;
                actor.Maximum = actor.Health = edit.Health; actor.Level = edit.Level; actor.Damage = edit.Damage; actor.Xp = edit.Experience;
                actor.Perception = edit.Perception; actor.Homesick = edit.Leash; actor.Description = edit.Description;
                actor.Attacker = 0; actor.RespawnAt = 0; actor.StunnedUntil = 0; actor.NextAttack = 0;
                replacements.Add(id, actor);
            }
            // Build and validate everything before touching the running population.
            var changed = _craftApplied.Concat(next.Actors.Select(a => CraftActor.ParseId(a.Id))).ToHashSet();
            foreach (var id in changed)
            {
                foreach (var client in _clients.Values)
                    if (client.Visible.Remove(id)) client.Send(DestroyObject(id));
                _world.Population.Remove(id);
                if (replacements.TryGetValue(id, out var replacement)) _world.Population.Add(replacement);
                else if (!next.Actors.Any(a => CraftActor.ParseId(a.Id) == id) && _craftTemplates.TryGetValue(id, out var original))
                    _world.Population.Add(original.CraftCopy());
            }
            _craftApplied = next.Actors.Select(a => CraftActor.ParseId(a.Id)).ToHashSet(); _craft = next;
            _craftStamp = File.Exists(CraftPath) ? File.GetLastWriteTimeUtc(CraftPath) : default;
            foreach (var client in _clients.Values) RefreshScene(client);
            Log.Info($"World craft: {_craft.Actors.Count} overrides, {_craft.PlayerStarts.Count} species start points loaded. Native sky edits apply in the client archive.");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or FormatException or InvalidDataException or OverflowException)
        { Log.Warn($"World craft rejected; previous world retained: {e.Message}"); }
    }

    private void TickWorldCraft(float elapsed)
    {
        if (_world is null || elapsed < _nextCraftPoll) return;
        _nextCraftPoll = elapsed + 2;
        var stamp = File.Exists(CraftPath) ? File.GetLastWriteTimeUtc(CraftPath) : default;
        if (stamp != _craftStamp) { _craftStamp = stamp; ReloadWorldCraft(); }
        {
            var path = Path.Combine(CraftRuntime, "players.json");
            File.WriteAllText(path + ".tmp", JsonSerializer.Serialize(_clients.Values.Where(c => c.Playing is not null).Select(c => new {
                Name = c.Playing!.Name, Point = new CraftPoint { Cell = $"{Position(c.Playing).Cell:X8}", X = Position(c.Playing).X,
                    Y = Position(c.Playing).Y, Z = Position(c.Playing).Z, Heading = Position(c.Playing).Heading } }), CraftDocument.Json));
            File.Move(path + ".tmp", path, true);
        }
    }

    private Placement CraftStart(SavedCharacter c)
    {
        if (_craft.PlayerStarts.TryGetValue(c.Species.ToString(), out var at)) return new(at.CellId, at.X, at.Y, at.Z, at.Heading);
        return Appearance.Find(c.Species, c.Sex)!.Start;
    }
}
