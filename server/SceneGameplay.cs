using AC2RE.Definitions;

namespace MODAC2.Server;

internal sealed partial class GameServer
{
    private float _nextRegeneration;
    private float _nextBackup; // 0 until the first tick: the start-up copy is made by Program before the server runs
    private float _nextSpaceCheck; // 0: the first tick checks the room left for the saves
    private Placement Position(SavedCharacter character) => character.Position ?? CraftStart(character);

    private void RefreshScene(Connection client)
    {
        if (_world is null || client.Playing is not { } character || !client.SceneReady) return;
        var at = Position(character);
        // What the player sees: within 180 m by sight (a building's rooms and the street see each other), at most 256. A world
        // event's raiders and boss come first, so a crowded town cannot leave them out. So that nothing flickers at the edges,
        // what is already shown stays until 195 m and keeps its place against newcomers up to 15 m nearer.
        const float SightRadius = 180, KeepRadius = 195, KeepBonus = 15;
        bool Shown(ulong id) => client.Visible.Contains(id);
        var actors = _world.Population.Near(at, KeepRadius, sight: true)
            .Select(a => (Actor: a, Metres: WorldPopulation.SightDistance(at, a.At)))
            .Where(x => x.Metres <= SightRadius || Shown(x.Actor.Id))
            .OrderBy(x => x.Actor.Temporary ? 0 : x.Actor.IsNpc || x.Actor.IsPortal || x.Actor.IsLifestone ? 1 : 2)
            .ThenBy(x => Shown(x.Actor.Id) ? x.Metres - KeepBonus : x.Metres)
            .Take(256).Select(x => x.Actor).ToDictionary(a => a.Id);
        var peers = _clients.Values
            .Where(other => other != client && other.SceneReady && other.Playing is not null)
            .Where(other => WorldPopulation.SightDistance(at, Position(other.Playing!)) <= (Shown(other.Playing!.Id) ? KeepRadius : SightRadius))
            .ToArray();
        var desired = actors.Keys.ToHashSet();
        foreach (var peer in peers)
        {
            desired.Add(peer.Playing!.Id);
            foreach (var item in peer.Playing.Items.Where(item => Apparel.IsHand(item.Equipped))) desired.Add(item.Id);
        }
        foreach (var id in client.Visible.Where(id => !desired.Contains(id)).ToList())
        {
            client.Send(DestroyObject(id)); client.Visible.Remove(id);
        }
        foreach (var actor in actors.Values)
            if (client.Visible.Add(actor.Id))
            {
                client.SceneLifetimes.Track(actor.Id);
                client.Send(actor.Create());
                if (actor.IsCreature && actor.Health == 0)
                    client.Send(new RawMessage(0x1006A, OrderingType.VISUAL_ORDERED, Script2002.Build(data =>
                    { data.Write(actor.Id); data.Write(actor.Instance); data.Write((ushort)0); data.Write(0x102u); data.Write(0u); })));
            }
        foreach (var peer in peers)
        {
            var other = peer.Playing!;
            if (!client.Visible.Add(other.Id)) continue;
            // The object's description carries its visual sequence where it stands now and its combat mode, so this viewer's
            // next number is everyone's next number (a separate mode message with the current number would look old).
            client.Send(new RawMessage(Op.CreateObject, OrderingType.UNORDERED,
                _world.CreateObject(other, Position(other), other.Instance, peer.BehaviorStamp, peer.CombatMode)));
            client.Send(new RawMessage(Op.PlayerDescription, OrderingType.PRIVATE_ORDERED,
                _world.PlayerDescription(other)));
            // Held items are objects of their own; worn clothing is part of the body the CreateObject above describes.
            foreach (var item in other.Items.Where(item => Apparel.IsHand(item.Equipped)))
                if (client.Visible.Add(item.Id)) client.Send(Script2002.Item(other, item));
            // The level takes the next number: to the player and to all who see them, this viewer included.
            if (peer.SceneReady) BroadcastLevel(peer);
        }
        client.NextScene = Elapsed + 1;
        GreetNearby(client);
    }

    private ushort ObjectInstance(ulong id)
    {
        if (_world?.Population.Actors.TryGetValue(id, out var actor) == true) return actor.Instance;
        foreach (var peer in _clients.Values)
        {
            if (peer.Playing is not { } character) continue;
            if (character.Id == id) return character.Instance;
            if (character.Items.FirstOrDefault(item => item.Id == id) is { } owned) return owned.InstanceFor(character);
        }
        return 1;
    }

    private RawMessage DestroyObject(ulong id) => DestroyObject(id, ObjectInstance(id));

    private static RawMessage DestroyObject(ulong id, ushort instance) => new(0x100C2, OrderingType.UNORDERED,
        Script2002.Build(data => { data.Write(id); data.Write(instance); data.Write((ushort)0); }));

