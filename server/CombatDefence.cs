namespace MODAC2.Server;

/// <summary>
/// Blocks, parries and counters (0.4.47, the 1.0.00 list's "reactive blocks/parries/counters"), Kingsland's own rule: the
/// 2002 data has the shields and weapons but no defence formula. A creature's melee blow that would land can be turned aside:
/// a shield carried in the off hand blocks it (<see cref="BlockBase"/> plus <see cref="BlockPerArmour"/> per point of the
/// shield's armour, at most <see cref="BlockCap"/>); otherwise a melee weapon in the main hand parries it
/// (<see cref="ParryChance"/>), and <see cref="CounterChance"/> of parries become a counter that strikes back for half a blow.
/// Spells from afar (CreatureRoles) cannot be blocked or parried.
/// </summary>
internal static class DefenceRules
{
    public const double BlockBase = 0.10, BlockPerArmour = 0.01, BlockCap = 0.25, ParryChance = 0.08, CounterChance = 0.30;

    public static double BlockChance(int shieldArmour) => shieldArmour <= 0 ? 0 : Math.Min(BlockCap, BlockBase + shieldArmour * BlockPerArmour);

    /// <summary>A melee weapon's mode: not a bow or crossbow (0x41000010), a thrown weapon (0x41000015) or a caster's (0x41000011).</summary>
    public static bool IsMelee(uint mode) => mode is not (0x41000010 or 0x41000011 or 0x41000015 or 0x40000001 or 0x4100000F);
}

internal sealed partial class GameServer
{
    /// <summary>Test hook (development aid): forces every eligible defence to succeed (true), fail (false) or roll (null).</summary>
    private bool? _forcedDefence;

    /// <summary>
    /// The defender turns aside a creature's landed melee blow: the line to tell, or null when the blow lands. A counter
    /// strikes the creature back at once (and may defeat it).
    /// </summary>
    private string? DefendAgainst(Connection client, SavedCharacter character, WorldActor actor)
    {
        bool Rolls(double chance) => _forcedDefence ?? Random.Shared.NextDouble() < chance;
        var shield = character.Items.FirstOrDefault(i => i.Equipped == 0x80 && Armour.ShieldOf(i.Name) is not null);
        if (shield is not null && Rolls(DefenceRules.BlockChance(Armour.ShieldOf(shield.Name)!.Value + shield.Bonus)))
            return $"You block {actor.Name}'s blow with your {shield.Name}.";
        var weapon = character.Items.FirstOrDefault(i => i.Equipped == 0x40);
        if (weapon is null || !DefenceRules.IsMelee(WeaponMode(character)) || !Rolls(DefenceRules.ParryChance)) return null;
        if (!Rolls(DefenceRules.CounterChance)) return $"You parry {actor.Name}'s blow with your {weapon.Name}.";
        var counter = Math.Min(actor.Health, Math.Max(1, EffectDamage(character.Effects, BalancedPlayerDamage((uint)(8 + character.Level * 2) + CraftWeaponBonus(character))) / 2));
        actor.Health -= counter; RecordDamage(actor, character, counter);
        ShowCreatureDamage(actor, character.Id, -(int)counter);
        SendCreatureHealth(actor);
        if (actor.Health == 0) { DefeatCreature(client, character, actor); return $"You parry {actor.Name}'s blow and counter, striking it down for {counter} damage."; }
        return $"You parry {actor.Name}'s blow and counter, hitting it for {counter} damage.";
    }
}
