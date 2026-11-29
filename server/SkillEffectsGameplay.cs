// SPDX-License-Identifier: AGPL-3.0-only
namespace MODAC2.Server;

/// <summary>An effect at work on a creature or a player: a change of a vital every tick until it ends.</summary>
internal sealed class ActiveEffect
{
    public required SkillEffect Effect { get; init; }
    public required string Source { get; init; }
    public required int Change { get; init; }
    public required ulong Caster { get; init; }
    public required float EndsAt { get; init; }
    public float NextTick { get; set; }
}

/// <summary>
/// What skills do besides their hit, from the installed 2002 data (see <see cref="SkillEffect"/>): instant heals and damage,
/// damage and healing over time, and stuns. A damaging skill applies its target effects when it hits; a skill that does no
/// weapon damage (ActiveSkill flag 0x200) applies them on its own: a harmful one to the creature it is aimed at, a beneficial
/// one to the player it is aimed at, or the user. Effects on creatures end when they die; on players, at death or logout.
/// </summary>
internal sealed partial class GameServer
{
    private const uint NonDamagingSkill = 0x200, HarmfulSkill = 0x400, SelfTargetedSkill = 0x2000;

    private IEnumerable<SkillEffect> EffectsOf(IEnumerable<uint> records) =>
        records.Select(r => _world!.Population.Effects.GetValueOrDefault(r)).OfType<SkillEffect>();

    private static uint RankOf(SavedCharacter character, SkillDefinition skill) => Math.Max(1, character.Skills.GetValueOrDefault(skill.Id));

    /// <summary>A skill that does no weapon damage: its effects on their own. False (nothing spent) when there is nothing it can do.</summary>
    private bool UseEffectSkill(Connection client, SavedCharacter character, SkillDefinition skill, ulong target)
    {
        var effects = EffectsOf(skill.TargetEffects).ToList();
        if ((skill.ActiveFlags & HarmfulSkill) != 0)
        {
            if (effects.Count == 0) { client.Send(Script2002.Chat($"{skill.Name} has no effect this server can apply yet.")); return false; }
            if (_world is null || !_world.Population.Actors.TryGetValue(target, out var actor) || !actor.IsCreature || actor.Health == 0 ||
                !client.Visible.Contains(actor.Id))
            { client.Send(Script2002.Chat($"Select a living enemy for {skill.Name}.")); return false; }
            if (WorldPopulation.Distance(Position(character), actor.At) > Math.Max(3f, skill.Range))
            { client.Send(Script2002.Chat("Your target is out of range.")); return false; }
            BroadcastPlayer(client, AttackStory(character, ++client.BehaviorStamp, skill.Behavior != 0 ? skill.Behavior : BasicBehavior(WeaponMode(character)), actor.Id, skill.Id));
            ApplyToCreature(client, character, skill, actor);
            return true;
        }
        // Beneficial: the player it is aimed at (in view and in range), else the user.
        var who = client;
        if ((skill.ActiveFlags & SelfTargetedSkill) == 0 && target != character.Id &&
            _clients.Values.FirstOrDefault(c => c.Playing?.Id == target && c.SceneReady) is { Playing: { } other } friend &&
            client.Visible.Contains(other.Id) && WorldPopulation.Distance(Position(character), Position(other)) <= Math.Max(3f, skill.Range))
            who = friend;
        var applied = ApplyToPlayer(client, character, skill, effects, who) + ApplyToPlayer(client, character, skill, EffectsOf(skill.UserEffects), client);
        if (applied == 0) { client.Send(Script2002.Chat($"{skill.Name} has no effect this server can apply yet.")); return false; }
        BroadcastPlayer(client, Behavior(character.Id, character.Instance, ++client.BehaviorStamp, skill.Behavior != 0 ? skill.Behavior : 0x41000022));
        return true;
    }

    /// <summary>A skill's target effects on a creature it hit or was aimed at. Returns how many took hold.</summary>
    private int ApplyToCreature(Connection client, SavedCharacter character, SkillDefinition skill, WorldActor actor)
    {
        var rank = RankOf(character, skill);
        var applied = 0;
        foreach (var effect in EffectsOf(skill.TargetEffects).Where(e => e.Harmful))
        {
            if (actor.Health == 0) break;
            switch (effect.Kind)
            {
                case EffectKind.InstantVital when effect.Vital == 1 && effect.At(rank) < 0:
                    HurtCreature(client, character, actor, (uint)Math.Max(1, -Balanced(skill, effect.ChangeAt(rank))), skill.Name);
                    applied++;
                    break;
                case EffectKind.VitalOverTime when effect.Vital == 1 && effect.At(rank) < 0:
                    var hurt = Math.Min(-1, Balanced(skill, effect.ChangeAt(rank))); // the live world's balancing of this skill
                    actor.Effects.RemoveAll(e => e.Effect.Record == effect.Record);
                    actor.Effects.Add(new ActiveEffect { Effect = effect, Source = skill.Name, Change = hurt, Caster = character.Id,
                        EndsAt = Elapsed + effect.Duration, NextTick = Elapsed + effect.Tick });
                    client.Send(Script2002.Chat($"Your {skill.Name} will hurt {actor.Name} for {-hurt} every {effect.Tick:0} seconds for {effect.Duration:0} seconds.", 2));
                    applied++;
                    break;
                case EffectKind.Stun:
                    actor.StunnedUntil = Math.Max(actor.StunnedUntil, Elapsed + effect.Duration);
                    actor.NextAttack = Math.Max(actor.NextAttack, actor.StunnedUntil);
                    client.Send(Script2002.Chat($"{actor.Name} is stunned for {effect.Duration:0} seconds.", 2));
                    applied++;
                    break;
            }
        }
        if (applied > 0 && actor.Health > 0 && actor.Attacker == 0) actor.Attacker = character.Id;
        return applied;
    }

