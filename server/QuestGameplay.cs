// SPDX-License-Identifier: AGPL-3.0-only
// Hunt quest rules are authored from the bundled reference content; see the README caveat.
namespace MODAC2.Server;

internal sealed partial class GameServer
{
    private bool UseHuntNpc(Connection client, WorldActor npc)
    {
        var giver = WorldPopulation.NpcIdentity(npc);
        var available = _world?.Population.HuntQuests.Where(quest => quest.Npc == giver).OrderBy(quest => quest.Id).ToArray() ?? [];
        if (available.Length == 0 || client.Playing is not { } character) return false;
        var now = DateTimeOffset.UtcNow;

        foreach (var (id, progress) in character.ActiveHunts.ToArray())
        {
            var active = _world!.Population.HuntQuests.FirstOrDefault(quest => quest.Id == id);
            if (active is null)
            {
                character.ActiveHunts.Remove(id);
                _characters.Save();
                continue;
            }
            if (active.LimitSeconds > 0 && now - progress.StartedAt >= TimeSpan.FromSeconds(active.LimitSeconds))
            {
                character.ActiveHunts.Remove(id);
                _characters.Save();
                client.Send(Script2002.Chat($"The time for {active.Title} has expired."));
                return true;
            }
            if (active.Npc != giver)
            {
                client.Send(Script2002.Chat($"Finish {active.Title} before starting another hunt."));
                return true;
            }
            if (progress.Kills < active.Goal)
            {
                client.Send(Script2002.Chat($"{active.Title}: {progress.Kills}/{active.Goal} creatures defeated."));
                return true;
            }

            character.ActiveHunts.Remove(id);
            character.HuntCompletions[id] = now;
            var reward = HuntReward(active, character);
            AwardExperience(client, character, reward);
            client.Send(Script2002.Chat($"Hunt complete: {active.Title}. You receive {reward} experience.", 8));
            _characters.Save();
            return true;
        }

        if (character.ActiveHunts.Count > 0)
        {
            client.Send(Script2002.Chat("Finish your active hunt before starting another."));
            return true;
        }

        var eligible = available.FirstOrDefault(quest =>
            character.Level >= quest.Level &&
            (quest.Prerequisite == 0 || character.HuntCompletions.ContainsKey(quest.Prerequisite)) &&
            (!character.HuntCompletions.TryGetValue(quest.Id, out var completedAt) ||
             quest.RepeatSeconds == 0 || now - completedAt >= TimeSpan.FromSeconds(quest.RepeatSeconds)));
        if (eligible is not null)
        {
            character.ActiveHunts[eligible.Id] = new ActiveHunt { StartedAt = now };
            _characters.Save();
            client.Send(Script2002.Chat($"Hunt accepted: {eligible.Title}. {eligible.Text}", 8));
            return true;
        }

        var next = available.FirstOrDefault();
        if (_npcLife.GiverNotReady.Length > 0)
            client.Send(Script2002.Chat($"{npc.Name} says, \"{NpcLifeContent.Fill(_npcLife.GiverNotReady[Random.Shared.Next(_npcLife.GiverNotReady.Length)], character.Name, npc.Name, TownOf(npc.At))}\"", 0x10));
        if (next is not null && character.Level < next.Level)
            client.Send(Script2002.Chat($"{next.Title} requires level {next.Level}."));
        else if (next is not null && next.Prerequisite != 0 && !character.HuntCompletions.ContainsKey(next.Prerequisite))
            client.Send(Script2002.Chat($"Complete the previous hunt before starting {next.Title}."));
        else if (next is not null && character.HuntCompletions.TryGetValue(next.Id, out var last) && next.RepeatSeconds > 0)
            client.Send(Script2002.Chat($"You can repeat {next.Title} in {Math.Max(1, (int)Math.Ceiling((next.RepeatSeconds - (now - last).TotalSeconds) / 60))} minute(s)."));
        else client.Send(Script2002.Chat("There are no available hunts here."));
        return true;
    }

    private void RecordHuntKill(Connection client, SavedCharacter character, WorldActor creature)
    {
        foreach (var (id, progress) in character.ActiveHunts.ToArray())
        {
            var quest = _world?.Population.HuntQuests.FirstOrDefault(candidate => candidate.Id == id);
            if (quest is null) continue;
            if (quest.LimitSeconds > 0 && DateTimeOffset.UtcNow - progress.StartedAt >= TimeSpan.FromSeconds(quest.LimitSeconds))
            {
                character.ActiveHunts.Remove(id);
                client.Send(Script2002.Chat($"The time for {quest.Title} has expired."));
                _characters.Save();
                continue;
            }
            if (progress.Kills >= quest.Goal || !quest.Targets.Contains(creature.Entity)) continue;
            progress.Kills++;
            client.Send(Script2002.Chat($"{quest.Title}: {progress.Kills}/{quest.Goal} creatures defeated.", 8));
            _characters.Save();
        }
    }

    private static uint HuntReward(HuntQuest quest, SavedCharacter character)
    {
        if (quest.XpBasisPoints == 0) return quest.XpCap;
        var current = PlayerProgression.ForNumber(character.Level);
        var next = PlayerProgression.ForNumber(character.Level + 1);
        var span = next.Experience - current.Experience;
        var reward = (ulong)((decimal)span * quest.XpBasisPoints / 10_000m);
        return (uint)Math.Min(quest.XpCap, Math.Min(reward, uint.MaxValue));
    }
}
