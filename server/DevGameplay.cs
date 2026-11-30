namespace MODAC2.Server;

internal sealed partial class GameServer
{
    // An easy first target: a creature that drops loot but cannot overwhelm a level 1 character.
    private const uint EasyCreatureMinimumHealth = 20, EasyCreatureMaximumHealth = 60, EasyCreatureMaximumDamage = 12;
    private const float HuntArrivalDistance = 2.5f;

    /// <summary>
    /// Test aids, only with --dev. <c>@hunt</c> moves the character next to the nearest easy creature that drops
    /// loot (the starting areas have only dangerous creatures nearby); <c>@start</c> returns to the starting place;
    /// <c>@xp N</c> grants experience.
    /// </summary>
    private bool HandleDevCommand(Connection client, string text)
    {
        if (!_devCommands || client.Playing is not { } character) return false;
        var command = text.Trim();
        // @xp N: earn N experience, as a kill would give it.
        var words = command.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 2 && words[0].Equals("@xp", StringComparison.OrdinalIgnoreCase))
        {
            if (!uint.TryParse(words[1], out var amount) || amount == 0) client.Send(Script2002.Chat("Use @xp followed by a whole number, e.g. @xp 500."));
            else { AwardExperience(client, character, amount); client.Send(Script2002.Chat($"You are given {amount} experience (development aid).", 8)); }
            return true;
        }
        // @nearby [METRES]: everything that is not a creature within METRES (60), with where it came from: placed from the
        // captures, on a town's gathering grid, a portal hall, the live world (to find what does not belong somewhere).
        if (words.Length is 1 or 2 && words[0].Equals("@nearby", StringComparison.OrdinalIgnoreCase) && _world is not null)
        {
            var radius = words.Length == 2 && float.TryParse(words[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var r) ? Math.Clamp(r, 5, 2000) : 60f;
            var standing = Position(character);
            var near = _world.Population.Actors.Values.Where(a => !a.IsCreature)
                .Select(a => (Actor: a, Far: WorldPopulation.Distance(standing, a.At))).Where(x => x.Far <= radius).OrderBy(x => x.Far).ToList();
            client.Send(Script2002.Chat($"{near.Count} thing(s) other than creatures within {radius:0} m (development aid):", 8));
            foreach (var (actor, far) in near.Take(120))
                client.Send(Script2002.Chat($"{far:0} m: {actor.Name} [{(actor.IsNpc ? $"NPC, {actor.NpcRole}, {actor.NpcOrigin}" : actor.Destination is not null ? "portal" : "object")}] 0x{actor.Entity:X8}", 8));
            return true;
        }
        // @hurt N: lose N health (not below 1), to try a heal.
        // @calm: every creature fighting the character lets it go, and none starts a fight with it for 30 seconds (for tests that
        // need the character out of combat: since 0.4.51 creatures go round what stands in their way, so a passer-by joins more often).
        if (command.Equals("@calm", StringComparison.OrdinalIgnoreCase))
        {
            client.ProtectedUntil = Math.Max(client.ProtectedUntil, Elapsed + 30);
            var released = 0;
            foreach (var pursuer in _world!.Population.Actors.Values.Where(a => a.IsCreature && a.Attacker == character.Id))
            { pursuer.Attacker = 0; pursuer.NextAggroCheck = client.ProtectedUntil; released++; }
            client.Send(Script2002.Chat($"Calm: {released} creature(s) let you go, and none starts a fight with you for 30 seconds (development aid).", 8));
            return true;
        }
        // @weaken PERCENT: the selected creature drops to PERCENT of its health (at least 1), to see it flee (CreatureAggression).
        if (words.Length == 2 && words[0].Equals("@weaken", StringComparison.OrdinalIgnoreCase))
        {
            if (!uint.TryParse(words[1], out var percent) || percent is 0 or > 100 || _world is null ||
                !_world.Population.Actors.TryGetValue(client.Target, out var weakened) || !weakened.IsCreature || weakened.Health == 0)
            { client.Send(Script2002.Chat("Select a living creature, then use @weaken followed by a percentage, e.g. @weaken 10.")); return true; }
            weakened.Health = (uint)Math.Max(1, (ulong)weakened.Maximum * percent / 100);
            SendCreatureHealth(weakened);
            client.Send(Script2002.Chat($"{weakened.Name} is weakened to {weakened.Health} of {weakened.Maximum} health (development aid).", 8));
            return true;
        }
        if (words.Length == 2 && words[0].Equals("@hurt", StringComparison.OrdinalIgnoreCase))
        {
            if (!uint.TryParse(words[1], out var amount) || amount == 0 || character.Health == 0)
            { client.Send(Script2002.Chat("Use @hurt followed by a whole number, e.g. @hurt 60, while alive.")); return true; }
            character.Health = Math.Max(1, character.Health - Math.Min(character.Health, amount));
            Script2002.SendVitals(client, character);
            client.Send(Script2002.Chat($"You lose health: {character.Health} left (development aid).", 8));
            return true;
        }
        // @goto NAME: next to the nearest NPC whose name contains NAME (a vendor, a hunt giver; @npcs NAME says where they are).
        if (words.Length >= 2 && words[0].Equals("@goto", StringComparison.OrdinalIgnoreCase))
        {
            var wanted = command[5..].Trim();
            if (_world is null || character.Health == 0) { client.Send(Script2002.Chat("You must be alive to travel.")); return true; }
            var from = Position(character);
            var npc = _world.Population.Actors.Values.Where(a => a.IsNpc && a.Name.Contains(wanted, StringComparison.OrdinalIgnoreCase))
                .OrderBy(a => a.Name.Equals(wanted, StringComparison.OrdinalIgnoreCase) ? 0 : 1)
                .ThenBy(a => WorldPopulation.Distance(from, a.At) is var d && float.IsFinite(d) ? d : float.MaxValue).FirstOrDefault();
            if (npc is null)
            {
                if (GoToZone(client, wanted)) return true; // a conflict zone (PvpGameplay.cs)
                // A town of events.json: its arrival point (where its people and, beside the Lugian halls, the portal hall are).
                if (Events.Towns.FirstOrDefault(t => t.Name.Contains(wanted, StringComparison.OrdinalIgnoreCase)) is { } town)
                {
                    var townArrival = new Placement(town.Cell, town.X, town.Y, town.Z, 0);
                    Relocate(client, _world.Population.Surfaces.NearestGround(townArrival) ?? townArrival);
                    client.Send(Script2002.Chat($"You travel to {town.Name} (development aid).", 8));
                    return true;
                }
                client.Send(Script2002.Chat($"No NPC matches \"{wanted}\".")); return true;
            }
            var beside = OutdoorGrid.IsOutdoor(npc.At.Cell)
                ? OutdoorGrid.Offset(npc.At.Cell, npc.At.X, npc.At.Y, -2, 0) is var (cell, x, y) ? new Placement(cell, x, y, npc.At.Z, 64) : npc.At
                : npc.At with { X = npc.At.X - 1.5f, Heading = 64 };
            Relocate(client, beside);
            client.Send(Script2002.Chat($"You travel to {npc.Name} (development aid; object 0x{npc.Id:X16}).", 8));
            return true;
        }
        // @gold N: N gold in the pouch, as kills would give it (for trying the vendors).
        if (words.Length == 2 && words[0].Equals("@gold", StringComparison.OrdinalIgnoreCase))
        {
            if (!uint.TryParse(words[1], out var gold) || gold == 0 || character.Gold > uint.MaxValue - gold)
                client.Send(Script2002.Chat("Use @gold followed by a whole number, e.g. @gold 100."));
            else
            {
                character.Gold += gold;
                _characters.Save();
                client.Send(Script2002.Initialize(character));
                client.Send(Script2002.Chat($"You are given {gold} gold (development aid). You have {character.Gold}.", 8));
            }
            return true;
        }
        // @crit always|never|normal: force critical hits on or off for everyone, so a test can see one (the rule is 5%).
        if (words.Length == 2 && words[0].Equals("@crit", StringComparison.OrdinalIgnoreCase))
        {
            _forcedCritical = words[1].ToLowerInvariant() switch { "always" => true, "never" => false, _ => null };
            client.Send(Script2002.Chat($"Critical hits: {words[1].ToLowerInvariant() switch { "always" => "always", "never" => "never", _ => "by chance" }} (development aid).", 8));
            return true;
        }
        // @defence always|never|chance: every block, parry and counter succeeds, none does, or by chance (CombatDefence.cs).
        if (words.Length == 2 && words[0].Equals("@defence", StringComparison.OrdinalIgnoreCase))
        {
            _forcedDefence = words[1].ToLowerInvariant() switch { "always" => true, "never" => false, _ => null };
            client.Send(Script2002.Chat($"Blocks, parries and counters: {words[1].ToLowerInvariant() switch { "always" => "always", "never" => "never", _ => "by chance" }} (development aid).", 8));
            return true;
        }
        // @treasure always|off: every kill drops treasure (or by chance again); @treasure LEVEL [GRADE]: one treasure, rolled
        // as for a creature of that level (or in that grade), straight into the pack. Development aids for the treasure tests.
        if (words.Length >= 2 && words[0].Equals("@treasure", StringComparison.OrdinalIgnoreCase))
        {
            if (words[1].Equals("always", StringComparison.OrdinalIgnoreCase) || words[1].Equals("off", StringComparison.OrdinalIgnoreCase))
            {
                _treasureAlways = words[1].Equals("always", StringComparison.OrdinalIgnoreCase);
                _treasureGrade = _treasureAlways && words.Length >= 3 && int.TryParse(words[2], out var fixedGrade) ? Math.Clamp(fixedGrade, 0, TreasureCatalog.MaximumGrade) : -1;
                client.Send(Script2002.Chat($"Treasure: {(_treasureAlways ? "every kill" : "by chance")} (development aid).", 8));
                return true;
            }
            if (!uint.TryParse(words[1], out var level) || level is 0 or > 200) { client.Send(Script2002.Chat("@treasure LEVEL [GRADE], or @treasure always|off.")); return true; }
            if (character.Items.Count(i => i.Equipped == 0) >= 42) { client.Send(Script2002.Chat("Your backpack is full.")); return true; }
            var forced = words.Length >= 3 && int.TryParse(words[2], out var g) ? Math.Clamp(g, 0, TreasureCatalog.MaximumGrade) : -1;
            if (_world!.Population.Treasure.Roll(level, character, 0, Random.Shared) is not { } rolled)
            { client.Send(Script2002.Chat("No treasure suits that level.")); return true; }
            var grade = forced >= 0 ? forced : rolled.Grade;
            var given = new SavedItem { Id = NextCharacterItemId(character), Entity = rolled.Item.Entity, Visual = rolled.Item.Visual,
                Implement = rolled.Item.Implement, Mask = rolled.Item.Mask, Hand = rolled.Item.Hand,
                Name = TreasureCatalog.GradedName(rolled.Item.Name, grade), LootGrade = grade };
            given.TakeDefinitionFrom(rolled.Item);
            character.Items.Add(given);
            _characters.Save();
            client.Send(Script2002.Item(character, given));
            client.Send(Script2002.Initialize(character));
            client.Send(Script2002.Chat($"You are given {given.Name} (treasure grade {grade}, entity 0x{given.Entity:X8}; development aid).", 8));
            return true;
        }
        // @item 47000FDC: a copy of an installed item definition in the pack (clothing, armour, the loot catalogue), for
        // testing what the game does with it. The item is made exactly as loot is.
        if (words.Length == 2 && words[0].Equals("@item", StringComparison.OrdinalIgnoreCase))
        {
            if (_world is null || !uint.TryParse(words[1].Replace("0x", "", StringComparison.OrdinalIgnoreCase),
                    System.Globalization.NumberStyles.HexNumber, null, out var entity) ||
                !_world.Population.ItemTemplates.TryGetValue(entity, out var template))
            { client.Send(Script2002.Chat("Use @item followed by an installed item definition, e.g. @item 47000FDC.")); return true; }
            if (character.Items.Count(candidate => candidate.Equipped == 0) >= 42)
            { client.Send(Script2002.Chat("Your backpack is full.")); return true; }
            var item = new SavedItem {
                Id = NextCharacterItemId(character), Entity = template.Entity, Visual = template.Visual,
                Implement = template.Implement, Mask = template.Mask, Hand = template.Hand, Name = template.Name
            };
            item.TakeDefinitionFrom(template);
            character.Items.Add(item);
            _characters.Save();
            client.Send(Script2002.Item(character, item));
            client.Send(Script2002.Initialize(character));
            client.Send(Script2002.Chat($"{item.Name} is put in your backpack (development aid).", 8));
            return true;
        }
        // @raid [N]: a raid on the town nearest the character now (N raiders, else the content file's number); @boss: a roaming
        // boss grown from the creature nearest the character; @event end: ends both, as their time running out would.
        if (words.Length is 1 or 2 && words[0].Equals("@raid", StringComparison.OrdinalIgnoreCase))
        {
            var count = Events.Raids?.Raiders ?? 5;
            if (words.Length == 2 && (!int.TryParse(words[1], out count) || count is < 1 or > 20))
            { client.Send(Script2002.Chat("Use @raid, or @raid followed by 1 to 20 raiders.")); return true; }
            if (StartRaid(Position(character), count) is { } why) client.Send(Script2002.Chat(why));
            return true;
        }
        if (command.Equals("@boss", StringComparison.OrdinalIgnoreCase))
        {
            if (StartBoss(Position(character)) is { } why) client.Send(Script2002.Chat(why));
            return true;
        }
        if (words[0].Equals("@incursion", StringComparison.OrdinalIgnoreCase))
        {
            if (StartIncursion(Position(character), command.Length > 10 ? command[10..].Trim() : "") is { } why) client.Send(Script2002.Chat(why));
            return true;
        }
        if (command.Equals("@event end", StringComparison.OrdinalIgnoreCase))
        {
            if (_raid is null && _boss is null && _incursion is null) client.Send(Script2002.Chat("No world event is under way."));
            EndRaid(); EndBoss(); EndIncursion(false);
            return true;
        }
        // @die: dies on the spot, through the same death sequence a creature's blow uses (vitae included).
        if (command.Equals("@die", StringComparison.OrdinalIgnoreCase))
        {
            if (character.Health == 0) client.Send(Script2002.Chat("You are already dead."));
            else KillPlayer(client, character, "a development aid");
            return true;
        }
        // "@hunt kin": a creature the captures never saw drop anything, which drops from its kin's table (Kingsland's rule).
        var kinOnly = command.Equals("@hunt kin", StringComparison.OrdinalIgnoreCase);
        // "@hunt NAME": the nearest living creature whose name contains NAME, in a dungeon too (a quest's creatures, a warden).
        var named = !kinOnly && command.StartsWith("@hunt ", StringComparison.OrdinalIgnoreCase) ? command[6..].Trim() : "";
        var hunt = kinOnly || named.Length > 0 || command.Equals("@hunt", StringComparison.OrdinalIgnoreCase);
        var start = command.Equals("@start", StringComparison.OrdinalIgnoreCase);
        if (!hunt && !start) return false;

        if (character.Health == 0) { client.Send(Script2002.Chat("You must be alive to travel.")); return true; }
        if (_world is null) return true;

        if (start)
        {
            Relocate(client, Appearance.Find(character.Species, character.Sex)!.Start);
            client.Send(Script2002.Chat("You return to your starting place.", 8));
            return true;
        }

        var here = Position(character);
        var population = _world.Population;
        if (named.Length > 0)
        {
            var found = population.Actors.Values.Where(a => a.IsCreature && a.Health > 0 && a.Name.Contains(named, StringComparison.OrdinalIgnoreCase))
                .OrderBy(a => WorldPopulation.Distance(here, a.At)).FirstOrDefault();
            if (found is null) { client.Send(Script2002.Chat($"No living creature named like {named} is in this world.")); return true; }
            var far = WorldPopulation.Distance(here, found.At);
            var beside = OutdoorGrid.IsOutdoor(found.At.Cell)
                ? OutdoorGrid.Offset(found.At.Cell, found.At.X, found.At.Y, -HuntArrivalDistance, 0) is var (c, x, y) ? new Placement(c, x, y, found.At.Z, 64) : found.At
                // Indoors, in the creature's own room (what a room shows follows its own list of rooms it sees).
                : population.Surfaces.NearestGround(found.At with { X = found.At.X - 1.5f, Heading = 64 }) is { } near && near.Cell == found.At.Cell
                    ? near : found.At with { Heading = 64 };
            Relocate(client, beside);
            client.Send(Script2002.Chat($"Hunting grounds: {found.Name} (level {found.Level}, {found.Maximum} health) was " +
                                        $"{(float.IsFinite(far) ? $"{far:F0} metres away" : "far away")} (object 0x{found.Id:X16}). Select it and attack.", 8));
            return true;
        }
        var target = population.Actors.Values
            .Where(actor => actor.IsCreature && actor.Health > 0 &&
                            actor.Maximum is >= EasyCreatureMinimumHealth and <= EasyCreatureMaximumHealth &&
                            actor.Damage <= EasyCreatureMaximumDamage &&
                            (actor.At.Cell & 0xFFFF) is > 0 and <= 64 &&
                            (kinOnly ? !population.LootBundles.ContainsKey(actor.Entity) && population.LootKin.ContainsKey(actor.Entity)
                                     : population.LootBundles.ContainsKey(actor.Entity)))
            .OrderBy(actor => WorldPopulation.Distance(here, actor.At))
            .FirstOrDefault();
        if (target is null)
        {
            client.Send(Script2002.Chat("No easy creature that drops loot is loaded in these game files."));
            return true;
        }

        var distance = WorldPopulation.Distance(here, target.At);
        // Arrive just west of the creature, facing it (heading 64 is east).
        var (arrivalCell, arrivalX, arrivalY) = OutdoorGrid.Offset(target.At.Cell, target.At.X, target.At.Y, -HuntArrivalDistance, 0);
        var arrival = new Placement(arrivalCell, arrivalX, arrivalY, target.At.Z, 64);
        Relocate(client, arrival);
        var away = float.IsFinite(distance) ? $"{distance:F0} metres away" : "far away";
        client.Send(Script2002.Chat(
            $"Hunting grounds: {target.Name} (level {target.Level}, {target.Maximum} health) was {away}. Select it and attack.", 8));
        return true;
    }
}