    /// <summary>Beneficial effects on a player (the user or another). Returns how many took hold.</summary>
    private int ApplyToPlayer(Connection caster, SavedCharacter character, SkillDefinition skill, IEnumerable<SkillEffect> effects, Connection target)
    {
        if (target.Playing is not { Health: > 0 } who) return 0;
        var rank = RankOf(character, skill);
        var applied = 0;
        foreach (var effect in effects.Where(e => !e.Harmful))
        {
            switch (effect.Kind)
            {
                case EffectKind.InstantVital when effect.At(rank) > 0:
                    var gained = Restore(who, effect.Vital, (uint)Math.Max(1, Balanced(skill, effect.ChangeAt(rank))));
                    var what = effect.Vital == 1 ? "health" : "vigor";
                    if (target == caster) caster.Send(Script2002.Chat($"{skill.Name} restores {gained} {what}.", 8));
                    else
                    {
                        caster.Send(Script2002.Chat($"Your {skill.Name} restores {gained} {what} to {who.Name}.", 8));
                        target.Send(Script2002.Chat($"{character.Name}'s {skill.Name} restores {gained} {what}.", 8));
                    }
                    applied++;
                    break;
                case EffectKind.VitalOverTime when effect.At(rank) > 0:
                    var restore = Math.Max(1, Balanced(skill, effect.ChangeAt(rank)));
                    target.Effects.RemoveAll(e => e.Effect.Record == effect.Record);
                    target.Effects.Add(new ActiveEffect { Effect = effect, Source = skill.Name, Change = restore, Caster = character.Id,
                        EndsAt = Elapsed + effect.Duration, NextTick = Elapsed + effect.Tick });
                    target.Send(Script2002.Chat($"{skill.Name} will restore {restore} {(effect.Vital == 1 ? "health" : "vigor")} every {effect.Tick:0} seconds for {effect.Duration:0} seconds.", 8));
                    applied++;
                    break;
            }
        }
        if (applied > 0) { Script2002.SendVitals(target, who); _characters.Save(); }
        return applied;
    }

    private static uint Restore(SavedCharacter who, uint vital, uint amount)
    {
        if (vital == 1) { var gained = Math.Min(amount, who.HealthCap - Math.Min(who.Health, who.HealthCap)); who.Health += gained; return gained; }
        var more = Math.Min(amount, who.VigorCap - Math.Min(who.Vigor, who.VigorCap)); who.Vigor += more; return more;
    }

    /// <summary>Damage from an effect (not a weapon hit): health, the health bar for everyone who sees it, and a death.</summary>
    private void HurtCreature(Connection? client, SavedCharacter? character, WorldActor actor, uint amount, string source)
    {
        var damage = Math.Min(actor.Health, Math.Max(1, amount));
        actor.Health -= damage;
        SendCreatureHealth(actor);
        client?.Send(Script2002.Chat($"Your {source} hurts {actor.Name} for {damage} damage.", 2));
        if (actor.Health > 0) return;
        if (client is not null && character is not null) DefeatCreature(client, character, actor);
        else CreatureDies(actor);
    }

    /// <summary>Every tick: effects over time on creatures and players.</summary>
    private void TickEffects(float elapsed)
    {
        if (_world is null) return;
        foreach (var actor in _world.Population.Actors.Values.Where(a => a.IsCreature && a.Effects.Count > 0).ToList())
        {
            if (actor.Health == 0) { actor.Effects.Clear(); continue; }
            foreach (var effect in actor.Effects.ToList())
            {
                while (actor.Health > 0 && elapsed >= effect.NextTick && effect.NextTick <= effect.EndsAt)
                {
                    effect.NextTick += effect.Effect.Tick;
                    var caster = _clients.Values.FirstOrDefault(c => c.Playing?.Id == effect.Caster && c.SceneReady);
                    HurtCreature(caster, caster?.Playing, actor, (uint)-effect.Change, effect.Source);
                }
                if (elapsed >= effect.EndsAt || actor.Health == 0) actor.Effects.Remove(effect);
            }
        }
        foreach (var client in _clients.Values.Where(c => c.Effects.Count > 0))
        {
            if (client.Playing is not { Health: > 0 } who) { client.Effects.Clear(); continue; }
            var changed = false;
            foreach (var effect in client.Effects.ToList())
            {
                while (elapsed >= effect.NextTick && effect.NextTick <= effect.EndsAt)
                {
                    effect.NextTick += effect.Effect.Tick;
                    if (Restore(who, effect.Effect.Vital, (uint)effect.Change) > 0) changed = true;
                }
                if (elapsed >= effect.EndsAt) client.Effects.Remove(effect);
            }
            if (changed) Script2002.SendVitals(client, who);
        }
    }
}