    private void BroadcastPlayerPosition(Connection moving, Placement position, uint motion)
    {
        if (moving.Playing is not { } character) return;
        var message = new RawMessage(0x10086, OrderingType.UNORDERED, Script2002.Build(data =>
        {
            data.Write(character.Id); data.Write(character.Instance); data.Write((ushort)0);
            data.Write(moving.ClientTime); data.Write(position.Cell);
            data.Write(position.X); data.Write(position.Y); data.Write(position.Z);
            data.Write(motion); data.Write(4u);
            data.Write(moving.PositionStamp); data.Write(moving.ForceStamp); data.Write(moving.TeleportStamp); data.Write((ushort)0);
        }));
        foreach (var observer in _clients.Values)
            if (observer != moving && observer.SceneReady && observer.Visible.Contains(character.Id)) observer.Send(message);
    }

    private void AwardExperience(Connection client, SavedCharacter character, uint amount, bool passUp = true)
    {
        if (amount == 0) return;
        // Worn items that add experience (the Hollow Crown: 5%), at most doubling it.
        var bonus = Math.Clamp(character.Items.Where(i => i.Equipped != 0).Sum(i => Math.Max(0, i.ExperienceBonus)), 0, 100);
        if (bonus > 0) amount = (uint)Math.Min(uint.MaxValue, amount + (ulong)amount * (uint)bonus / 100);

        var previous = PlayerProgression.ForNumber(character.Level);
        // Experience paying back a skill that is being untrained is available to spend again but is not new experience.
        var repaid = RepayUntraining(client, character, amount);
        character.Experience = checked(character.Experience + (amount - repaid));
        character.AvailableExperience = checked(character.AvailableExperience + amount);
        // Vitae lost to deaths comes back as experience is earned (the experience still counts in full).
        if (character.VitaePenalty > 0)
        {
            var span = PlayerProgression.ForNumber(character.Level + 1).Experience - previous.Experience;
            var (penalty, progress, regained) = Vitae.Earn(character.VitaePenalty, character.VitaeProgress, amount, Vitae.PointCost(span));
            character.VitaePenalty = penalty; character.VitaeProgress = progress;
            if (regained > 0)
                client.Send(Script2002.Chat(penalty == 0 ? "Your Vitae is at 100%. You are currently at full vitae." : $"Your Vitae is at {Vitae.Percent(penalty)}.", 8));
        }
        var current = PlayerProgression.ForExperience(character.Experience);
        if (current.Number > previous.Number)
        {
            character.SkillCredits = checked(character.SkillCredits + current.SkillCredits - previous.SkillCredits);
            // What was missing from the (vitae-adjusted) maximum stays missing after the maximum rises.
            var missingHealth = character.HealthCap - Math.Min(character.Health, character.HealthCap);
            var missingVigor = character.VigorCap - Math.Min(character.Vigor, character.VigorCap);
            character.Level = current.Number;
            character.MaxHealth = current.Health;
            character.MaxVigor = current.Vigor;
            if (character.Health > 0)
                character.Health = character.HealthCap > missingHealth ? character.HealthCap - missingHealth : 1;
            if (character.Vigor > 0)
                character.Vigor = character.VigorCap > missingVigor ? character.VigorCap - missingVigor : 1;
            client.Send(Script2002.Chat($"You reached level {current.Number}!", 8));
            client.Send(Script2002.Skills(character));
            if (client.SceneReady) BroadcastLevel(client);
            // The bar is drawn from the experience against the level: once the new level is in, the experience again.
            client.ExperienceAgainAt = Elapsed + 0.75f;
        }

        Script2002.SendVitals(client, character);
        Script2002.SendExperience(client, character);
        // Allegiance: the patron receives a share on top (one level up; the vassal keeps all of theirs).
        if (passUp) PassUpExperience(character, amount);
        _characters.Save();
    }

    /// <summary>
    /// A player's level as the object's public (visual) stat 0x12E (Level). The 2002 game's target panel and experience bar take
    /// the level from the object itself, which starts from the player record 0x8100110F; that record has no level (a creature's
    /// has: the Tanglefoot Vermin's 0x81000F81 holds 0x12E = 6), and the private copy in the description and in 0x10069 does not
    /// reach them, so without this the game shows every player at level 1 and the experience bar stops at 100%. It takes the
    /// next number of the object's one visual sequence (<see cref="Connection.BehaviorStamp"/>), so it must go to everyone who
    /// sees the player (<see cref="BroadcastLevel"/>), and only once the game has the object (from the scene being drawn on).
    /// </summary>
    internal static RawMessage VisualLevel(Connection owner)
    {
        var character = owner.Playing!;
        var stamp = ++owner.BehaviorStamp;
        return new(0x1006A, OrderingType.VISUAL_ORDERED, Script2002.Build(data =>
        {
            data.Write(character.Id); data.Write(character.Instance); data.Write(stamp); data.Write(0x12Eu); data.Write(character.Level);
        }));
    }

    /// <summary>Tells the player and everyone who sees them the player's level (see <see cref="VisualLevel"/>).</summary>
    private void BroadcastLevel(Connection client) => BroadcastPlayer(client, VisualLevel(client));

    private static RawMessage Mode(SavedCharacter character, ushort stamp, uint mode) =>
        new(0x10082, OrderingType.VISUAL_ORDERED, Script2002.Build(data =>
        {
            data.Write(character.Id); data.Write(character.Instance); data.Write(stamp); data.Write(mode);
        }));

