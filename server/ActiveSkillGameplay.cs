// SPDX-License-Identifier: AGPL-3.0-only
namespace MODAC2.Server;

internal sealed partial class GameServer
{
    private static (uint Attack, uint Defense) CombatRatings(uint mode) => mode == 0x41000011 ? (1u, 2u) :
        mode is 0x41000010 or 0x41000015 ? (12u, 13u) : (7u, 8u);

    private static uint EffectDamage(IEnumerable<ActiveEffect> effects, uint damage) =>
        (uint)Math.Max(1, SkillEffect.Modify(effects, 0x301F5, damage));

    private float AttackInterval(SavedCharacter character) => (float)(1.5 / Math.Clamp(SkillEffect.Modify(character.Effects, 0x30129, 1), 0.1, 5));

    private bool HandleEffectsCommand(Connection client, string text)
    {
        if (!text.Trim().Equals("@effects", StringComparison.OrdinalIgnoreCase)) return false;
        var effects = client.Effects.Where(e => e.EndsAt > Elapsed).ToArray();
        client.Send(Script2002.Chat(effects.Length == 0 ? "You have no active effects." : "Active effects: " +
            string.Join(", ", effects.Select(e => $"{e.Source} ({Math.Ceiling(e.EndsAt - Elapsed)}s)")) + ".", 8));
        return true;
    }
    // Skills' effects (Ease Suffering's heal among them: skill 0x55 in the 2002 data, healing 25 at rank 1 from its own
    // record) are applied from the installed data in SkillEffectsGameplay.cs. Until 0.4.22 an authored heal was hooked to
    // skill 0x37, which in the 2002 data is Oubliette, so it never ran.

    private static double SkillCooldownRemaining(SavedCharacter character, uint skillId) =>
        character.SkillCooldowns.TryGetValue(skillId, out var readyAt)
            ? Math.Max(0, (readyAt - DateTimeOffset.UtcNow).TotalSeconds)
            : 0;

    private void StartSkillCooldown(SavedCharacter character, SkillDefinition skill)
    {
        character.SkillCooldowns[skill.Id] = DateTimeOffset.UtcNow.AddSeconds(skill.Reset);
        if (_clients.Values.FirstOrDefault(c => c.Playing == character) is { } client) SendSkillInfo(client, skill.Id);
    }
}
