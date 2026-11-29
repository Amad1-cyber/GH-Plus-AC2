namespace MODAC2.Server;

/// <summary>
/// Trainers: the 2002 skills window trains skills by itself, so Kingsland's trainers advise rather than teach. <c>@trainable</c>
/// (anywhere) lists the skills the character could train now, with their cost in skill credits, and the nearest that wait
/// for something (a level, a prerequisite, credits); a teaching stone or a trainer double-clicked says the same. The rules
/// are the skills window's own (<see cref="TrainSkill"/>), from the installed skill records.
/// </summary>
internal sealed partial class GameServer
{
    /// <summary>Why a skill cannot be trained now, or null when it can (the same checks as training, without training).</summary>
    private string? CannotTrain(SavedCharacter character, SkillDefinition skill)
    {
        if (character.Skills.ContainsKey(skill.Id)) return "known";
        if (skill.NotTrainableByPlayer || skill.Hidden) return "not trainable";
        if (skill.Species != 0 && skill.Species != (uint)character.Species) return "another species";
        if (character.Level < skill.Level) return $"level {skill.Level}";
        foreach (var (parent, rank) in skill.Required)
            if (!character.Skills.TryGetValue(parent, out var have) || have < rank) return $"needs {SkillName(parent)}";
        foreach (var barring in skill.Forbidden.Keys)
            if (character.Skills.ContainsKey(barring)) return $"not with {SkillName(barring)}";
        if (character.SkillCredits < skill.Credits) return $"{skill.Credits} credits";
        return null;
    }

    private void TellTrainable(Connection client, SavedCharacter character, string word = "")
    {
        if (_world is null) return;
        var open = _world.Population.Skills.Values.Where(s => CannotTrain(character, s) is null &&
                (word.Length == 0 || s.Name.Contains(word, StringComparison.OrdinalIgnoreCase)))
            .OrderBy(s => s.Credits).ThenBy(s => s.Name).ToList();
        var soon = _world.Population.Skills.Values
            .Where(s => !character.Skills.ContainsKey(s.Id) && !s.NotTrainableByPlayer && !s.Hidden && (s.Species == 0 || s.Species == (uint)character.Species) &&
                        (word.Length == 0 || s.Name.Contains(word, StringComparison.OrdinalIgnoreCase)) &&
                        CannotTrain(character, s) is { } why && (why.StartsWith("level ") || why.EndsWith(" credits")) &&
                        s.Level <= character.Level + 5)
            .OrderBy(s => s.Level).ThenBy(s => s.Name).Take(6).ToList();
        client.Send(Script2002.Chat(open.Count == 0
            ? $"You can train no new skill{(word.Length > 0 ? $" named like \"{word}\"" : "")} right now ({character.SkillCredits} skill credit(s))."
            : $"You can train now ({character.SkillCredits} credit(s)): " + string.Join(", ", open.Take(12).Select(s => $"{s.Name} ({s.Credits})")) +
              (open.Count > 12 ? $", and {open.Count - 12} more (@trainable WORD searches)" : "") + ". Train them in the Skills window.", 8));
        if (soon.Count > 0)
            client.Send(Script2002.Chat("Soon: " + string.Join(", ", soon.Select(s => $"{s.Name} ({CannotTrain(character, s)})")) + ".", 8));
    }

    private bool HandleTrainerCommand(Connection client, string text)
    {
        var command = text.Trim();
        if (!command.Equals("@trainable", StringComparison.OrdinalIgnoreCase) && !command.StartsWith("@trainable ", StringComparison.OrdinalIgnoreCase) ||
            client.Playing is not { } character) return false;
        TellTrainable(client, character, command.Length > 10 ? command[10..].Trim() : "");
        return true;
    }
}