    private void SetCombat(Connection client, bool active)
    {
        if (active) StopMusic(client);
        if (active && client.Playing!.Health == 0) { client.Send(Script2002.Chat("You cannot fight while dead.")); return; }
        client.Attacking = active; client.OutOfRangeSaid = false;
        SetPlayerMode(client, active ? WeaponMode(client.Playing!) : PeaceMode);
        client.Send(Script2002.Call(0x8204001B, Script2002.Build(data => Script2002.Integer(data, active ? 1u : 0u))));
    }

    private void Select(Connection client, ulong id)
    {
        client.Target = id;
        if (client.Playing?.Id == id)
        {
            var character = client.Playing;
            client.Send(Script2002.Selection(id, character.Health, character.HealthCap, character.Vigor, character.VigorCap));
        }
        else if (_world?.Population.Actors.TryGetValue(id, out var actor) == true && client.Visible.Contains(id))
            client.Send(Script2002.Selection(id, actor.IsCreature || actor.IsNpc ? actor.Health : 0,
                actor.IsCreature || actor.IsNpc ? actor.Maximum : 1));
        else if (client.Visible.Contains(id) && _clients.Values.FirstOrDefault(other => other != client && other.Playing?.Id == id)?.Playing is { } peer)
            client.Send(Script2002.Selection(id, peer.Health, peer.HealthCap, peer.Vigor, peer.VigorCap));
    }

    private bool Attack(Connection client, uint skill = 0) => Attack(client, skill, out _);

    /// <summary>An attack on the selected creature. <paramref name="struck"/> is the creature when the blow landed and it lives on.</summary>
    private bool Attack(Connection client, uint skill, out WorldActor? struck)
    {
        struck = null;
        if (_world is null || !client.SceneReady || client.Playing is not { } character || character.Health == 0) return false;
        if (Elapsed < client.StunnedUntil) return false;
        if (Elapsed < client.NextAttack) { if (skill != 0) client.Send(Script2002.Chat("Wait for your previous attack to finish.")); return false; }
        // A duel opponent selected: player against player (DuelGameplay.cs); otherwise only creatures can be attacked.
        if (TryAttackDuelOpponent(client, character, skill, out var duelAttacked)) return duelAttacked;
        // Another player selected, outside a duel: Kingsland's PvP rules decide (PvpGameplay.cs).
        if (TryAttackPlayer(client, character, skill, out var pvpAttacked)) return pvpAttacked;
        if (!_world.Population.Actors.TryGetValue(client.Target, out var actor) || !client.Visible.Contains(actor.Id) || !actor.IsCreature || actor.Health == 0)
        {
            client.Attacking = false;
            client.Send(Script2002.Chat("Select a living enemy to attack.")); return false;
        }
        var mode = WeaponMode(character);
        var basic = character.Species switch
        {
            SpeciesType.Human => mode == 0x41000011 ? 0x60u : mode == 0x41000010 ? 0xCFu : 0xB0u,
            SpeciesType.Lugian => mode == 0x41000011 ? 0x111u : mode == 0x41000015 ? 0x1A0u : 0x166u,
            _ => mode == 0x41000011 ? 0x2A0u : mode == 0x41000010 ? 0x316u : 0x2CCu
        };
        // The game's attack button for the weapon's own skill (a sword's 0xB0, a staff's Mind Lash 0x60, a bow's 0xCF) is the
        // weapon's basic attack, as auto-attack is: the race's auto-attack story and reach. Before 0.4.53 it was taken as the skill
        // itself, so a staff reached only Mind Lash's 3 m (your "the attacks on sword and staff" do not work, "the bow does").
        // The button keeps its skill's own damage bonus (asked).
        var asked = skill;
        if (skill == basic) skill = 0;
        var known = _world.Population.Skills.TryGetValue(skill == 0 ? basic : skill, out var definition);
        var behavior = skill != 0 && _world.Population.Skills.TryGetValue(skill, out var active) && active.Behavior != 0
            ? active.Behavior : BasicBehavior(mode);
        // A skill with attack hooks, or a basic attack (the species' own auto-attack for the weapon), gets its story after the roll,
        // with its hooks and the result, so the game draws its effects: a spell's glow and bolt since 0.4.51, a blow's sparks and
        // flinch, an arrow's flight since 0.4.52 (SpellStory).
        var spell = StoryFor(client, character, skill, mode, ref behavior);
        // A basic attack reaches as far as the auto-attack does in the 2002 data (a staff's bolt 20 m, not Mind Lash's 1 m). Every
        // attack reaches at least PlayerReach: creatures strike from up to 4 m (CreatureRoles.MeleeReach), and a sword that reached
        // only 3 m could not answer them (0.4.53, your "the sword is very hard to attack").
        var range = skill == 0 && spell is not null ? Math.Max(PlayerReach, spell.Range) : known ? Math.Max(PlayerReach, definition!.Range) : PlayerReach;
        if (WorldPopulation.Distance(Position(character), actor.At) > range)
        {
            // Out of reach in a fight: the auto-attack waits and strikes again once the target is back in reach (a creature that fled
            // and turns at bay, 0.4.53), said once. A skill used out of reach is refused.
            if (skill == 0 && client.Attacking)
            {
                if (!client.OutOfRangeSaid) { client.Send(Script2002.Chat("Your target is out of range.")); client.OutOfRangeSaid = true; }
                client.NextAttack = Elapsed + 0.5f;
                return false;
            }
            client.Send(Script2002.Chat("Your target is out of range.")); client.Attacking = false; return false;
        }
        client.OutOfRangeSaid = false;
        var visual = Appearance.Find(character.Species, character.Sex)!.Visual;
        if (!_world.Population.Animations.Supports(visual, mode, behavior))
        {
            client.Attacking = false;
            client.Send(Script2002.Chat("Equip a weapon that supports this attack before using it."));
            return false;
        }
        // Attacked, the creature turns on its attacker, angry (Provoke: its stance and taunt when it was not yet fighting).
        client.NextAttack = Elapsed + AttackInterval(character); Provoke(actor, character.Id);
        // Attacking ends the arrival grace: it shields someone still arriving, not someone already fighting.
        client.ProtectedUntil = Math.Min(client.ProtectedUntil, Elapsed);
        if (client.CombatMode != mode) SetPlayerMode(client, mode);
        // A basic attack in magic mode names its basic spell (the species' basic magic skill), so the game draws the spell's
        // own visual effect, not the casting motion alone (0.4.48, your "fix spells to show an effect of 3d animation").
        var story = skill == 0 && mode == 0x41000011 && definition is not null ? basic : skill;
        if (spell is null) BroadcastPlayer(client, AttackStory(character, ++client.BehaviorStamp, behavior, actor.Id, story));
        var ratings = CombatRatings(mode);
        if (!CombatRules.PlayerHits(character, actor, ratings.Attack, ratings.Defense))
        {
            if (spell is not null) BroadcastPlayer(client, SpellStory(character.Id, character.Instance, ++client.BehaviorStamp, behavior, actor.Id, spell, MissResult, MainWeaponId(character)));
            client.Send(Script2002.Chat($"Your attack misses {actor.Name}.", 2));
            if (skill == 0) StrikeOffhand(client, character, actor);
            return true;
        }
        var normal = EffectDamage(character.Effects, BalancedPlayerDamage((uint)(8 + character.Level * 2 + (asked == 0 ? 0 : character.Skills.GetValueOrDefault(asked) * 3)) + CraftWeaponBonus(character)));
        var critical = RollCritical(skill != 0 && definition?.Id == skill && definition.CriticalStrikes);
        if (spell is not null)
            BroadcastPlayer(client, SpellStory(character.Id, character.Instance, ++client.BehaviorStamp, behavior, actor.Id, spell,
                critical ? CriticalResult : HitResult, MainWeaponId(character)));
        var damage = Math.Min(actor.Health, critical ? CriticalHits.Damage(normal) : normal);
        actor.Health -= damage; RecordDamage(actor, character, damage);
        ShowCreatureDamage(actor, character.Id, -(int)damage);
        SendCreatureHealth(actor);
        client.Send(Script2002.Chat(critical ? $"Critical hit! You hit {actor.Name} for {damage} damage." : $"You hit {actor.Name} for {damage} damage.", 2));
        if (actor.Health == 0) DefeatCreature(client, character, actor);
        else struck = actor;
        if (skill == 0 && actor.Health > 0) StrikeOffhand(client, character, actor);
        if (skill != 0 && definition is not null) AreaAttack(client, character, definition, actor, normal);
        return true;
    }

