// SPDX-License-Identifier: AGPL-3.0-only
namespace MODAC2.Server;

internal sealed partial class GameServer
{
    // Skills' effects (Ease Suffering's heal among them: skill 0x55 in the 2002 data, healing 25 at rank 1 from its own
    // record) are applied from the installed data in SkillEffectsGameplay.cs. Until 0.4.22 an authored heal was hooked to
    // skill 0x37, which in the 2002 data is Oubliette, so it never ran.

    private static double SkillCooldownRemaining(SavedCharacter character, uint skillId) =>
        character.SkillCooldowns.TryGetValue(skillId, out var readyAt)
            ? Math.Max(0, (readyAt - DateTimeOffset.UtcNow).TotalSeconds)
            : 0;

    private static void StartSkillCooldown(SavedCharacter character, SkillDefinition skill) =>
        character.SkillCooldowns[skill.Id] = DateTimeOffset.UtcNow.AddSeconds(skill.Reset);
}
