using GameplayReplay;

// Usage: GameplayReplay <combat|multiplayer|names|skills|equipment|travel> <port> <world.json> [characters.json|game directory] [game directory]
if (args.Length < 3 || !int.TryParse(args[1], out var port))
    return Usage();
var worldPath = args[2];
var dataPath = args.Length > 3 ? args[3] : null;
if (args[0] is "skills" or "skills-resume" && args.Length > 4)
{
    var (definitions, tables) = SkillsScenario.Load(worldPath, args[4]);
    Wire.RankFromAllocatedExperience = (id, xp) => definitions.TryGetValue(id, out var skill) && tables.TryGetValue(skill.Curve, out var table)
        ? table.RankFor(xp, skill.Cap) : 1;
}
var result = args[0] switch
{
    "soak" => SoakScenario.Run(port, dataPath ?? throw new ArgumentException("Soak requires characters.json"),
        args.Length > 4 ? double.Parse(args[4], System.Globalization.CultureInfo.InvariantCulture) : 14400,
        args.Length > 5 ? int.Parse(args[5], System.Globalization.CultureInfo.InvariantCulture) : 3),
    "combat" => CombatScenario.Run(port, worldPath, dataPath, gameDirectory: args.Length > 4 ? args[4] : null),
    "loot-use" => CombatScenario.Run(port, worldPath, dataPath, useLootItems: true, gameDirectory: args.Length > 4 ? args[4] : null),
    "multiplayer" => MultiplayerScenario.Run(port, worldPath),
    "resume" => ResumeScenario.Run(port),
    "equipment" when dataPath is not null => EquipmentScenario.Run(port, dataPath, args.Length > 4 ? args[4] : null),
    "travel" when dataPath is not null && args.Length > 4 => TravelScenario.Run(port, worldPath, dataPath, args[4]),
    "creature" when dataPath is not null && args.Length > 4 => CreatureScenario.Run(port, worldPath, args[4]),
    "aggression" => AggressionScenario.Run(port, worldPath),
    "casters" => CasterScenario.Run(port, dataPath),
    "make-character" when dataPath is not null => MakeCharacterScenario.Run(port, dataPath), // not a phase: GameplayReplay make-character PORT - NAME
    "remove-character" when dataPath is not null => MakeCharacterScenario.Remove(port, dataPath),
    "movement" => MovementScenario.Run(port),
    "penalties" when dataPath is not null => PenaltiesScenario.Run(port, worldPath, dataPath),
    "social" when args.Length > 4 => SocialScenario.Run(port, args[4]),
    "host-tools" when dataPath is not null && args.Length > 4 => HostToolsScenario.Run(port, worldPath, dataPath, args[4]),
    "armoury" when dataPath is not null && args.Length > 4 => ArmouryScenario.Run(port, worldPath, dataPath, args[4]),
    "hotbar" when dataPath is not null => HotbarScenario.Run(port, dataPath),
    "recall-save" when dataPath is not null && args.Length > 4 => RecallRestartScenario.Save(port, worldPath, dataPath, args[4]),
    "recall-resume" when dataPath is not null && args.Length > 4 => RecallRestartScenario.Resume(port, worldPath, dataPath, args[4]),
    "names" => NamesScenario.Run(port, dataPath),
    "skills" when dataPath is not null => SkillsScenario.Run(port, worldPath, dataPath),
    "skills-resume" when dataPath is not null => SkillsResumeScenario.Run(port, dataPath),
    "places" when args.Length > 4 => PlacesScenario.Run(port, worldPath, args[4]),
    "events" when args.Length > 4 => EventsScenario.Run(port, worldPath, args[4]),
    "npcs" when args.Length > 4 => NpcScenario.Run(port, args[4]),
    "chat-npcs" when args.Length > 4 => ChatNpcScenario.Run(port, args[4]),
    "npc-life" when args.Length > 4 => NpcLifeScenario.Run(port, worldPath, args[4]),
    "dungeons" when args.Length > 4 => DungeonPortalsScenario.Run(port, args[4]),
    "effects" when dataPath is not null && args.Length > 4 => EffectsScenario.Run(port, worldPath, dataPath, args[4]),
    "society" when dataPath is not null => SocietyScenario.Run(port, dataPath),
    "chat" => ChatScenario.Run(port),
    "death-corpse" => DeathCorpseScenario.Run(port, dataPath),
    "kin-loot" => KinLootScenario.Run(port),
    "live" => LiveWorldScenario.Run(port, dataPath),
    "quests" => QuestsScenario.Run(port),
    "species" => SpeciesScenario.Run(port, dataPath),
    "visibility" => VisibilityScenario.Run(port),
    "broth" => BrothScenario.Run(port),
    "wiki" => WikiScenario.Run(port),
    "hovel" => HovelScenario.Run(port),
    "vitals-2002" => Vitals2002Scenario.Run(port),
    "pvp" => PvpScenario.Run(port),
    "pvp-resume" => PvpScenario.Resume(port),
    "dupes" => DupeScenario.Run(port, dataPath),
    "dupes-resume" => DupeScenario.Resume(port, dataPath),
    "events-overlap" => EventsOverlapScenario.Run(port),
    "crash" => CrashScenario.Run(port, dataPath),
    "crash-resume" => CrashScenario.Resume(port, dataPath),
    "events-resume" => EventsOverlapScenario.Resume(port),
    "admin" when dataPath is not null => AdminScenario.Run(port, dataPath),
    "probe" when args.Length > 3 => ProbeScenario.Run(port, args[3]),
    _ => Usage()
};
// A loot window call about an object the game no longer has crashed the 2002 game (ReplayClient.CrashRisks): any scenario fails on one.
foreach (var risk in ReplayClient.CrashRisks.Distinct()) Console.WriteLine($"FAIL  the 2002 game would crash: {risk}");
return ReplayClient.CrashRisks.Count > 0 && result == 0 ? 1 : result;

static int Usage()
{
    Console.WriteLine("Usage: GameplayReplay <combat|multiplayer|names> <port> <world.json> [characters.json]");
    Console.WriteLine("       GameplayReplay skills <port> <world.json> <game directory>");
    Console.WriteLine("       GameplayReplay skills-resume <port> <world.json> <characters.json>");
    Console.WriteLine("       GameplayReplay equipment <port> <world.json> <characters.json>");
    Console.WriteLine("       GameplayReplay travel <port> <world.json> <characters.json> <game directory>");
    Console.WriteLine("       GameplayReplay host-tools <port> <server exe> <new scratch characters.json> <game directory>");
    Console.WriteLine("       GameplayReplay armoury <port> <server exe> <new scratch characters.json> <game directory>");
    return 2;
}