    /// <summary>A creature's health for everyone who sees it: the bar over it and, for those who have it selected, the panel.</summary>
    private void SendCreatureHealth(WorldActor actor)
    {
        // A public stat takes the creature's next visual number like its other visual updates (a 0 would look old once it fought).
        var stamp = ++actor.VisualStamp;
        Broadcast(actor, new RawMessage(0x1006A, OrderingType.VISUAL_ORDERED, Script2002.Build(data =>
        {
            data.Write(actor.Id); data.Write(actor.Instance); data.Write(stamp); data.Write(0x102u); data.Write(actor.Health);
        })));
        foreach (var observer in _clients.Values.Where(c => c.Playing is not null && c.Target == actor.Id && c.Visible.Contains(actor.Id)))
            observer.Send(Script2002.Selection(actor.Id, actor.Health, actor.Maximum));
    }

    /// <summary>A player defeated a creature (a blow, or one of their skill's effects): gold, experience, hunts, loot, events.</summary>
    private void DefeatCreature(Connection killer, SavedCharacter killerCharacter, WorldActor actor)
    {
        // The kill goes to whoever did the most damage this life (KillCredit.cs), not simply to the killing blow.
        var (client, character) = KillCredit(actor, killer, killerCharacter);
        actor.DamageBy.Clear();
        CreatureDies(actor);
        character.Gold += Math.Max(1, actor.Level);
        // Shared with fellows nearby (Kingsland's rule); all of it when alone.
        AwardKillExperience(client, character, actor);
        RecordHuntKill(client, character, actor);
        var lootCount = DropCorpseLoot(actor, character);
        var glyph = DropGlyph(actor, character); // a hoarding creature's vault glyph, now and then (GlyphGameplay.cs)
        if (glyph) lootCount++;
        if (DropQuestItem(client, character, actor)) lootCount++; // a collect quest's item, for whoever is on it (QuestGameplay.cs)
        killer.Attacking = false;
        var earned = KillExperience(actor);
        var boosted = CommunityExperience() > 1 ? $" ({CommunityExperience():0.##}x: {ExperienceSource()})" : "";
        client.Send(Script2002.Chat(lootCount > 0
            ? $"You defeated {actor.Name}, earned {earned} experience{boosted}, and found loot on its corpse."
            : $"You defeated {actor.Name} and earned {earned} experience{boosted}.", 8));
        if (glyph) client.Send(Script2002.Chat($"It hoarded {VaultGlyphs.WithArticle(actor.Glyph!)}: it is on its corpse. (@glyphs says which vault it opens.)", 8));
        if (!ReferenceEquals(client, killer))
            killer.Send(Script2002.Chat($"{character.Name} did the most damage to {actor.Name} and takes the kill and its loot.", 8));
        EventCreatureDefeated(character, actor);
        AnnounceWardenDefeat(character, actor);
        // Last, so a kill that meets a world objective is not itself paid at the reward it starts (WorldObjectives.cs).
        RecordObjectiveKill(character, actor);
        _characters.Save();
    }

