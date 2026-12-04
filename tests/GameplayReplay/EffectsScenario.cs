using System.Text.Json;
using System.Text.RegularExpressions;
using AC2RE.Definitions;
using MODAC2.Server;

namespace GameplayReplay;

/// <summary>
/// What skills do besides their hit, from the installed 2002 data (0.4.23): Ease Suffering (0x55 in 2002) heals by its own
/// record's amount at the skill's rank; Flame Bolt hits and then burns the creature by its record's amount every few seconds.
/// The expected numbers are read from the installed records with the server's own readers.
/// </summary>
internal static class EffectsScenario
{
    private const uint FlameBolt = 0x59, EaseSuffering = 0x55, Main = 0x40;

    private static List<(ulong Id, string Name, uint Mask, uint Equipped, uint Entity)> ReadItems(string dataPath, string character)
    {
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(dataPath));
                var c = doc.RootElement.EnumerateArray().FirstOrDefault(x => x.GetProperty("Name").GetString() == character);
                if (c.ValueKind != JsonValueKind.Object) return [];
                return c.GetProperty("Items").EnumerateArray().Select(i => (i.GetProperty("Id").GetUInt64(), i.GetProperty("Name").GetString()!,
                    i.GetProperty("Mask").GetUInt32(), i.GetProperty("Equipped").GetUInt32(), i.GetProperty("Entity").GetUInt32())).ToList();
            }
            catch (IOException) when (attempt < 10) { Thread.Sleep(100); }
        }
    }

    public static int Run(int port, string worldPath, string dataPath, string gameDirectory)
    {
        var failures = 0;
        void Check(bool ok, string what) { Console.WriteLine($"{(ok ? "PASS" : "FAIL")}  {what}"); if (!ok) failures++; }

        // ---- the numbers, from the installed records ----------------------------------------------------------------
        using var portal = new DatReader(Path.Combine(gameDirectory, "portal.dat"));
        using var world = JsonDocument.Parse(File.ReadAllBytes(worldPath));
        uint RecordOf(uint skill) => world.RootElement.GetProperty("skills").EnumerateArray()
            .Where(r => Convert.ToUInt32(r.GetProperty("id").ToString().Replace("0x", ""), 16) == skill)
            .Select(r => Convert.ToUInt32(r.GetProperty("record").ToString().Replace("0x", ""), 16)).First();
        List<SkillEffect> EffectsOf(uint skill)
        {
            var def = SkillDefinition.Read(portal.readFileBytes(new DataId(RecordOf(skill))), skill, _ => "")!;
            return def.TargetEffects.Select(r => (r, MODAC2.Server.WState.Read(portal.readFileBytes(new DataId(r)))))
                .Select(p => p.Item2 is { Count: > 0 } m ? SkillEffect.Read(p.r, m) : null).OfType<SkillEffect>().ToList();
        }
        var heal = EffectsOf(EaseSuffering).FirstOrDefault(e => e.Kind == EffectKind.InstantVital && e.Vital == 1);
        var burn = EffectsOf(FlameBolt).FirstOrDefault(e => e.Kind == EffectKind.VitalOverTime && e.Vital == 1);
        Check(heal is not null && heal.ChangeAt(1) == 25 && burn is not null && burn.ChangeAt(1) == -1 && burn.Tick == 3 && burn.Duration == 30,
            $"the installed records: Ease Suffering heals {heal?.ChangeAt(1)} at rank 1 ({heal?.ChangeAt(50)} at 50); Flame Bolt burns for " +
            $"{-burn?.ChangeAt(1)} every {burn?.Tick} s for {burn?.Duration} s ({-burn?.ChangeAt(50)} at rank 50)");
        // Harmful curses, damage modifiers and creature armor vulnerabilities (1.0.00).
        var dmgEff = new SkillEffect(0x7000088C, EffectKind.Modifier, 0, true, 60, 0, 1, -0.10f, 10, -0.25f, 0x1F) { Stats = [0x301F5] };
        var vulnEff = new SkillEffect(0x7000079A, EffectKind.Modifier, 0, true, 30, 0, 1, -15f, 50, -150f, 0x16) { Stats = [0x40125] };
        Check(Math.Abs(SkillEffect.DamageFactor([new ActiveEffect { Effect = dmgEff, Source = "Curse", Change = 0, Magnitude = -0.25f, Caster = 1, EndsAt = 60 }]) - 0.75) < 1e-6 &&
              Math.Abs(SkillEffect.DamageFactor([new ActiveEffect { Effect = dmgEff, Source = "Buff", Change = 0, Magnitude = 0.30f, Caster = 1, EndsAt = 60 }]) - 1.30) < 1e-6 &&
              Math.Abs(SkillEffect.VulnerabilityFactor([new ActiveEffect { Effect = vulnEff, Source = "Breach", Change = 0, Magnitude = -50f, Caster = 1, EndsAt = 30 }]) - 2.0) < 1e-6,
            "Combat_DamageMod (0x301F5) curses/buffs scale damage relative to 1.0 and NaturalArmor (0x40125) curses increase creature vulnerability");
        float ScaleOf(uint record, float rank, uint stat)
        {
            var members = MODAC2.Server.WState.Read(portal.readFileBytes(new DataId(record)));
            var effect = members is null ? null : SkillEffect.Read(record, members);
            return effect is null ? -1 : SkillEffect.MovementScale(
                [new ActiveEffect { Effect = effect, Source = "Installed data", Change = 0, Caster = 1, Rank = rank, EndsAt = effect.Duration }], stat);
        }
        Check(Math.Abs(ScaleOf(0x700007CB, 50, SkillEffect.Velocity) - 1.4f) < .001f &&
              Math.Abs(ScaleOf(0x700007CB, 50, SkillEffect.Acceleration) - 1.1f) < .001f,
            "Sprint reads separate 1.4 velocity and 1.1 acceleration scales at rank 50");
        Check(Math.Abs(ScaleOf(0x700007E9, 1, SkillEffect.Velocity) - .9f) < .001f &&
              Math.Abs(ScaleOf(0x700007E9, 50, SkillEffect.Velocity) - .6f) < .001f &&
              Math.Abs(ScaleOf(0x700007E9, 50, SkillEffect.Acceleration) - .9f) < .001f,
            "Hamstring slows velocity more at higher ranks and reads acceleration separately");
        Check(ScaleOf(0x70000791, 10, SkillEffect.Velocity) == 0 && ScaleOf(0x70000791, 10, SkillEffect.Acceleration) == 0 &&
              ScaleOf(0x700008AB, 10, SkillEffect.CombatAnimation) == 0,
            "Tangle Foot roots a target and Ringing Ears carries its distinct stun scale");
        if (heal is null || burn is null) return failures + 1;

        using var client = new ReplayClient(port);
        var error = client.Connect();
        Check(error is null, "login and the character list" + (error is null ? "" : $": {error}"));
        if (error is not null) return failures + 1;
        var id = client.CreateCharacter("Mender");
        Check(id.id != 0 && client.EnterWorld(id), "a new character enters the world");
        if (id.id == 0) return failures + 1;
        client.SceneRenderingComplete(); client.Collect(1.5);
        void Say(string text) => client.Script(Wire.SayRequest, Wire.Text(text));
        List<string> Chats() => Wire.Chats(client.Inbox).ToList();
        uint Health(IEnumerable<byte[]> m) => Wire.VitalValues(m).Where(v => v.Key == 0x102).Select(v => v.Value).DefaultIfEmpty(0u).Last();

        client.Drain(); Say($"@xp {PlayerProgression.ForNumber(5).Experience}");
        client.WaitFor(() => Chats().Any(t => t.StartsWith("You reached level 5")), 3);
        // Trainers' advice (@trainable): what can be trained now, with the skills window's own rules.
        client.Drain(); Say("@trainable");
        var listed = client.WaitFor(() => Chats().Any(t => t.StartsWith("You can train now")), 3);
        var trainable = Chats().FirstOrDefault(t => t.StartsWith("You can train")) ?? "";
        Check(listed, $"@trainable lists the skills the character can train now ({trainable[..Math.Min(90, trainable.Length)]}…)");
        client.Drain(); Say("@trainable flame");
        Check(client.WaitFor(() => Chats().Any(t => t.StartsWith("You can train now") && t.Contains("Flame Bolt (")), 3),
            $"@trainable WORD searches them: Flame Bolt with its cost ({Chats().FirstOrDefault(t => t.StartsWith("You can train"))})");
        foreach (var (skill, name) in new[] { (FlameBolt, "Flame Bolt"), (EaseSuffering, "Ease Suffering") })
        {
            client.Drain(); client.Script(Wire.TrainRequest, Wire.Integer(skill));
            Check(client.WaitFor(() => Chats().Contains($"You have trained {name}."), 3), $"{name} (0x{skill:X}) is trained from the skills window");
        }

        // ---- a heal, by the record's amount --------------------------------------------------------------------------
        // On Kingsland's curve at level 5 (0.4.59): the game's 60 is a few points of its 25, and the heal's own amount scales alike.
        client.Drain(); Say($"@hurt {KingslandScale.Health(60, 5)}");
        client.WaitFor(() => Chats().Any(t => t.StartsWith("You lose health")), 3); client.Collect(0.3);
        var hurt = Health(client.Transcript);
        var restored = KingslandScale.Health((uint)heal.ChangeAt(1), 5);
        client.Drain(); client.Script(Wire.UseSkillRequest, Wire.UseSkill(1, EaseSuffering, id.id));
        Check(client.WaitFor(() => Chats().Contains($"Ease Suffering restores {restored} health."), 3) &&
              client.WaitFor(() => Health(client.Inbox) >= hurt + restored, 2),
            $"used from the quickslot bar, Ease Suffering heals its record's {heal.ChangeAt(1)} at rank 1: {restored} at level 5 ({hurt} -> {Health(client.Inbox)})");

        // ---- weapons by species, from the items' own text -------------------------------------------------------------
        client.Drain(); Say("@item 0x47000807"); // the Lugians' Chuck: "Missile weapon usable by Lugians."
        client.WaitFor(() => Chats().Any(t => t.EndsWith("is put in your backpack (development aid).")), 3); client.Collect(0.3);
        var chuck = ReadItems(dataPath, "Mender").LastOrDefault(i => i.Entity == 0x47000807);
        Check(chuck.Id != 0, "the Lugians' Chuck is put in the pack");
        if (chuck.Id != 0)
        {
            client.Drain(); client.Script(Wire.ExamineRequestFunction, Wire.ExamineRequest(chuck.Id));
            client.WaitFor(() => Wire.ExamineProfiles(client.Inbox).Any(), 3);
            var about = Wire.ExamineProfiles(client.Inbox).FirstOrDefault();
            Check(about.WellFormed && about.Texts.Contains("Usable by Lugians."), $"examining it says, from its own description, who can use it ({string.Join(" | ", about.Texts ?? [])})");
            var pack = ReadItems(dataPath, "Mender").Where(i => i.Equipped == 0).ToList();
            client.Drain();
            client.Script(Wire.EquipRequest, Wire.EquipmentRequest(true, id.id, chuck.Id, (chuck.Mask & Main) != 0 ? Main : 0x80, (uint)pack.FindIndex(i => i.Id == chuck.Id)));
            Check(client.WaitFor(() => Chats().Any(t => t.EndsWith("is usable only by Lugians.")), 3), "a Human cannot equip it: it is usable only by Lugians");
        }

        // ---- armour, by Kingsland's rule (content/combat.json) ----------------------------------------------------------
        client.Drain(); Say("@item 0x47000FDC"); // Leather Boots: the word "leather" gives 5
        client.WaitFor(() => Chats().Any(t => t.EndsWith("is put in your backpack (development aid).")), 3); client.Collect(0.3);
        var boots = ReadItems(dataPath, "Mender").LastOrDefault(i => i.Entity == 0x47000FDC);
        if (boots.Id != 0)
        {
            var pack = ReadItems(dataPath, "Mender").Where(i => i.Equipped == 0).ToList();
            client.Drain();
            client.Script(Wire.EquipRequest, Wire.EquipmentRequest(true, id.id, boots.Id, 0x10, (uint)pack.FindIndex(i => i.Id == boots.Id)));
            client.WaitFor(() => Chats().Any(t => t.StartsWith("Equipped ")), 3); client.Collect(0.3);
        }
        client.Drain(); client.Script(Wire.ExamineRequestFunction, Wire.ExamineRequest(id.id));
        client.WaitFor(() => Wire.ExamineProfiles(client.Inbox).Any(), 3);
        var self = Wire.ExamineProfiles(client.Inbox).FirstOrDefault();
        Check(boots.Id != 0 && self.WellFormed && self.Texts.Contains("Armour 5: creatures' blows do 95% of their damage."),
            $"wearing Leather Boots gives armour 5, and examining yourself says what it does ({string.Join(" | ", (self.Texts ?? []).TakeLast(2))})");
        // A shield in the off hand adds its own armour (the Buckler: 4), then comes off again so the staff can be held. A shield goes
        // with a one-handed weapon in the main hand (0.4.66, your "the shield must be on one hand and the weapon on the other"): a
        // dagger first, put back in the pack afterwards.
        client.Drain(); Say("@item dagger main");
        client.WaitFor(() => Chats().Any(t => t.EndsWith("is put in your backpack (development aid).")), 3); client.Collect(0.5);
        client.Drain(); Say("@wield dagger main");
        client.WaitFor(() => Chats().Any(t => t.StartsWith("Equipped ")), 3); client.Collect(0.3);
        client.Drain(); Say("@item 0x47000FEF");
        client.WaitFor(() => Chats().Any(t => t.EndsWith("is put in your backpack (development aid).")), 3); client.Collect(0.3);
        var buckler = ReadItems(dataPath, "Mender").LastOrDefault(i => i.Entity == 0x47000FEF);
        if (buckler.Id != 0)
        {
            var pack = ReadItems(dataPath, "Mender").Where(i => i.Equipped == 0).ToList();
            client.Drain();
            client.Script(Wire.EquipRequest, Wire.EquipmentRequest(true, id.id, buckler.Id, 0x80, (uint)pack.FindIndex(i => i.Id == buckler.Id)));
            client.WaitFor(() => Chats().Any(t => t.StartsWith("Equipped ") || t.Contains("cannot")), 3); client.Collect(0.3);
            client.Drain(); client.Script(Wire.ExamineRequestFunction, Wire.ExamineRequest(id.id));
            client.WaitFor(() => Wire.ExamineProfiles(client.Inbox).Any(), 3);
            var shielded = Wire.ExamineProfiles(client.Inbox).FirstOrDefault();
            Check(shielded.WellFormed && shielded.Texts.Contains("Armour 9: creatures' blows do 92% of their damage."),
                $"a Buckler carried in the off hand adds 4 ({string.Join(" | ", (shielded.Texts ?? []).TakeLast(1))})");
            client.Drain();
            client.Script(Wire.UnequipRequest, Wire.EquipmentRequest(false, id.id, buckler.Id, 0x80, (uint)ReadItems(dataPath, "Mender").Count(i => i.Equipped == 0)));
            client.WaitFor(() => Chats().Any(t => t.StartsWith("Unequipped ") || t.StartsWith("Took off ") || t.Contains("pack")), 3); client.Collect(0.5);
        }
        else Check(false, "the Buckler is put in the pack");
        client.Drain(); Say("@unwield main"); // the dagger back in the pack: the staff takes both hands
        client.WaitFor(() => Chats().Any(t => t.StartsWith("Unequipped ") || t.StartsWith("Took off ") || t.Contains("pack") || t.Contains("holds nothing")), 3); client.Collect(0.5);

        // ---- a hit, then the burn --------------------------------------------------------------------------------------
        var items = ReadItems(dataPath, "Mender");
        var staff = items.FirstOrDefault(i => i.Equipped == 0 && (i.Mask & Main) != 0 && (i.Mask & 0x80) == 0);
        Check(staff.Id != 0, $"the character has a magic staff in the pack ({staff.Name})");
        if (staff.Id != 0)
        {
            var bag = items.Where(i => i.Equipped == 0).ToList();
            client.Drain();
            client.Script(Wire.EquipRequest, Wire.EquipmentRequest(true, id.id, staff.Id, Main, (uint)bag.FindIndex(i => i.Id == staff.Id)));
            Check(client.WaitFor(() => Chats().Contains($"Equipped {staff.Name}."), 3), $"{staff.Name} goes to the main hand");
        }
        // A creature with enough health to outlast the bolt's hit (21 at level 5, rank 1): beside an easy one (@hunt), in view.
        client.Drain(); Say("@hunt");
        client.WaitFor(() => Chats().Any(t => t.StartsWith("Hunting grounds:")), 4); client.Collect(1.5);
        var here = Wire.PositionsOf(client.Transcript, id.id).LastOrDefault();
        var candidates = client.Transcript.Where(m => m.Length > 80 && BitConverter.ToUInt32(m, 0) == Wire.CreateObject && BitConverter.ToUInt64(m, 4) >> 48 == 0x8140)
            .Select(Wire.Description).OfType<Wire.Described>().Select(d => (Id: d.Id, Cell: d.Cell, X: d.X, Y: d.Y, Z: d.Z))
            .DistinctBy(c => c.Id)
            .OrderBy(c => c.Cell >> 16 == here.Cell >> 16 ? MathF.Sqrt((c.X - here.X) * (c.X - here.X) + (c.Y - here.Y) * (c.Y - here.Y)) : float.MaxValue).ToList();
        (ulong Id, uint Cell, float X, float Y, float Z)? target = null;
        foreach (var c in candidates.Take(12))
        {
            client.Drain(); client.Script(Wire.SelectRequest, Wire.Identity(c.Id));
            if (client.WaitFor(() => Wire.Selections(client.Inbox).Any(s => s.Id == c.Id), 1) &&
                Wire.Selections(client.Inbox).First(s => s.Id == c.Id) is { Maximum: >= 3 } s && s.Health == s.Maximum) { target = c; break; }
        }
        Check(target is not null, "a creature with enough health to outlast a hit stands near the hunting grounds");
        if (target is { } t)
        {
            client.SendPosition(t.Cell, t.X + 2f, t.Y, t.Z);
            client.Collect(0.5);
            var hit = false;
            for (var attempt = 0; attempt < 8 && !hit; attempt++)
            {
                client.Drain(); client.Script(Wire.UseSkillRequest, Wire.UseSkill((uint)(10 + attempt), FlameBolt, t.Id));
                client.WaitFor(() => Chats().Any(x => x.StartsWith("You hit ") || x.StartsWith("Critical hit!") || x.StartsWith("Your attack misses")), 3);
                hit = Chats().Any(x => x.StartsWith("You hit ") || x.StartsWith("Critical hit!"));
                if (!hit) client.Collect(1.0);
            }
            Check(hit, "Flame Bolt hits the creature");
            // The burn's record amount on Kingsland's curve at the caster's level 5, in whole points (0.4.60, KingslandScale).
            var burnt = Regex.Escape(KingslandScale.Shown(KingslandScale.Damage(-burn.ChangeAt(1), 5)));
            Check(client.WaitFor(() => Chats().Any(x => Regex.IsMatch(x, $@"^Your Flame Bolt will hurt .+ for {burnt} every {burn.Tick:0} seconds for {burn.Duration:0} seconds\.$")), 2),
                $"and sets it burning, by its record's amount ({-burn.ChangeAt(1)}: {burnt} at level 5), tick and duration");
            var before = Wire.PositionsOf(client.Transcript, t.Id).Count();
            client.Drain();
            var ticked = client.WaitFor(() => Chats().Any(x => Regex.IsMatch(x, $@"^Your Flame Bolt hurts .+ for {burnt} damage\.$")), burn.Tick + 1.5);
            Check(ticked, $"about {burn.Tick:0} s later the burn hurts it for {burnt}, with no other attack");
            client.Drain();
            Check(client.WaitFor(() => Chats().Any(x => Regex.IsMatch(x, $@"^Your Flame Bolt hurts .+ for {burnt} damage\.$")), burn.Tick + 1.5),
                "and again a tick later");
            // The creature fights back; the boots take part of each blow, told in whole points.
            Check(client.WaitFor(() => Wire.Chats(client.Transcript).Any(x => Regex.IsMatch(x, @"hits you for [\d,]+ damage[.!] Your armour took [\d,]+\.$")), 12),
                "the creature's blows are lessened by the armour: \"… hits you for N damage. Your armour took M.\"");
        }

        client.Drain();
        client.LeaveWorld();
        Check(client.WaitFor(() => client.Has(0x10027), 3), "leaving the world is confirmed");
        client.Collect(0.5); client.Drain();
        client.DeleteCharacter(id);
        Check(client.WaitFor(() => client.Has((uint)MessageOpcode.Login__CharacterSet), 3), "the character is deleted");
        ScriptLibrary.Audit(client.Transcript, gameDirectory, Check);
        client.Drain();
        var sprinter = client.CreateCharacter("Sprinter");
        if (sprinter.id != 0 && client.EnterWorld(sprinter))
        {
            client.SceneRenderingComplete(); client.Collect(1.5);
            Say($"@xp {PlayerProgression.ForNumber(25).Experience}");
            client.WaitFor(() => Chats().Any(t => t.StartsWith("You reached level 25")), 6);
            var trained = true;
            foreach (var skill in new[] { 0x84u, 0x8Eu })
            {
                client.Drain(); client.Script(Wire.TrainRequest, Wire.Integer(skill));
                trained &= client.WaitFor(() => Chats().Any(t => t.StartsWith("You have trained")), 4);
            }
            Check(trained, $"a level 25 Human trains Sprint after its prerequisite ({Chats().LastOrDefault()})");
            bool PhysicsScale(uint opcode, float value) => client.Inbox.Any(m => m.Length == 20 &&
                BitConverter.ToUInt32(m) == opcode && BitConverter.ToUInt64(m, 4) == sprinter.id &&
                Math.Abs(BitConverter.ToSingle(m, 16) - value) < .001f);
            client.Drain(); client.Script(Wire.UseSkillRequest, Wire.UseSkill(41, 0x8E, sprinter.id));
            Check(client.WaitFor(() => PhysicsScale(0x10092, 1.08f) && PhysicsScale(0x10093, 1.05f), 6),
                "the native Sprint request applies both rank-one movement scales to the player");
            client.Drain();
            Check(client.WaitFor(() => PhysicsScale(0x10092, 1) && PhysicsScale(0x10093, 1), 35),
                "velocity and acceleration return to normal when the movement effect expires");
            client.LeaveWorld(); client.Collect(.5);
        }
        else Check(false, "a fresh Human enters for the Sprint replay");
        client.Logoff();
        Console.WriteLine(failures == 0 ? "ALL PASSED" : $"{failures} FAILED");
        return failures;
    }
}
