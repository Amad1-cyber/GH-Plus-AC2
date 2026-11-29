namespace MODAC2.Server;

internal sealed partial class GameServer
{
    /// <summary>The body slots armour is worn in: head, chest, back, legs, feet, hands (not the hands' weapons, rings or neck).</summary>
    private const uint BodyArmourSlots = 0x3F;

    private ArmourRule? _armour;

    /// <summary>Kingsland's armour rule (content/combat.json), read the first time it is needed.</summary>
    private ArmourRule Armour => _armour ??= LoadArmour();

    private static ArmourRule LoadArmour()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "content", "combat.json");
        if (!File.Exists(path)) { Log.Info("Armour: no content/combat.json, so the built-in table is used."); return new ArmourRule(); }
        try
        {
            var rule = ArmourRule.Parse(File.ReadAllText(path), out var problem);
            if (problem is not null) Log.Warn($"Armour: content/combat.json: {problem} (the rest is used).");
            Log.Info($"Armour: {rule.ByName.Count} words in content/combat.json, default {rule.Default}; a blow does damage x 100 / (100 + armour).");
            return rule;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warn($"Armour: could not read content/combat.json ({ex.Message}); the built-in table is used.");
            return new ArmourRule();
        }
    }

    /// <summary>The armour of everything the character wears on the body, and of a shield carried in the off hand.</summary>
    private int ArmourOf(SavedCharacter character) =>
        character.Items.Where(item => (item.Equipped & BodyArmourSlots) != 0).Sum(item => Armour.Of(item.Name) + Math.Clamp(item.CraftQuality, 0, 3)) +
        character.Items.Where(item => item.Equipped == 0x80).Sum(item => Armour.ShieldOf(item.Name) is { } value ? value + Math.Clamp(item.CraftQuality, 0, 3) : 0);
}