    /// <summary>A creature's death itself (also one nobody can claim: an effect whose caster has gone).</summary>
    private void CreatureDies(WorldActor actor)
    {
        actor.Health = 0;
        actor.Mode = DeadMode; actor.FleeUntil = 0;
        // It drops where it stands: the 2002 death motion, then the dead mode its corpse keeps until it respawns.
        Broadcast(actor, Behavior(actor.Id, actor.Instance, ++actor.VisualStamp, DeathBehavior, DeadMode));
        actor.RespawnAt = Elapsed + (actor.WardenOf is null ? 30 : WardenRespawnSeconds);
        actor.Effects.Clear();
        actor.StunnedUntil = 0;
    }

    private void Broadcast(WorldActor actor, INetMessage message)
    {
        foreach (var observer in _clients.Values.Where(c => c.Playing is not null && c.Visible.Contains(actor.Id))) observer.Send(message);
    }

    /// <summary>
    /// A creature's (or an NPC's) move, to everyone who sees it. Each move takes the object's next position stamp: the game applies
    /// a position only when its stamp is newer than the last one it has (the position pack's stamps: position, forced position,
    /// teleport; AC2RE's server takes ++timestamps[POSITION] for every move, as the players' own moves here always did). Until
    /// 0.4.53 a creature's stamp was always 0, so the game showed creatures standing where they appeared while the server walked
    /// them about, and their blows came from where the game did not show them (your "enemies don't seem to run and stalk").
    /// The pack also had 8 bytes too many after its three stamps.
    /// </summary>
    private void BroadcastCreaturePosition(WorldActor actor, byte heading)
    {
        if (++actor.PositionStamp == 0) actor.PositionStamp = 1;
        var stamp = actor.PositionStamp;
        var message = new RawMessage(0x10086, OrderingType.UNORDERED, Script2002.Build(data =>
        {
            data.Write(actor.Id); data.Write(actor.Instance); data.Write((ushort)0);
            data.Write(WireTime); data.Write(actor.At.Cell);
            data.Write(actor.At.X); data.Write(actor.At.Y); data.Write(actor.At.Z);
            data.Write(((uint)heading << 24) | 0x007F7F7Fu); data.Write(4u);
            data.Write(stamp); data.Write((ushort)0); data.Write((ushort)0); data.Write((ushort)0);
        }));
        Broadcast(actor, message);
    }

    /// <summary>
    /// Moves a creature one step towards a place. Outdoors it may cross into other 20 m cells and other landblocks (the real
    /// game reports a player in the cell that contains it, so a chase or the walk home routinely crosses cell lines); indoors
    /// it only moves within its room.
    /// </summary>
    /// <param name="chasing">A chase: in a dungeon a creature follows a player only into rooms it can see from its own
    /// (its room's stab list). The walk home is not held to that, so a creature can always go back the way it came.</param>
    private bool MoveCreature(WorldActor actor, Placement target, float maximumStep, bool chasing = false)
    {
        if (chasing && actor.At.Cell != target.Cell && DungeonCells.SameDungeon(actor.At.Cell, target.Cell) &&
            !_world!.Population.Dungeons.Sees(actor.At.Cell, target.Cell)) return false;
        // Round walls, buildings, rocks and trees outdoors (CreaturePath, 0.4.51).
        if (CreaturePath.Step(_world!.Population.Surfaces, actor.At, target, maximumStep, ref actor.DetourSide) is not { } step)
            return false;
        var heading = step.Heading;
        actor.At = step.At;
        var half = heading * MathF.PI / 255;
        actor.Orientation = [MathF.Cos(half), 0, 0, -MathF.Sin(half)];
        BroadcastCreaturePosition(actor, heading);
        return true;
    }

