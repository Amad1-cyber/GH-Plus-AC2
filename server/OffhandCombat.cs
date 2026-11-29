namespace MODAC2.Server;

internal sealed partial class GameServer
{
    // Shields and missile/magic implements cannot make a secondary melee strike.
    internal static bool OneHandMelee(SavedItem item) => (item.Implement & 0x001B01E2) != 0 &&
        item.CombatMode is not (0x41000010 or 0x41000011 or 0x41000015) && item.CombatMode < 0x41000016;
    internal static SavedItem? OffhandWeapon(SavedCharacter character) =>
        character.Items.Any(i => i.Equipped == 0x40 && OneHandMelee(i))
            ? character.Items.FirstOrDefault(i => i.Equipped == 0x80 && OneHandMelee(i)) : null;

    private bool OffhandHits(Connection client, SavedCharacter character, ulong target, Func<bool> hit, out uint damage)
    {
        damage = 0;
        if (OffhandWeapon(character) is not { } weapon || _world is null) return false;
        var visual = Appearance.Find(character.Species, character.Sex)!.Visual;
        var mode = WeaponMode(character);
        var behavior = _world.Population.Animations.Supports(visual, mode, 0x4100008A) ? 0x4100008Au : BasicBehavior(mode);
        if (!_world.Population.Animations.Supports(visual, mode, behavior)) return false;
        BroadcastPlayer(client, AttackStory(character, ++client.BehaviorStamp, behavior, target, 0));
        if (!hit()) { client.Send(Script2002.Chat("Your off-hand attack misses.", 2)); return false; }
        // Kingsland balance: an independently rolled half-strength secondary strike.
        damage = Math.Max(1, EffectDamage(character.Effects, BalancedPlayerDamage((uint)(8 + character.Level * 2 + weapon.Bonus))) / 2);
        return true;
    }

    private void StrikeOffhand(Connection client, SavedCharacter character, WorldActor actor)
    {
        if (actor.Health == 0 || !OffhandHits(client, character, actor.Id,
            () => CombatRules.PlayerHits(character, actor), out var full)) return;
        var damage = Math.Min(actor.Health, full);
        actor.Health -= damage; RecordDamage(actor, character, damage);
        ShowCreatureDamage(actor, character.Id, -(int)damage); SendCreatureHealth(actor);
        client.Send(Script2002.Chat($"Your off-hand weapon hits {actor.Name} for {damage} damage.", 2));
        if (actor.Health == 0) DefeatCreature(client, character, actor);
    }

    // The caller has already checked duel consent or PvP rules and range. Resolve the
    // secondary strike independently, including when the primary attack missed.
    private void StrikeOffhandPlayer(Connection client, SavedCharacter character, Connection victim, uint healthFloor)
    {
        if (victim.Playing is not { } foe || foe.Health <= healthFloor ||
            !OffhandHits(client, character, foe.Id, () => CombatRules.PlayerHitsPlayer(character, foe), out var full)) return;
        var blow = Math.Min(foe.Health - healthFloor, ArmourRule.Reduce(full, ArmourOf(foe)));
        foe.Health -= blow;
        ShowPlayerDamage(victim, character.Id, -(int)blow);
        Script2002.SendVitals(victim, foe);
        client.Send(Script2002.Selection(foe.Id, foe.Health, foe.HealthCap, foe.Vigor, foe.VigorCap));
        client.Send(Script2002.Chat($"Your off-hand weapon hits {foe.Name} for {blow} damage.", 2));
        victim.Send(Script2002.Chat($"{character.Name}'s off-hand weapon hits you for {blow} damage.", 2));
        _positionsChanged = true;
    }
}
