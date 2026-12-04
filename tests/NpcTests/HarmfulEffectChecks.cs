using MODAC2.Server;

/// <summary>
/// Harmful effects of the player skills (1.0.00 list: "harmful effects, stuns/curses/debuffs and vulnerabilities for the supported
/// skill catalog", build 172). The installed 2002 records give Leaden Weapon, Tattercoat and Imbalance a modifier of Weapon_Speed,
/// ArmorLevel and VigorCost, and Ataxia and Fling Sand a list of three skill ratings: each is read with its own numbers and works
/// through the same multiplier the combat code uses. The harmful effects left out are the records that carry no numbers of their
/// own (their behaviour was Turbine's server script), counted here so a change in the reader shows.
/// </summary>
internal static class HarmfulEffectChecks
{
    public static void Run(WorldPopulation world, Action<bool, string> check)
    {
        SkillEffect? Effect(string skill) => world.Skills.Values.Where(s => s.Name == skill && !s.Hidden)
            .SelectMany(s => s.TargetEffects).Select(e => world.Effects.GetValueOrDefault(e)).FirstOrDefault(e => e is { Kind: EffectKind.Modifier });
        double At(SkillEffect effect, uint stat, float rank, double baseValue) =>
            SkillEffect.Modify([new ActiveEffect { Effect = effect, Source = "", Change = 0, Caster = 0, EndsAt = 0, Rank = rank,
                Magnitude = effect.At(rank) }], stat, baseValue);
        foreach (var (skill, stat, low, high) in new[] { ("Leaden Weapon", SkillEffect.WeaponSpeed, 1.2, 2.0), ("Tattercoat", SkillEffect.ArmorLevel, 0.9, 0.4),
                     ("Imbalance", SkillEffect.VigorCost, 1.2, 2.1) })
        {
            var e = Effect(skill);
            check(e is { Harmful: true, Multiplicative: true, Duration: 60 } && e.Stats.SequenceEqual([stat]) &&
                  Math.Abs(At(e, stat, 1, 1) - low) < 1e-4 && Math.Abs(At(e, stat, 50, 1) - high) < 1e-4,
                $"{skill}: harmful, 60 s, multiplies stat {stat:X} by {low} at rank 1 and {high} at rank 50 (the installed record's numbers)");
        }
        foreach (var skill in new[] { "Ataxia", "Fling Sand" })
        {
            var e = Effect(skill);
            check(e is { Harmful: true, Multiplicative: false } && e.Stats.SequenceEqual([0x800001u, 0x800007u, 0x80000Cu]) &&
                  e.Stats.All(s => Math.Abs(At(e, s, 1, 500) - 490) < 1e-4 && Math.Abs(At(e, s, 50, 500) - 300) < 1e-4),
                $"{skill}: harmful, lowers three skill ratings by 10 at rank 1 and 200 at rank 50 (a rating of 500 becomes 490 and 300)");
        }
        var leaden = Effect("Leaden Weapon")!; var tatter = Effect("Tattercoat")!;
        ActiveEffect On(SkillEffect e, float rank) => new() { Effect = e, Source = "", Change = 0, Caster = 0, EndsAt = 0, Rank = rank, Magnitude = e.At(rank) };
        check(Math.Abs(SkillEffect.Factor([On(leaden, 50)], SkillEffect.WeaponSpeed) - 2.0) < 1e-6 && SkillEffect.Factor([], SkillEffect.WeaponSpeed) == 1.0 &&
              Math.Abs(SkillEffect.VulnerabilityFactor([On(tatter, 50)]) - 2.0) < 1e-5 && Math.Abs(SkillEffect.VulnerabilityFactor([On(tatter, 1)]) - 100.0 / 90) < 1e-5,
            "a rank 50 Leaden Weapon doubles the time between blows; Tattercoat at rank 50 lets twice the damage through a creature's armour (capped), at rank 1 a ninth more");
        var skills = world.Skills.Values.Where(s => !s.Hidden && !s.NotTrainableByPlayer).ToList();
        var targetEffects = skills.SelectMany(s => s.TargetEffects).Distinct().ToList();
        var applied = targetEffects.Count(e => world.Effects.TryGetValue(e, out var effect) && effect.Harmful);
        check(applied >= 176, $"{applied} harmful target effects of the player skills are applied (176 in build 172; the rest carry no numbers of their own)");
    }
}
