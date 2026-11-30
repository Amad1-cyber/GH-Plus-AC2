using AC2RE.Definitions;

namespace MODAC2.Server;

internal sealed partial class GameServer
{
    private void HandleScript(Connection client, AC2Reader data)
    {
        var function = data.ReadUInt32();
        var size = data.ReadUInt32();
        if (size > 65536 || size != data.BaseStream.Length - data.BaseStream.Position)
            throw new InvalidDataException("Invalid script argument length.");
        var character = client.Playing!;
        // Everything the real game asks for goes to the log file: the first few of each kind in full, then now and then.
        // (A request the server does not understand yet can then be read from the log after a play session.)
        // The settings and shortcut uploads (0x8212....) are rare and are what the quickslot work needs, so every one is written out.
        var seen = _scriptRequests[function] = _scriptRequests.GetValueOrDefault(function) + 1;
        if (seen <= 6 || seen % 200 == 0 || function >> 16 == 0x8212 && function is not 0x82120016)
        {
            // Up to 1 KB, so a whole request can be rebuilt from the log (an inventory one is 240 bytes).
            var preview = Convert.ToHexString(data.ReadBytes((int)Math.Min(size, 1024)));
            data.BaseStream.Position -= preview.Length / 2;
            Log.Trace($"request 0x{function:X8} #{seen} from {character.Name}, {size} bytes: {preview}");
        }
        uint Integer() { if (data.ReadUInt32() != 1) throw new InvalidDataException("Expected script integer."); return data.ReadUInt32(); }
        ulong Identity() { if (data.ReadUInt32() != 2) throw new InvalidDataException("Expected script identity."); return data.ReadUInt64(); }
        switch (function)
        {
            case 0x82030005:
                QueryAllegiance(client, data.ReadBytes((int)size));
                break;
            case 0x820C001B:
                CreateFellowship(client, data.ReadBytes((int)size));
                break;
            case 0x820C001C or 0x820C0003:
                if (size != 0) client.Send(Script2002.Chat("The fellowship request could not be read."));
                else if (function == 0x820C0003) DisbandFellowship(client);
                else LeaveFellowship(client);
                break;
            // The panel's recruit and dismiss (a character's identity) and the invitee's accept and decline. Not yet seen from
            // the real game: their arguments are read the way the other identity requests are, and logged in full above.
            case 0x820C0015 or 0x820C000E when size == 12:
                var fellow = Identity();
                var who = _clients.Values.FirstOrDefault(c => c.Playing?.Id == fellow && c.SceneReady);
                if (function == 0x820C0015) InviteToFellowship(client, who); else DismissFromFellowship(client, who);
                break;
            case 0x820C000D or 0x820C001A:
                AnswerInvitation(client, accept: function == 0x820C000D);
                break;
            case 0x820E004F or 0x820E0015:
                var equipmentData = data.ReadBytes((int)size);
                if (!EquipmentRequest.TryRead(function, equipmentData, out var equipment))
                {
                    Log.Info($"Inventory request rejected 0x{function:X8} ({size} bytes): {Convert.ToHexString(equipmentData.AsSpan(0, Math.Min(equipmentData.Length, 256)))}");
                    client.Send(Script2002.Chat("The inventory request could not be read."));
                }
                else if (!ChangeEquipment(client, equipment, (byte[])equipmentData.Clone()))
                {
                    // A refusal still has to finish the game's pending action: echo its own descriptor with the error word
                    // (InvEquipDesc.error is word 12 of the 2002 layout). A success is answered by the acknowledgement ChangeEquipment sends.
                    BitConverter.GetBytes(1032u).CopyTo(equipmentData, 32 + EquipmentRequest.ErrorWord * 4);
                    client.Send(Script2002.Call(equipment.Equip ? 0x820E0051u : 0x820E0056u, equipmentData));
                }
                break;
            case 0x82160016:
                ReadWorldUse(client, data);
                break;
            case 0x820E000C or 0x820E0047 or 0x820E0068 or 0x820E006C:
                var lootData = data.ReadBytes((int)size);
                if (!LootRequest.TryRead(function, lootData, out var lootRequest))
                    client.Send(Script2002.Chat("The loot request could not be read."));
                else HandleLootRequest(client, lootRequest);
                break;
            case 0x820E0036:
                var takeData = data.ReadBytes((int)size);
                if (LootRequest.LooksLikeLoot(function, takeData))
                {
                    if (!LootRequest.TryRead(function, takeData, out var takeRequest))
                        client.Send(Script2002.Chat("The loot request could not be read."));
                    else HandleLootRequest(client, takeRequest);
                }
                else MovePackItem(client, function, takeData);
                break;
            case 0x820E0049:
                MovePackItem(client, function, data.ReadBytes((int)size));
                break;
            case 0x820F0002:
                var sellData = data.ReadBytes((int)size);
                if (!SellRequest.TryRead(sellData, out var sellRequest))
                    client.Send(Script2002.Chat("The sell request could not be read."));
                else SellInventoryItem(client, sellRequest);
                break;
            case 0x8207000E:
                ResurrectPlayer(client);
                break;
            case 0x82120016 or 0x82040001:
                Select(client, Identity());
                break;
            case 0x82140002 or 0x82140007 or 0x8214000C:
                ChangeSkill(client, function, Integer());
                break;
            case 0x82140001: // the skills window's cancel button for an untraining in progress
                CancelUntraining(client);
                break;
            case 0x82040008:
                if (size == 12) Select(client, Identity());
                SetCombat(client, true);
                break;
            case 0x82040010 or 0x82040025:
                SetCombat(client, false);
                break;
            case 0x8204000B:
                var request = Integer(); var skillId = Integer(); var skillTarget = Identity();
                try {
                    if (character.Health == 0) { client.Send(Script2002.Chat("You cannot use skills while dead.")); break; }
                    if (!character.Skills.ContainsKey(skillId)) { client.Send(Script2002.Chat("Train this skill first.")); break; }
                    if (character.UntrainingSkill == skillId) { client.Send(Script2002.Chat("You cannot use that skill because it is being untrained.")); break; }
                    var cooldown = SkillCooldownRemaining(character, skillId);
                    if (cooldown > 0) { client.Send(Script2002.Chat($"This skill is still recharging. Try again in {Math.Ceiling(cooldown)} seconds.")); break; }
                    if (_world?.Population.Skills.TryGetValue(skillId, out var skill) == true) {
                        if (!CheckSkillState(client, character, skill, skillTarget)) break;
                        var vigorCost = (uint)SkillEffect.Modify(character.Effects, 0x40128, skill.Vigor);
                        if (character.Vigor < vigorCost) { client.Send(Script2002.Chat("You do not have enough vigor.")); break; }
                        if (skillId == 0x343) { RecallToLifestone(client, skill); break; }
                        if ((skill.ActiveFlags & NonDamagingSkill) != 0)
                        {
                            // Heals, curses, stuns: the skill's own effects, read from its record (nothing is spent if none applies).
                            if (!UseEffectSkill(client, character, skill, skillTarget)) break;
                        }
                        else
                        {
                            client.Target = skillTarget;
                            if (!Attack(client, skillId, out var struck)) break;
                            if (struck is not null) ApplyToCreature(client, character, skill, struck);
                            ApplyToPlayer(client, character, skill, EffectsOf(skill.UserEffects), client, userEffects: true);
                        }
                        character.Vigor -= Math.Min(character.Vigor, vigorCost);
                        StartSkillCooldown(character, skill);
                        _characters.Save();
                        Script2002.SendVitals(client, character);
                    } else client.Send(Script2002.Chat("This skill's effect is not supported by the installed game data."));
                } finally {
                    client.Send(Script2002.Call(0x82040019, Script2002.Build(w => Script2002.Integer(w, request))));
                }
                break;
            case 0x82050006: // 6330 say: one StringInfo, without the later channel argument
                var text = Script2002.ReadText(data);
                if (data.BaseStream.Position != data.BaseStream.Length) throw new InvalidDataException("Trailing chat data.");
                if (HandleIncursionCommand(client, text) || HandleMusicCommand(client, text) || HandleEmoteCommand(client, text) || HandleEffectsCommand(client, text) || HandleChatCommand(client, text) || HandleConversationCommand(client, text) || HandleFellowshipCommand(client, text) ||
                    HandlePvpCommand(client, text) || HandleSocietyCommand(client, text) || HandleTrainerCommand(client, text) || HandleDuelCommand(client, text) ||
                    HandleGlyphCommand(client, text) || HandleLiveCommand(client, text) || HandleObjectiveCommand(client, text) || HandleAdminCommand(client, text) || HandleQuestCommand(client, text) || HandleCraftCommand(client, text) ||
                    HandlePlayerCommand(client, text) || HandleNpcCommand(client, text) || HandleDungeonCommand(client, text) || HandleFriendsCommand(client, text) ||
                    HandleTeleportCommand(client, text) || HandleDevCommand(client, text) || HandleShopCommand(client, text)) break;
                // Say uses the scene's 180 m radius; tells remain available across the world.
                foreach (var other in _clients.Values.Where(c => c.Playing is { } listener &&
                             (c == client || c.SceneReady && WorldPopulation.SightDistance(Position(character), Position(listener)) <= 180)))
                    other.Send(Script2002.Chat($"{character.Name} says, \"{text}\"", 0x10));
                Log.Info($"Chat: {character.Name}: {text}");
                break;
            case 0x8205000B when size == 8:
                PerformEmote(client, Integer());
                break;
            case 0x82050002:
                var message = Script2002.ReadText(data);
                var recipient = Script2002.ReadText(data);
                if (data.BaseStream.Position != data.BaseStream.Length) throw new InvalidDataException("Trailing tell data.");
                var target = _clients.Values.FirstOrDefault(c => c.Playing?.Name.Equals(recipient, StringComparison.OrdinalIgnoreCase) == true);
                if (target is null) client.Send(Script2002.Chat($"{recipient} is not online."));
                else {
                    target.Send(Script2002.Chat($"{character.Name} tells you, \"{message}\"", 0x20));
                    client.Send(Script2002.Chat($"You tell {recipient}, \"{message}\"", 0x20));
                }
                break;
            case 0x820A0007: // Examination::QueryExaminationProfile: the examine panel waits for the profile
                HandleExamine(client, data.ReadBytes((int)size));
                break;
            case 0x82120018:
                SetShortcut(client, data.ReadBytes((int)size));
                break;
            case 0x8212000E: // the window and HUD layout (UISaveLocations): kept with the character, returned at login (UiLayout.cs)
                var layoutBody = data.ReadBytes((int)size);
                if (UiLayout.Read(layoutBody) is { } layout)
                {
                    if (UiLayout.Merge(character.UiLayout, layout)) _characters.Save();
                    if (client.ReportedMessages.Add(function))
                        Log.Info($"{character.Name}'s window layout kept ({character.UiLayout.Values.Sum(t => t.Count)} window(s)); it comes back at the next login.");
                }
                else if (client.ReportedMessages.Add(function))
                    Log.Info($"A window layout upload from {character.Name} could not be read ({size} bytes): {Convert.ToHexString(layoutBody)}");
                break;
            case 0x8212000C or 0x8212002D or 0x82120031:
                // The game uploading its settings (game, chat and interface options, shortcuts): nothing to answer.
                if (client.ReportedMessages.Add(function))
                    Log.Info($"Ignored settings upload 0x{function:X8} ({size} bytes).");
                break;
            default:
                // Written out with its arguments, once per request, so the next missing feature can be read from the log.
                if (client.ReportedMessages.Add(function))
                    Log.Info($"Unhandled script function 0x{function:X8} from {character.Name} ({size} bytes): " +
                             Convert.ToHexString(data.ReadBytes((int)Math.Min(size, 1024))));
                break;
        }
    }
}
