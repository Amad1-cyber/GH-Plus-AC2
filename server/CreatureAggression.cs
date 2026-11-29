namespace MODAC2.Server;

/// <summary>
/// When a creature that nobody is fighting starts a fight by itself, and when a fight is called off. The distances are the
/// creature's own: its recovered profile gives how far it notices a player (perception) and how far from where it was
/// placed it will follow one (homesick; 0 means the profile sets no leash). Two rules are the server's own, because the
/// installed data does not say: a creature only picks a fight with a player at most <see cref="LevelMargin"/> levels below
/// it, so a new character is not hunted down by creatures it cannot hope to beat; and a creature only looks for a fight
/// when it is at home, so one that just gave up does not turn straight round and start the chase again.
/// </summary>
internal static class CreatureAggression
{
    /// <summary>Native perception still applies, with a wider upper bound for alert creatures.</summary>
    public const float NoticeCap = 48f;
    /// <summary>The gap a pursuer tolerates; its native home leash still ends a chase.</summary>
    public const float PursuitDistance = 60f;

    /// <summary>A creature only starts a fight with a player whose level is at least its own level minus this.</summary>
    public const uint LevelMargin = 2;

    /// <summary>"Home" means this close to the spawn point.</summary>
    public const float HomeRadius = 2f;

    /// <summary>
    /// Seconds after the game finishes drawing the scene (a login, a resurrection, a recall, a portal trip) during which no
    /// creature starts a fight with the player. Without it a character that logged out mid-fight could be killed before
    /// the game had even shown it the world (seen in the real game, 2026-11-27). The server's own rule.
    /// </summary>
    public const float ArrivalGrace = 10f;

    /// <summary>How often an idle creature looks around, in seconds.</summary>
    public const float LookEvery = 1f;

    public static float NoticeRadius(WorldActor creature) => Math.Min(creature.Perception, NoticeCap);

    /// <summary>Whether this creature, standing where it is, would start a fight with this player.</summary>
    public static bool WouldAttack(WorldActor creature, SavedCharacter player, float distance) =>
        creature.IsCreature && creature.Health > 0 && player.Health > 0 &&
        creature.Perception > 0 && distance <= NoticeRadius(creature) &&
        creature.Level <= player.Level + LevelMargin &&
        WorldPopulation.Distance(creature.At, creature.SpawnAt) <= HomeRadius;

    /// <summary>Whether the creature has been drawn further from its spawn point than its profile allows.</summary>
    public static bool BeyondLeash(WorldActor creature) =>
        creature.Homesick > 0 && WorldPopulation.Distance(creature.At, creature.SpawnAt) > creature.Homesick;

    public static bool AtHome(WorldActor creature) => WorldPopulation.Distance(creature.At, creature.SpawnAt) <= 0.5f;

    /// <summary>
    /// Whether a creature in one cell can reach a player in another at all: both outdoors, the same room, or rooms of one
    /// dungeon or building that see each other (<paramref name="sees"/>). The 2002 data has no passage between the landscape and
    /// its rooms, so a creature outside never notices or strikes a player inside, or the other way round, through a wall (0.4.44,
    /// the 1.0.00 list's "prevent attacks through inaccessible walls"). Outdoors, walls and rocks are judged by
    /// <see cref="SurfacePlacement.OutdoorSight"/>.
    /// </summary>
    public static bool Reachable(uint creatureCell, uint playerCell, Func<uint, uint, bool> sees) =>
        OutdoorGrid.IsOutdoor(creatureCell)
            ? OutdoorGrid.IsOutdoor(playerCell)
            : creatureCell == playerCell || OutdoorGrid.SameDungeon(creatureCell, playerCell) && sees(creatureCell, playerCell);
}
