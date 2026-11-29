// SPDX-License-Identifier: AGPL-3.0-only
// Wire layouts follow Pyrealium combat_visual.rs and AC2RE; keys are checked against installed animation tables.
using AC2RE.Definitions;
namespace MODAC2.Server;

internal sealed class AnimationCatalog
{
    private readonly Dictionary<uint, HashSet<(uint Mode, uint Behavior)>> _visuals = new();
    public static AnimationCatalog Load(DatReader portal, IEnumerable<uint> visuals)
    {
        var catalog = new AnimationCatalog();
        var tables = new Dictionary<uint, HashSet<(uint, uint)>>();
        HashSet<(uint, uint)> Read(uint visual, HashSet<uint> visiting)
        {
            if (catalog._visuals.TryGetValue(visual, out var known)) return known;
            if (visual == 0 || !visiting.Add(visual) || !portal.contains(new DataId(visual))) return [];
            var result = new HashSet<(uint, uint)>();
            try
            {
                using var reader = portal.getFileReader(new DataId(visual));
                var desc = new VisualDesc(reader);
                result.UnionWith(Read(desc.parentDid.id, visiting));
                if (desc.behaviorTableDid.id != 0 && portal.contains(desc.behaviorTableDid))
                {
                    if (!tables.TryGetValue(desc.behaviorTableDid.id, out var combos))
                    {
                        using var tr = portal.getFileReader(desc.behaviorTableDid);
                        combos = new BehaviorTable(tr).comboLookup.Where(p => p.Value.animKey != 0)
                            .Select(p => (p.Key.modeId, p.Key.behaviorId)).ToHashSet();
                        tables[desc.behaviorTableDid.id] = combos;
                    }
                    result.UnionWith(combos);
                }
            }
            catch (Exception) { /* An unsupported descriptor supplies no animations. */ }
            catalog._visuals[visual] = result;
            return result;
        }
        foreach (var visual in visuals.Distinct()) Read(visual, []);
        return catalog;
    }
    public bool Supports(uint visual, uint mode, uint behavior) =>
        _visuals.TryGetValue(visual, out var keys) && keys.Contains((mode, behavior));
}

internal sealed partial class GameServer
{
    private const uint PeaceMode = 0x40000001, MonsterMode = 0x41000012, DeadMode = 0x41000005, DeathBehavior = 0x4100001F;
    private static uint WeaponMode(SavedCharacter c)
    {
        var weapon = c.Items.FirstOrDefault(i => i.Equipped == 0x40);
        return weapon?.CombatMode is > 0 ? weapon.CombatMode : weapon?.Implement switch
        {
            4 or 0x8000 => 0x41000010, 0x1000 => 0x41000015,
            8 or 0x40000 or 0x200000 => 0x41000011, 2 => 0x4100000A, _ => 0x4100000F
        };
    }
    private static uint BasicBehavior(uint mode) => mode switch
    { 0x41000010 or 0x41000015 => 0x410000E2, 0x41000011 => 0x410000B0, _ => 0x41000089 };
    private void BroadcastPlayer(Connection owner, INetMessage message)
    {
        foreach (var viewer in _clients.Values.Where(c => c == owner || c.Visible.Contains(owner.Playing!.Id))) viewer.Send(message);
    }

    /// <summary>
    /// The character's body again (<c>Physics__UpdateVisualDesc</c> 0x1009F: the object, its lifetime stamp, the next
    /// visual stamp, then the VisualDesc), to its owner and everyone who can see it, after worn clothing changed. The layout
    /// is AC2RE's UpdateVisualDescMsg and Pyrealium's appearance update; the VisualDesc is the one the character list and
    /// the world entry already send, which the 2002 game draws.
    /// </summary>
    private void SendBodyAppearance(Connection client)
    {
        var character = client.Playing!;
        BroadcastPlayer(client, new RawMessage(0x1009F, OrderingType.VISUAL_ORDERED, Script2002.Build(w =>
        {
            w.Write(character.Id); w.Write(character.Instance); w.Write(++client.BehaviorStamp);
            w.Write(Appearance.VisualDesc(character));
        })));
    }
    private void SetPlayerMode(Connection client, uint mode)
    {
        client.CombatMode = mode;
        BroadcastPlayer(client, Mode(client.Playing!, ++client.BehaviorStamp, mode));
    }
    private static RawMessage Behavior(ulong id, ushort instance, ushort stamp, uint behavior, uint mode = 0, ulong target = 0, bool locked = false) =>
        new(0x1007F, OrderingType.VISUAL_ORDERED, Script2002.Build(w =>
        {
            w.Write(id); w.Write(instance); w.Write(stamp);
            w.Write(1u | (mode != 0 ? 2u : 0u) | (target != 0 ? 0x2000u : 0u) | (locked ? 0x800u : 0u));
            w.Write(behavior);
            if (mode != 0) w.Write(mode);
            if (target != 0) w.Write(target);
            if (locked) w.Write(1u);
        }));
    private static RawMessage AttackStory(SavedCharacter c, ushort stamp, uint behavior, ulong target, uint skill) =>
        new(0x100A8, OrderingType.VISUAL_ORDERED, Script2002.Build(w =>
        {
            w.Write(c.Id); w.Write(c.Instance); w.Write(stamp);
            w.Write(skill == 0 ? 0x26u : 0x16u); w.Write(c.Id);
            w.Write(0x2601u); w.Write(behavior); w.Write(target); w.Write(1u); w.Write(0u);
            if (skill != 0) w.Write(skill);
            w.Write(0u);
        }));
    private void CreatureSwing(WorldActor actor, ulong target)
    {
        var animation = _world!.Population.Animations;
        var behavior = animation.Supports(actor.Visual, MonsterMode, 0x41000077) ? 0x41000077u : 0x41000089u;
        if (!animation.Supports(actor.Visual, MonsterMode, behavior)) return;
        if (actor.Mode != MonsterMode)
        {
            actor.Mode = MonsterMode;
            Broadcast(actor, new RawMessage(0x10082, OrderingType.VISUAL_ORDERED, Script2002.Build(w =>
            { w.Write(actor.Id); w.Write(actor.Instance); w.Write(++actor.VisualStamp); w.Write(actor.Mode); })));
        }
        Broadcast(actor, Behavior(actor.Id, actor.Instance, ++actor.VisualStamp, behavior, target: target));
    }
    private void PlayerDied(Connection client)
    {
        client.Attacking = false; client.CombatMode = DeadMode;
        BroadcastPlayer(client, Behavior(client.Playing!.Id, client.Playing.Instance, ++client.BehaviorStamp, DeathBehavior, DeadMode, locked: true));
        client.Send(Script2002.Call(0x8204001B, Script2002.Build(w => Script2002.Integer(w, 0))));
    }
    private void PlayerRevived(Connection client)
    {
        var c = client.Playing!;
        BroadcastPlayer(client, new RawMessage(0x10080, OrderingType.VISUAL_ORDERED, Script2002.Build(w =>
        { w.Write(c.Id); w.Write(c.Instance); w.Write(++client.BehaviorStamp); w.Write(DeathBehavior); })));
        client.CombatMode = PeaceMode;
        BroadcastPlayer(client, new RawMessage(0x100A9, OrderingType.VISUAL_ORDERED, Script2002.Build(w =>
        { w.Write(c.Id); w.Write(c.Instance); w.Write(++client.BehaviorStamp); w.Write(PeaceMode); })));
    }
}
