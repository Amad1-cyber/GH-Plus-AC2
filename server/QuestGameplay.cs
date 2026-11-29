// SPDX-License-Identifier: AGPL-3.0-only
// Hunt quest rules are authored from the bundled reference content; see the README caveat.
namespace MODAC2.Server;

/// <summary>
/// Quests from people: double-click the giver to take one, ask how far along you are, and hand it in. One at a time.
/// Kinds (<see cref="QuestGoal"/>): defeat creatures (a hunt), collect quest items their corpses hold for you, or defeat a
/// dungeon's warden. Rewards: experience, and an item for some. Storyline quests are offered from their chapter on, kingdom
/// quests only to a kingdom's members. <c>@quests</c> says which quest you are on and how far along you are.
/// </summary>
internal sealed partial class GameServer
{
    private const int PackRoom = 42;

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
            var done = Progress(character, active, progress);
            if (done < active.Goal)
            {
                client.Send(Script2002.Chat($"{active.Title}: {Objective(active, done)}.", 8));
                return true;
            }
            // Handing in: the quest items go to the giver; an item reward needs room in the pack.
            var reward = active.RewardItem != 0 && _world.Population.ItemTemplates.TryGetValue(active.RewardItem, out var template) ? template : null;
            var freed = active.Kind == QuestGoal.Collect ? (int)active.Goal : 0;
            if (reward is not null && character.Items.Count(i => i.Equipped == 0) - freed >= PackRoom)
            {
                client.Send(Script2002.Chat("Your backpack is full: make room for your reward, then speak to me again."));
                return true;
            }
            if (active.Kind == QuestGoal.Collect) TakeQuestItems(client, character, active);
            character.ActiveHunts.Remove(id);
            character.HuntCompletions[id] = now;
            var experience = HuntReward(active, character);
            AwardExperience(client, character, experience);
            var given = reward is not null ? GiveItem(client, character, reward) : null;
            client.Send(Script2002.Chat($"{(active.Kind == QuestGoal.Kill ? "Hunt" : "Quest")} complete: {active.Title}. You receive {experience} experience" +
                                        (given is null ? "." : $" and {given.Name}."), 8));
            Log.Info($"{character.Name} completed '{active.Title}' ({experience} experience{(given is null ? "" : $", {given.Name}")}).");
            _characters.Save();
            return true;
        }

        if (character.ActiveHunts.Count > 0)
        {
            client.Send(Script2002.Chat("Finish your active hunt before starting another."));
            return true;
        }

        var eligible = available.FirstOrDefault(quest => WhyNot(character, quest, now) is null);
        if (eligible is not null)
        {
            character.ActiveHunts[eligible.Id] = new ActiveHunt { StartedAt = now };
            _characters.Save();
            client.Send(Script2002.Chat($"{(eligible.Kind == QuestGoal.Kill ? "Hunt" : "Quest")} accepted: {eligible.Title}. {eligible.Text}", 8));
            return true;
        }

        if (_npcLife.GiverNotReady.Length > 0)
            client.Send(Script2002.Chat($"{npc.Name} says, \"{NpcLifeContent.Fill(_npcLife.GiverNotReady[Random.Shared.Next(_npcLife.GiverNotReady.Length)], character.Name, npc.Name, TownOf(npc.At))}\"", 0x10));
        var why = available.Select(quest => WhyNot(character, quest, now)).FirstOrDefault(reason => reason is not null);
        client.Send(Script2002.Chat(why ?? "There are no available hunts here."));
        return true;
    }

    /// <summary>Null when the character may take the quest now, else what stands in the way.</summary>
    private string? WhyNot(SavedCharacter character, HuntQuest quest, DateTimeOffset now)
    {
        if (character.Level < quest.Level) return $"{quest.Title} requires level {quest.Level}.";
        if (quest.Prerequisite != 0 && !character.HuntCompletions.ContainsKey(quest.Prerequisite))
            return $"Complete the previous hunt before starting {quest.Title}.";
        if (quest.Chapter > 0 && (Events.Current(DateOnly.FromDateTime(LiveWorld.Now))?.Number ?? 0) < quest.Chapter)
            return $"{quest.Title} belongs to a later chapter of the story.";
        if (quest.Kingdom.Length > 0)
        {
            if (character.Kingdom.Length == 0) return $"{quest.Title} is for those who have pledged to a kingdom (@kingdom).";
            if (!quest.Kingdom.Equals("any", StringComparison.OrdinalIgnoreCase) && !quest.Kingdom.Equals(character.Kingdom, StringComparison.OrdinalIgnoreCase))
                return $"{quest.Title} is for the {quest.Kingdom}.";
        }
        // A quest done before comes round again after its repeat time (none: at once).
        if (character.HuntCompletions.TryGetValue(quest.Id, out var last) && quest.RepeatSeconds > 0 && now - last < TimeSpan.FromSeconds(quest.RepeatSeconds))
            return $"You can repeat {quest.Title} in {Math.Max(1, (int)Math.Ceiling((quest.RepeatSeconds - (now - last).TotalSeconds) / 60))} minute(s).";
        return null;
    }

    /// <summary>How far along a quest is: kills, quest items in the pack, or the warden (1 once defeated).</summary>
    private static uint Progress(SavedCharacter character, HuntQuest quest, ActiveHunt progress) => quest.Kind == QuestGoal.Collect
        ? (uint)character.Items.Count(i => i.Quest == quest.Id && i.Equipped == 0)
        : progress.Kills;

    private static string Objective(HuntQuest quest, uint done) => quest.Kind switch
    {
        QuestGoal.Collect => $"{done}/{quest.Goal} {(quest.Goal == 1 ? quest.Item : WorldEventsContent.Plural(quest.Item))} collected",
        QuestGoal.Warden => done >= quest.Goal ? $"the warden of {quest.Dungeon} is defeated" : $"the warden of {quest.Dungeon} still stands",
        _ => $"{done}/{quest.Goal} creatures defeated"
    };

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
            switch (quest.Kind)
            {
                case QuestGoal.Kill when progress.Kills < quest.Goal && quest.Targets.Contains(creature.Entity):
                    progress.Kills++;
                    client.Send(Script2002.Chat($"{quest.Title}: {progress.Kills}/{quest.Goal} creatures defeated.", 8));
                    _characters.Save();
                    break;
                case QuestGoal.Warden when progress.Kills < quest.Goal &&
                                           creature.WardenOf?.Equals(quest.Dungeon, StringComparison.OrdinalIgnoreCase) == true:
                    progress.Kills = quest.Goal;
                    client.Send(Script2002.Chat($"{quest.Title}: the warden of {quest.Dungeon} is defeated. Return to the one who sent you.", 8));
                    _characters.Save();
                    break;
            }
        }
    }

    /// <summary>
    /// A collect quest's item on the corpse of one of its creatures, for the one on the quest (after the corpse's own loot is
    /// made, which replaces whatever was there). True when one was put there.
    /// </summary>
    private bool DropQuestItem(Connection client, SavedCharacter owner, WorldActor creature)
    {
        if (_world?.Population.Glyphs.Template is not { } model) return false;
        foreach (var id in owner.ActiveHunts.Keys)
        {
            var quest = _world.Population.HuntQuests.FirstOrDefault(candidate => candidate.Id == id);
            if (quest is not { Kind: QuestGoal.Collect } || !quest.Targets.Contains(creature.Entity)) continue;
            var pending = _corpseLoot.TryGetValue(creature.Id, out var loot) && loot.Owner == owner.Id ? loot.Items.Count(i => i.Quest == quest.Id) : 0;
            if (Progress(owner, quest, owner.ActiveHunts[id]) + pending >= quest.Goal || Random.Shared.NextDouble() >= quest.Chance) continue;
            var item = new SavedItem
            {
                Id = 0x8191000000000000UL | (++_nextCorpseItem & 0x0000FFFFFFFFFFFFUL), Entity = VaultGlyphs.GlyphEntity,
                Visual = model.Visual, Icon = model.Icon, Mask = 0, Hand = 1, Name = quest.Item, Quest = quest.Id
            };
            if (_corpseLoot.TryGetValue(creature.Id, out var existing) && existing.Owner == owner.Id) existing.Items.Add(item);
            else _corpseLoot[creature.Id] = new PendingCorpseLoot(owner.Id, [item]);
            client.Send(Script2002.Chat($"{quest.Title}: {VaultGlyphs.WithArticle(quest.Item)} lies on its corpse.", 8));
            return true;
        }
        return false;
    }

    /// <summary>The giver takes the collected quest items (as many as the quest asks for).</summary>
    private void TakeQuestItems(Connection client, SavedCharacter character, HuntQuest quest)
    {
        foreach (var item in character.Items.Where(i => i.Quest == quest.Id && i.Equipped == 0).Take((int)quest.Goal).ToList())
        {
            character.Items.Remove(item);
            client.Send(DestroyObject(item.Id, item.InstanceFor(character)));
        }
        client.Send(Script2002.Initialize(character));
    }

    /// <summary>A copy of an installed item definition into the pack (a quest's reward), as loot is made.</summary>
    private SavedItem GiveItem(Connection client, SavedCharacter character, SavedItem template)
    {
        var item = new SavedItem
        {
            Id = NextCharacterItemId(character), Entity = template.Entity, Visual = template.Visual,
            Implement = template.Implement, Mask = template.Mask, Hand = template.Hand, Name = template.Name
        };
        item.TakeDefinitionFrom(template);
        character.Items.Add(item);
        client.Send(Script2002.Item(character, item));
        client.Send(Script2002.Initialize(character));
        return item;
    }

    /// <summary><c>@quests</c>: the quest you are on, how far along, and who gave it.</summary>
    private bool HandleQuestCommand(Connection client, string text)
    {
        if (!text.Trim().Equals("@quests", StringComparison.OrdinalIgnoreCase) || client.Playing is not { } character || _world is null) return false;
        if (character.ActiveHunts.Count == 0)
        {
            client.Send(Script2002.Chat("You are on no quest. People with work to give greet you as hunt givers; double-click one to take a quest.", 8));
            return true;
        }
        foreach (var (id, progress) in character.ActiveHunts)
        {
            if (_world.Population.HuntQuests.FirstOrDefault(q => q.Id == id) is not { } quest) continue;
            var giver = _world.Population.Actors.Values.FirstOrDefault(a => a.IsNpc && WorldPopulation.NpcIdentity(a) == quest.Npc);
            var done = Progress(character, quest, progress);
            client.Send(Script2002.Chat($"{quest.Title}: {Objective(quest, done)}" + (done >= quest.Goal ? $". Return to {giver?.Name ?? "the one who sent you"}." : ".") +
                                        $" ({quest.Text})", 8));
        }
        return true;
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