    /// <summary>
    /// A death, whatever caused it: the death animation and state, the game's death notice and interface lock, and the
    /// loss of vitae (see <see cref="Vitae"/>; the maximum health and vigor stats the game shows drop with it).
    /// </summary>
    private void KillPlayer(Connection client, SavedCharacter character, string killer, bool vitae = true)
    {
        character.Health = 0;
        var protectedDeath = DropDeathEquipment(client, character);
        client.Effects.Clear();
        PlayerDied(client);
        client.Send(Script2002.Chat("You have died. Use Resurrect to return to your lifestone."));
        client.Send(new RawMessage(0x1006B, OrderingType.PRIVATE_ORDERED,
            Script2002.Build(data => { data.Write(0x117u); data.Write(1u); })));
        AnnounceDeath(client, $"You were defeated by {killer}.");
        if (!vitae || protectedDeath)
        {
            // Kingsland's rule: a death at another player's hands costs no vitae.
            if (!protectedDeath) client.Send(Script2002.Chat("A death at another player's hands costs no vitae.", 8));
            Script2002.SendVitals(client, character);
            _characters.Save();
            Log.Info($"{character.Name} was defeated by {killer} (no vitae lost).");
            return;
        }
        var before = character.VitaePenalty;
        character.VitaePenalty = Vitae.AfterDeath(before);
        character.VitaeProgress = 0;
        client.Send(Script2002.Chat(character.VitaePenalty > before
            ? $"You have lost {character.VitaePenalty - before} vitae. Your Vitae is at {Vitae.Percent(character.VitaePenalty)}."
            : $"Your Vitae is at {Vitae.Percent(character.VitaePenalty)}, as low as it goes.", 8));
        Script2002.SendVitals(client, character);
        _characters.Save();
        Log.Info($"{character.Name} was defeated by {killer}. Vitae {Vitae.Percent(character.VitaePenalty)}.");
    }

    /// <summary>A critical hit? (<c>@crit</c> can force the answer, with --dev, for testing.)</summary>
    private bool RollCritical(bool criticalSkill) =>
        _forcedCritical ?? CriticalHits.Roll(CriticalHits.ChanceFor(criticalSkill), Random.Shared);

    private bool? _forcedCritical;

    /// <summary>The nearest player this idle creature would start a fight with, if any.</summary>
    private SavedCharacter? FindPrey(WorldActor creature)
    {
        if (creature.Perception <= 0) return null;
        SavedCharacter? best = null; var bestDistance = float.PositiveInfinity;
        foreach (var client in _clients.Values)
        {
            if (!client.SceneReady || client.Playing is not { } player || Elapsed < client.ProtectedUntil) continue;
            var distance = WorldPopulation.Distance(Position(player), creature.At);
            if (distance >= bestDistance || !CreatureAggression.WouldAttack(creature, player, distance)) continue;
            // It notices only someone it can reach and see: not through a wall between the landscape and a room, not in a room
            // it cannot see from its own, and outdoors not through a building, wall or rock.
            if (!CreatureAggression.Reachable(creature.At.Cell, Position(player).Cell, _world!.Population.Dungeons.Sees) ||
                !_world.Population.Surfaces.OutdoorSight(creature.At, Position(player))) continue;
            best = player; bestDistance = distance;
        }
        return best;
    }

