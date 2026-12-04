using MODAC2.Server;

/// <summary>
/// The professions of the 2002 skill catalog (1.0.00 list: "all 18 supported professions, race restrictions, prerequisites"):
/// each species' professions with their adept, every profession skill trainable beside its own adept by its own species and
/// refused to the others, and another profession refused once one is followed. Build 174 found the Tumerok Hivekeeper spelt two
/// ways in the scripts ("Hivekeeper" adept, "HiveKeeper" skills), which an exact comparison turned into a refusal.
/// </summary>
internal static class ProfessionChecks
{
    public static void Run(WorldPopulation world, Action<bool, string> check)
    {
        var skills = world.Skills.Values.Where(s => !s.Hidden && !s.NotTrainableByPlayer && s.Profession.Length > 0).ToList();
        var families = skills.GroupBy(s => (s.NativeSpecies, Family: s.Profession.ToLowerInvariant())).ToList();
        check(families.Count(f => f.Key.NativeSpecies == 1) == 7 && families.Count(f => f.Key.NativeSpecies == 2) == 7 &&
              families.Count(f => f.Key.NativeSpecies == 4) == 7 && families.All(f => f.Count(s => s.IsProfessionAdept) == 1),
            $"the installed catalog has 7 professions for each species, each with one adept ({string.Join(", ", families.Select(f => f.First(s => s.IsProfessionAdept).Name))})");
        var refusedOwn = new List<string>(); var acceptedOther = new List<string>();
        foreach (var family in families)
        {
            var adept = family.First(s => s.IsProfessionAdept);
            foreach (var skill in family.Where(s => !s.IsProfessionAdept))
                if (ProfessionRules.Refusal(family.Key.NativeSpecies, [adept], skill) is { } why) refusedOwn.Add($"{skill.Name} ({why})");
            var other = families.First(f => f.Key.NativeSpecies == family.Key.NativeSpecies && f.Key.Family != family.Key.Family);
            if (ProfessionRules.Refusal(family.Key.NativeSpecies, [adept], other.First(s => !s.IsProfessionAdept)) is null) acceptedOther.Add(adept.Name);
            var alien = families.First(f => f.Key.NativeSpecies != family.Key.NativeSpecies);
            if (ProfessionRules.Refusal(alien.Key.NativeSpecies, [], adept) is null) acceptedOther.Add($"{adept.Name} for species {alien.Key.NativeSpecies}");
        }
        check(refusedOwn.Count == 0, refusedOwn.Count == 0
            ? $"every one of the {skills.Count - families.Count} profession skills is trainable beside its own adept by its own species"
            : $"{refusedOwn.Count} profession skills are refused beside their own adept: {string.Join("; ", refusedOwn.Take(4))}");
        check(acceptedOther.Count == 0, acceptedOther.Count == 0
            ? "a follower of one profession is refused another's skills, and no species can train another species' adept"
            : $"wrongly accepted: {string.Join(", ", acceptedOther.Take(4))}");
    }
}