    private void TickGameplay(float elapsed)
    {
        if (_world is null) return;
        if (elapsed >= _nextQuestExpiry)
        {
            _nextQuestExpiry = elapsed + 5;
            foreach (var c in _clients.Values.Where(c => c.SceneReady && c.Playing is not null))
                ExpireQuests(c, c.Playing!, DateTimeOffset.UtcNow);
        }
        foreach (var client in _clients.Values.Where(c => c.Playing is not null && c.SceneReady))
        {
            // Inventory initialization and level rewards also replace the repository; restore live UI/recharge metadata.
            TickMusic(client);
            if (client.Playing!.SkillDisplayNeedsRefresh) SendSkills(client);
            if (elapsed >= client.NextScene) RefreshScene(client);
            if (client.Attacking && elapsed >= client.NextAttack) Attack(client);
            if (client.ExperienceAgainAt > 0 && elapsed >= client.ExperienceAgainAt)
            {
                client.ExperienceAgainAt = 0;
                Script2002.SendExperience(client, client.Playing!);
            }
        }
        var gone = new List<ulong>();
        // Death can add a recoverable corpse; enumerate this tick's creatures independently
        // of those population changes, so a lethal creature blow cannot terminate the world loop.
        foreach (var actor in _world.Population.Actors.Values.Where(a => a.IsCreature).ToArray())
        {
            if (actor.Health == 0)
            {
                if (elapsed >= actor.RespawnAt)
                {
                    // A world event's creature does not come back: its corpse goes, and so does it (after this loop).
                    if (actor.Temporary) { gone.Add(actor.Id); continue; }
                    // Its loot window and items go before the corpse itself (an open window on a destroyed corpse crashed the
                    // 2002 game; Connection.OpenLoot also closes any other window still open on it).
                    RemoveCorpseLoot(actor.Id);
                    foreach (var observer in _clients.Values.Where(c => c.Visible.Contains(actor.Id)))
                        observer.Send(DestroyObject(actor.Id));
                    actor.Health = actor.Maximum; actor.Attacker = 0; actor.At = actor.SpawnAt; actor.DamageBy.Clear();
                    actor.Fled = false; actor.FleeUntil = 0; actor.LostSince = 0; actor.LastSeenAt = null; actor.RecoverAt = 0;
                    actor.Mode = PeaceMode; actor.VisualStamp = 0; actor.PositionStamp = 0;
                    actor.Effects.Clear(); actor.StunnedUntil = 0;
                    actor.Instance++;
                    if (actor.Instance == 0) actor.Instance = 1;
                    foreach (var observer in _clients.Values.Where(c => c.Visible.Contains(actor.Id)))
                    {
                        observer.Send(actor.Create());
                        observer.Send(new RawMessage(0x1006A, OrderingType.VISUAL_ORDERED, Script2002.Build(data =>
                        { data.Write(actor.Id); data.Write(actor.Instance); data.Write((ushort)0); data.Write(0x102u); data.Write(actor.Health); })));
                    }
                }
                continue;
            }
            // A stunned creature neither moves nor attacks.
            if (elapsed < actor.StunnedUntil) continue;
            if (actor.Attacker == 0)
            {
                if (elapsed < actor.NextAttack) continue;
                if (elapsed >= actor.NextAggroCheck)
                {
                    actor.NextAggroCheck = elapsed + CreatureAggression.LookEvery;
                    if (FindPrey(actor) is { } prey)
                    {
                        // Hostile on sight, at any level: it turns on them, angry (Provoke).
                        Provoke(actor, prey.Id); actor.NextAttack = elapsed + 1;
                        Log.Trace($"{actor.Name} (level {actor.Level}) notices {prey.Name} and attacks.");
                        continue;
                    }
                }
                // Home may be in another cell than where the chase ended (outdoors, routinely).
                if (WorldPopulation.Distance(actor.At, actor.SpawnAt) > 0.5f &&
                    MoveCreature(actor, actor.SpawnAt, CreatureAggression.HomeStep)) actor.NextAttack = elapsed + 0.5f;
                if (CreatureAggression.AtHome(actor) && elapsed >= actor.RecoverAt &&
                    (actor.Health != actor.Maximum || actor.Effects.Count > 0 || actor.Mode != PeaceMode || actor.Fled))
                {
                    actor.Health = actor.Maximum; actor.Effects.Clear(); actor.StunnedUntil = 0; actor.DamageBy.Clear(); actor.Fled = false;
                    SendCreatureHealth(actor);
                    actor.Mode = PeaceMode;
                    Broadcast(actor, new RawMessage(0x10082, OrderingType.VISUAL_ORDERED, Script2002.Build(w =>
                    { w.Write(actor.Id); w.Write(actor.Instance); w.Write(++actor.VisualStamp); w.Write(actor.Mode); })));
                }
                continue;
            }
            if (elapsed < actor.NextAttack) continue;
            var target = _clients.Values.FirstOrDefault(c => c.Playing?.Id == actor.Attacker && c.SceneReady);
            if (target?.Playing is not { } character || character.Health == 0)
            { GiveUp(actor, elapsed); continue; }
            var at = Position(character);
            var distance = WorldPopulation.Distance(at, actor.At);
            // Its prey went where it cannot follow (a room it cannot see, the other side of the wall between the landscape and a
            // room), or led it further from home than it hunts anyone: the hunt is over.
            if (CreatureAggression.BeyondStalk(actor) || !CreatureAggression.Reachable(actor.At.Cell, at.Cell, _world.Population.Dungeons.Sees))
            { GiveUp(actor, elapsed); continue; }
            // Low on health it turns and flees, once a life; when the flight is over, it fights to the death an attacker who
            // kept after it, and retreats home from one who let it go (CreatureAggression).
            if (actor.FleeUntil > 0)
            {
                if (elapsed < actor.FleeUntil)
                {
                    if (MoveCreature(actor, CreatureAggression.AwayFrom(actor.At, at, 30f), CreatureAggression.FleeStep))
                    { actor.NextAttack = elapsed + 0.5f; continue; }
                    // Cornered: it can flee no further.
                }
                actor.FleeUntil = 0;
                if (distance > CreatureAggression.FleeFollow)
                {
                    // It retreats home, wounded: it recovers only once left alone there (RecoverSeconds).
                    target.Send(Script2002.Chat($"{actor.Name} retreats.", 2));
                    GiveUp(actor, elapsed); actor.RecoverAt = elapsed + CreatureAggression.RecoverSeconds; continue;
                }
                target.Send(Script2002.Chat($"{actor.Name} turns at bay!", 2));
            }
            else if (CreatureAggression.ShouldFlee(actor))
            {
                actor.Fled = true; actor.FleeUntil = elapsed + CreatureAggression.FleeSeconds;
                target.Send(Script2002.Chat($"{actor.Name} turns and flees!", 2));
                MoveCreature(actor, CreatureAggression.AwayFrom(actor.At, at, 30f), CreatureAggression.FleeStep);
                actor.NextAttack = elapsed + 0.5f;
                continue;
            }
            // It stalks its prey: in sight (within StalkSight; walls, buildings and rocks block it outdoors) it follows them; out
            // of sight it goes where it last saw them and gives up once it has lost them for LoseTrackSeconds.
            if (distance <= CreatureAggression.StalkSight && _world.Population.Surfaces.OutdoorSight(actor.At, at))
            { actor.LostSince = 0; actor.LastSeenAt = at; }
            else
            {
                if (actor.LostSince == 0) actor.LostSince = elapsed;
                if (elapsed - actor.LostSince >= CreatureAggression.LoseTrackSeconds) { GiveUp(actor, elapsed); continue; }
                if (actor.LastSeenAt is { } last && WorldPopulation.Distance(actor.At, last) > 1f)
                    MoveCreature(actor, last, CreatureAggression.ChaseStep, chasing: true);
                actor.NextAttack = elapsed + 0.5f;
                continue;
            }
            // No blows while the player is arriving (a login, a recall, a portal: the scene is drawn, then a short grace). The
            // creature holds its blow but stays in the fight, so it does not go home and heal; a player who attacks gives
            // the grace up at once (Attack).
            if (elapsed < target.ProtectedUntil) { actor.NextAttack = elapsed + 1; continue; }
            // A caster (CreatureRoles) keeps its distance and attacks from up to its range; others come to arm's length.
            var role = CreatureRoles.Of(actor);
            var reach = role?.Range ?? CreatureRoles.MeleeReach;
            if (distance > reach)
            {
                // Out of reach: it closes in at its stride (CreatureAggression.ChaseStep), round what stands in its way; with
                // nowhere to step (cornered, or a room of its dungeon it cannot see) it gives up.
                if (!MoveCreature(actor, at, Math.Min(CreatureAggression.ChaseStep, distance - (reach - 0.5f)), chasing: true))
                { GiveUp(actor, elapsed); continue; }
                actor.NextAttack = elapsed + 0.5f;
                continue;
            }
            actor.NextAttack = elapsed + 2;
            var lands = CombatRules.CreatureHits(actor, character);
            // A melee blow that would land can be blocked with a shield or parried (and countered) with a melee weapon
            // (CombatDefence.cs); spells cannot. Decided before the blow is shown, so the game is told how it ended.
            var defence = lands && role is null ? RollDefence(character) : Defence.None;
            var critical = lands && defence == Defence.None && RollCritical(false);
            var result = !lands ? MissResult : defence != Defence.None ? EvadeResult : critical ? CriticalResult : HitResult;
            // A melee creature swings, a caster casts: with the result, the game draws the flinch, the evade of a missed, blocked or
            // parried blow, or the spell's effects (CreatureSwing, CreatureCast).
            if (role is null) CreatureSwing(actor, character.Id, result);
            else CreatureCast(actor, character.Id, role.SkillId, result);
            if (!lands)
            {
                target.Send(Script2002.Chat(role is null ? $"{actor.Name} misses you." : $"{actor.Name}{role.Miss}.", 2));
                continue;
            }
            if (Defended(target, character, actor, defence) is { } defended)
            {
                target.Send(Script2002.Chat(defended, 2));
                if (actor.Health == 0) actor.Attacker = 0;
                continue;
            }
            var balanced = EffectDamage(actor.Effects, BalancedCreatureDamage(actor.Damage));
            var full = critical ? CriticalHits.Damage(balanced) : balanced;
            // Kingsland's armour rule: what the character wears on the body takes part of the blow (a role's share of it).
            var armour = role is null ? ArmourOf(character) : (int)Math.Round(ArmourOf(character) * role.Armour);
            var blow = ArmourRule.Reduce(full, armour);
            ShowPlayerDamage(target, actor.Id, -(int)Math.Min(character.Health, blow));
            character.Health -= Math.Min(character.Health, blow);
            var hit = role is null
                ? (critical ? $"{actor.Name} critically hits you for {blow} damage!" : $"{actor.Name} hits you for {blow} damage.")
                : $"{actor.Name} {role.Hit}{(critical ? ", critically," : "")} for {blow} damage{(critical ? "!" : ".")}";
            target.Send(Script2002.Chat(hit + (blow < full ? $" Your armour took {full - blow}." : ""), 2));
            Script2002.SendVitals(target, character);
            _positionsChanged = true;
            if (character.Health == 0)
            {
                actor.Attacker = 0;
                KillPlayer(target, character, actor.Name);
            }
        }
        foreach (var id in gone) RemoveEventCreature(id);
        TickEmptyCorpses(elapsed);
        TickEffects(elapsed);
        RefreshFellowships(elapsed);
        TickDuels();
        TickEscorts(elapsed);
        TickTerritories(elapsed);
        TickWorldEvents(elapsed);
        TickLiveWorld(elapsed);
        if (elapsed >= _nextRegeneration)
        {
            _nextRegeneration = elapsed + 2;
            foreach (var client in _clients.Values.Where(c => c.SceneReady && c.Playing is { Health: > 0 }))
            {
                var character = client.Playing!;
                var inCombat = client.Attacking || _world.Population.Actors.Values.Any(a => a.IsCreature && a.Health > 0 && a.Attacker == character.Id);
                var health = character.Health; var vigor = character.Vigor;
                character.Vigor = Math.Min(character.VigorCap, character.Vigor + (uint)SkillEffect.Modify(character.Effects, inCombat ? 0x3010Cu : 0x30107u, 5));
                if (!inCombat) character.Health = Math.Min(character.HealthCap, character.Health + (uint)SkillEffect.Modify(character.Effects, 0x30106, 2));
                TickMeal(client, character, inCombat);
                if (health != character.Health || vigor != character.Vigor) { Script2002.SendVitals(client, character); _positionsChanged = true; }
            }
        }
    }
}
