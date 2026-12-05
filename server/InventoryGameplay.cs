// SPDX-License-Identifier: AGPL-3.0-only
// The equip request layout is the one the real 2002 client (6330) sends, read from its recorded requests (server.log):
// a two-object graph, an InvEquipDesc of 18 words (package 0x1F6) and its EquipItemProfile of 6 (package 0x1F5).
// AC2RE's 2017 InvEquipDesc has 19: the 2002 one has no "precluded slots" word.
using AC2RE.Definitions;

namespace MODAC2.Server;

/// <summary>
/// The fields of the 2002 InvEquipDesc, by word: 0 blocking location, 1 reference to the profile, 2 quantity, 3-4 item id,
/// 5 target pack position (the destination of an unequip), 6 location (the slot), 7-8 equipper id, 9-10 container id,
/// 11 control flags, 12 error, 13 taken slots, 14 actual location, 15-16 blocking item id, 17 pack position (where an
/// item to equip is now).
/// </summary>
internal readonly record struct EquipmentRequest(bool Equip, ulong Owner, ulong Item, uint Slot, uint BagIndex)
{
    public const int DescriptorWords = 18, ProfileWords = 6, ErrorWord = 12;
    public const uint AppendToPack = uint.MaxValue; // InvEquipDesc uses signed -1 for an automatic destination.

    public static bool TryRead(uint function, byte[] arguments, out EquipmentRequest request)
    {
        request = default;
        var equip = function == 0x820E004F;
        if (!equip && function != 0x820E0015 || arguments.Length is < 64 or > 4096) return false;
        try
        {
            using var r = new BinaryReader(new MemoryStream(arguments));
            if (r.ReadUInt32() != 5) return false;
            var count = r.ReadUInt32();
            if (count != 2) return false;
            var ids = new[] { r.ReadUInt32(), r.ReadUInt32() };
            if (ids.Any(id => id is 0 or uint.MaxValue) || ids[0] == ids[1]) return false;
            uint[]? fields = null;
            for (var objectIndex = 0; objectIndex < count; objectIndex++)
            {
                if (r.ReadUInt32() != 0x44000100 || r.ReadUInt32() != 0) return false;
                var package = r.ReadUInt32(); var length = r.ReadUInt32();
                if (package != (objectIndex == 0 ? 0x01F60000u : 0x01F50000u) ||
                    length != (objectIndex == 0 ? DescriptorWords : ProfileWords)) return false;
                var values = Enumerable.Range(0, (int)length).Select(_ => r.ReadUInt32()).ToArray();
                var tags = r.ReadBytes((int)length);
                if (tags.Length != length || tags.Any(t => t is not (1 or 2 or 4 or 0x82 or 0x84 or 0xCD))) return false;
                for (var i = 0; i < values.Length; i++)
                    if (tags[i] == 1 && values[i] != uint.MaxValue && !ids.Contains(values[i])) return false;
                while (r.BaseStream.Position % 4 != 0) if (r.ReadByte() != 0) return false;
                if (objectIndex == 0)
                {
                    if (values[1] != ids[1] || tags[1] != 1 ||
                        tags[3] is not (0x82 or 0x84) || tags[4] != 0xCD ||
                        tags[7] is not (0x82 or 0x84) || tags[8] != 0xCD) return false;
                    fields = values;
                }
            }
            if (r.BaseStream.Position != r.BaseStream.Length || fields is null) return false;
            var item = fields[3] | ((ulong)fields[4] << 32);
            var owner = fields[7] | ((ulong)fields[8] << 32);
            var slot = fields[6];
            var bagIndex = equip ? fields[17] : fields[5];
            if (item == 0 || owner == 0 || item == owner || slot == 0 || (slot & (slot - 1)) != 0 ||
                (equip && bagIndex >= Backpack.Capacity) || (!equip && bagIndex > int.MaxValue && bagIndex != AppendToPack)) return false;
            // Ordinals, booleans and action state are supplied by the real client, rather than a single test fixture.
            // Only the authorized owner/item/slot/index drive server changes; unrelated fields cannot change another item.
            request = new EquipmentRequest(equip, owner, item, slot, bagIndex);
            return true;
        }
        catch (EndOfStreamException) { return false; }
    }
}

internal sealed partial class GameServer
{
    /// <param name="sent">The game's own request, as it arrived (null for a double-click, which is a use request); equip style
    /// 'C' answers with it.</param>
    private bool ChangeEquipment(Connection client, EquipmentRequest request, byte[]? sent = null)
    {
        if (client.Playing is not { } character || request.Owner != character.Id)
        {
            client.Send(Script2002.Chat("You can only change your own equipment."));
            return false;
        }
        if (!Apparel.IsSlot(request.Slot))
        {
            client.Send(Script2002.Chat("That is not an equipment slot."));
            return false;
        }
        if (character.Health == 0)
        {
            client.Send(Script2002.Chat("You cannot change equipment while dead."));
            return false;
        }

        var item = character.Items.FirstOrDefault(candidate => candidate.Id == request.Item);
        if (item is null)
        {
            client.Send(Script2002.Chat("That item is not in your inventory."));
            return false;
        }

        // The items that change, in the order the game is told: the one going into the hand, then the one it replaces.
        var changed = new List<SavedItem>();
        var packPosition = request.BagIndex;
        string message;
        if (request.Equip)
        {
            if (item.Requirements.Refusal(character) is { } requirementError)
            { client.Send(Script2002.Chat(requirementError)); return false; }
            var bag = character.Items.Where(candidate => candidate.Equipped == 0).ToList();
            if (item.Equipped != 0 || request.BagIndex >= bag.Count || bag[(int)request.BagIndex] != item ||
                (item.Mask & request.Slot) == 0)
            {
                client.Send(Script2002.Chat("That item cannot be equipped in the requested slot."));
                return false;
            }
            // A weapon whose own description names who can use it ("usable by Humans and Lugians").
            if (Apparel.IsHand(request.Slot) && item.UsableBy.Length > 0 && !item.UsableBy.Contains(character.Species.ToString()))
            {
                client.Send(Script2002.Chat($"{item.Name} is usable only by {ItemSpecies.Plural(item.UsableBy)}."));
                return false;
            }
            // Clothing and armour must have a look for this body: the 2002 data has Human boots and Tumerok moccasins.
            // The native earring can fill the head slot without a worn table. The Hollow Crown supplies its own look, as do the
            // armoury's headpieces (the Remastery records); its shoulderwear on the back counts for armour, but is not drawn.
            var armoury = ArmouryOf(item);
            var lookless = item.Worn is not { Count: > 0 } && (request.Slot == 0x1 || armoury is { Piece: MODAC2.WorldCraft.ArmouryPiece.Shoulders });
            if (armoury is not null && !armoury.Bodies.Contains(Apparel.Key(character.Species, character.Sex)))
            {
                client.Send(Script2002.Chat($"{item.Name} is made for Human men and women only."));
                return false;
            }
            if (Apparel.IsBody(request.Slot) && !lookless && item.Worn?.ContainsKey(Apparel.Key(character.Species, character.Sex)) != true)
            {
                client.Send(Script2002.Chat(item.Worn is { Count: > 0 } worn
                    ? $"{item.Name} can only be worn by {Apparel.Wearers(worn)}."
                    : $"{item.Name} has no worn look in the installed game data, so it cannot be worn."));
                return false;
            }
            if (request.Slot == 0x80 && IsShield(item) &&
                !ShieldWeapon(character.Items.FirstOrDefault(other => other.Equipped == 0x40)))
            {
                client.Send(Script2002.Chat("Equip a one-handed weapon before equipping a shield."));
                return false;
            }
            if (request.Slot == 0x40 && character.Items.Any(other => other.Equipped == 0x80 && IsShield(other)) &&
                !ShieldWeapon(item))
            {
                client.Send(Script2002.Chat("Take off your shield before equipping that item."));
                return false;
            }
            // What the item keeps free (a robe, the legs) and what keeps this slot free; the item in the slot itself is swapped.
            var blocker = character.Items.FirstOrDefault(other => other != item && other.Equipped != 0 && other.Equipped != request.Slot &&
                ((item.Precluded & other.Equipped) != 0 || (other.Precluded & request.Slot) != 0));
            if (blocker is not null)
            {
                client.Send(Script2002.Chat($"Take off your {blocker.Name} first."));
                return false;
            }
            var previous = character.Items.FirstOrDefault(candidate => candidate.Equipped == request.Slot);
            item.Equipped = request.Slot;
            changed.Add(item);
            if (previous is not null)
            {
                previous.Equipped = 0;
                PutInBag(character, previous, (int)request.BagIndex);
                changed.Add(previous);
            }
            message = $"Equipped {item.Name}.";
        }
        else
        {
            var bagCount = character.Items.Count(candidate => candidate.Equipped == 0);
            if (packPosition == EquipmentRequest.AppendToPack) packPosition = (uint)bagCount;
            if (item.Equipped != request.Slot || packPosition > bagCount || bagCount >= Backpack.Capacity)
            {
                client.Send(Script2002.Chat("That item is not equipped in the requested slot."));
                return false;
            }
            if (request.Slot == 0x40 && character.Items.Any(other => other.Equipped == 0x80 && IsShield(other)))
            {
                client.Send(Script2002.Chat("Take off your shield before unequipping your weapon."));
                return false;
            }
            item.Equipped = 0;
            PutInBag(character, item, (int)packPosition);
            changed.Add(item);
            message = $"Unequipped {item.Name}.";
        }

        _characters.Save();
        // The hands that stay occupied by items other than the one the change is about (the game's acknowledgement names
        // them). Clothing takes only its own slot.
        var otherHands = !Apparel.IsHand(request.Slot) ? 0u : character.Items.Where(other => other != changed[0] && other.Equipped != 0)
            .Aggregate(0u, (mask, other) => mask | (other.Equipped & 0xC0u));
        SendEquipmentChange(client, character, changed, request.Slot, otherHands, request.Equip ? sent : null, request.Equip ? request.BagIndex : null);
        client.Send(Script2002.Chat(message, 8));
        if (Apparel.IsHand(request.Slot)) SetCombat(client, client.Attacking);
        // Worn clothing shows on the body, which the game does not redraw by itself.
        else if (Apparel.IsBody(request.Slot) || changed.Any(Appearance.IsHollowCrown)) SendBodyAppearance(client);
        Log.Info($"{character.Name}: {message} (equip style {client.EquipStyle}, slot 0x{request.Slot:X}, pack position {packPosition}, " +
                 string.Join(", ", changed.Select(c => $"{c.Name} now {(c.Equipped == 0 ? "in the pack" : "worn")}, lifetime {c.InstanceFor(character)}")) + ")" +
                 // Where each held item hangs (Script2002.HoldingLocation: 1 the right hand, 2 the left), for the real-game check.
                 (Apparel.IsHand(request.Slot) ? "; held: " + string.Join(", ", character.Items.Where(i => Apparel.IsHand(i.Equipped)).Select(i => $"{i.Name} at location {i.HeldAt}")) : "") + ".");
        return true;
    }

    private static bool IsShield(SavedItem item) =>
        (item.Implement & (uint)ImplementType.Shield) != 0 || item.Implement == 0 && ArmourRule.IsShield(item.Name);

    private static bool ShieldWeapon(SavedItem? item) =>
        item is not null && OneHandMelee(item) && (item.Precluded & 0x80) == 0;

    /// <summary>
    /// Gives every item its native name from the game data and repairs a saved name that is still a template
    /// ("{{item}} ", from a build that did not fill in the template's variables).
    /// </summary>
    private void HydrateItems(SavedCharacter character)
    {
        if (_world is null) return;
        foreach (var item in character.Items)
        {
            item.Instance = 0; // a new world entry starts every item's lifetime stamp afresh
            // Glyphs and quest items are Kingsland's own, drawn as the Runic Talisman since 0.4.40 (the old Test Glyph's class hung
            // the game's loot window): never worn, their literal names shown.
            if (item.Quest != 0 || item.Entity == VaultGlyphs.LegacyGlyphEntity || VaultGlyphs.IsGlyph(item) || IsDeathSigil(item) || IsManual(item) || IsSalvagingKit(item))
            {
                if (_world.Population.Glyphs.Template is { } jewel) { item.Entity = VaultGlyphs.GlyphEntity; item.Visual = jewel.Visual; item.Icon = jewel.Icon; }
                item.Mask = 0; item.Authored = true; item.NativeName = null;
                if (IsManual(item)) { item.Icon = ManualIcon; item.CraftTrait = 0; } // the Beginner's Manual keeps its parchment (ManualGameplay.cs)
                else if (IsSalvagingKit(item))
                {
                    if (_world.Population.Glyphs.Template is { } kitBasis) item.Icon = KitIcon(kitBasis);
                    item.CraftTrait = 0;
                    item.Text = SalvagingKitWords;
                }
                // A quest's item is drawn by what it is (1.0.1, your "?" items: a Mandible, Roasted Meat, an Obelisk Rubbing); the glyphs
                // and the Death Sigil stay the talisman.
                else if (item.Quest != 0 && !VaultGlyphs.IsGlyph(item) && !IsDeathSigil(item) && NamedIcon(item.Name) is var named and not 0) item.Icon = named;
                continue;
            }
            // The Human starting staff was the orb Apprentice Staff until 1.0.1, which the game's Mind Lash does not take, so the
            // attack stayed under the quickslot bar's white grid: an attuned one becomes the stave, its damage and attunement kept.
            if (item.Entity == OrbStaff && item.Bonded && _world.Population.ItemTemplates.TryGetValue(StaveStaff, out var stave))
            { item.Entity = stave.Entity; item.Visual = stave.Visual; item.Implement = stave.Implement; item.Mask = stave.Mask; }
            if (!_world.Population.ItemTemplates.TryGetValue(item.Entity, out var template)) continue;
            // One of the armoury's pieces (0.4.77) takes its own fitted definition, not its base item's, and the catalog's words,
            // armour and slot as they are now.
            if (ArmouryOf(item) is { } armoury && _world.Population.ItemTemplates.TryGetValue(armoury.Template, out var fitted))
            {
                template = fitted;
                item.Mask = fitted.Mask; item.Text = fitted.Text; item.ArmourOverride = fitted.ArmourOverride;
            }
            var nativeName = item.NativeName;
            item.TakeDefinitionFrom(template);
            item.NativeName = nativeName ?? template.NativeName;
            item.Quantity = Math.Clamp(item.Quantity, 1, CraftCatalog.MaximumStack);
            item.CraftQuality = Math.Clamp(item.CraftQuality, 0, 3); item.LootGrade = Math.Clamp(item.LootGrade, 0, TreasureCatalog.MaximumGrade);
            if (item.Property is { } property && (property.Stat is not (0x40258 or 0x40259 or 0x40261 or 0x40262) || !float.IsFinite(property.Percent)))
                item.Property = null; // a retail property Kingsland does not apply (RetailItemProperties)
            if (item.CraftedRecipe != 0 || item.Authored) item.NativeName = null;
            if (item.Name.Trim().Length == 0 || item.Name.Contains("{{")) item.Name = template.Name;
            // Kingsland's own items keep their own icon (ConsumableGameplay._ownIcons), not their shared definition's.
            if (item.Authored && _ownIcons.TryGetValue(item.Name, out var own)) item.Icon = own;
        }
    }

    private static void PutInBag(SavedCharacter character, SavedItem item, int index)
    {
        character.Items.Remove(item);
        var bag = character.Items.Where(candidate => candidate.Equipped == 0).ToList();
        if (index >= bag.Count) character.Items.Add(item);
        else character.Items.Insert(character.Items.IndexOf(bag[index]), item);
    }

    /// <summary>
    /// Tells the game about each changed item, the way the owner's <see cref="Connection.EquipStyle"/> chooses:
    /// <list type="bullet">
    /// <item>'E' (the default since 0.4.51): 'D', and the weapon's model put into the hand (<c>Physics__Parent</c>) or taken
    /// out of it (<c>Physics__DeParent</c>) before each acknowledgement, as the retail server does it.</item>
    /// <item>'D' (the default from 0.4.16 to 0.4.50): the way the 2002 game's own scripts handle the acknowledgements. Its
    /// EquipItem_Done and UnEquipItem_Done (CInventorySystem fn 0xC and 0x14) move the item between the pack list and the
    /// worn list themselves, so nothing is destroyed or re-created. The weapon leaving the hand is acknowledged first: the
    /// worn list is keyed by hand, and an item put into a hand that is still held is not recorded ("item already in by-loc
    /// table!"). The unequip names the pack position the weapon goes to (word 17; the game inserts it there), and the
    /// equip names where the incoming item is in the game's pack list at that moment, one further on when the weapon
    /// that left the hand was put in front of it. The game checks that and refuses the equip if it found the item anywhere
    /// else.</item>
    /// <item>'A' (the default until 0.4.15): as the reference server does it for a later client: the old object goes, a new
    /// one (with a new lifetime stamp, so the game does not mistake it for the one just destroyed) arrives, and the
    /// acknowledgement says which hand it is in, the weapon leaving the hand first. In the real 2002 game the pack was slow
    /// to show the change (0.4.15 session).</item>
    /// <item>'B': the same, with the weapon entering the hand first: the reference server's own order.</item>
    /// <item>'C': no object is destroyed or re-created; the game's own request is sent back as the acknowledgement, error 0, and
    /// a replaced weapon gets an unequip acknowledgement after it.</item>
    /// </list>
    /// Other players who can see the character are shown the new worn item or told to drop the one that left the hand, the same
    /// way in every style. There is deliberately no full inventory re-initialisation.
    /// </summary>
    /// <param name="changed">The incoming item first, then the one it replaces.</param>
    /// <param name="sent">The game's own equip request (style 'C' answers the incoming item with it); null when there is none.</param>
    /// <param name="leftPackAt">For an equip, the incoming item's pack position before the change (style 'D').</param>
    private void SendEquipmentChange(Connection owner, SavedCharacter character, List<SavedItem> changed, uint slot, uint otherHands,
        byte[]? sent = null, uint? leftPackAt = null)
    {
        var style = owner.EquipStyle;
        var scripted = style is 'D' or 'E';
        var order = style is 'A' or 'D' or 'E' ? Enumerable.Reverse(changed).ToList() : changed;
        var movedItems = Apparel.IsHand(slot)
            ? character.Items.Where(i => Apparel.IsHand(i.Equipped) && !changed.Contains(i) && i.HeldAt != 0 &&
                                             Script2002.HoldingLocation(character, i) != i.HeldAt).ToArray()
            : [];

        void SendHeldMove(SavedItem item, RawMessage message)
        {
            owner.Send(message.WithOrdering(OrderingType.PRIVATE_ORDERED));
            foreach (var observer in _clients.Values.Where(o => o != owner && o.Visible.Contains(item.Id))) observer.Send(message);
        }

        // Release the old anchor before a newly equipped item can take it. The item keeps its inventory slot and lifetime.
        foreach (var item in movedItems) SendHeldMove(item, Script2002.DeParent(character, item));

        // Styles 'D' and 'E': where the weapon that left the hand was put in the game's pack list, once it has been told.
        uint? insertedAt = null;
        foreach (var item in order)
        {
            var old = item.InstanceFor(character);
            var recreate = style is 'A' or 'B';
            if (recreate) item.Instance = (ushort)(old + 1 == 0 ? 1 : old + 1);
            var worn = item.Equipped != 0;
            var bagPosition = worn ? 0u : (uint)character.Items.Where(candidate => candidate.Equipped == 0).ToList().IndexOf(item);
            if (recreate)
            {
                owner.Send(DestroyObject(item.Id, old));
                owner.Send(Script2002.Item(character, item));
            }
            // Style 'E' (the default since 0.4.51): the model goes into the hand, or out of it, before the game's scripts are told,
            // as the retail server does it (AC2RE WorldObject.setParent ahead of EquipItem_Done). Without it a weapon equipped
            // during a session never showed in the hand, since nothing re-creates the object (your "the weapons are not showing").
            if (style == 'E' && Apparel.IsHand(slot))
            {
                var move = worn ? Script2002.Parent(character, item) : Script2002.DeParent(character, item);
                // The owner applies the hand model and the inventory reply in order, including after retransmission.
                owner.Send(move.WithOrdering(OrderingType.PRIVATE_ORDERED));
            }
            if (scripted)
            {
                // The weapon leaving the hand is told first, while the incoming item is still in the game's pack list: past
                // that item, its position is one further on than where it ends up.
                var position = !worn && leftPackAt is { } from && bagPosition > from ? bagPosition + 1 : bagPosition;
                uint? leaves = worn && leftPackAt is { } at ? at + (insertedAt is { } put && put <= at ? 1u : 0u) : null;
                owner.Send(Script2002.HandEquipment(character.Id, item, slot, otherHands, worn, position, leaves));
                if (!worn) insertedAt = position;
            }
            else if (!recreate && item == changed[0] && worn && sent is not null)
                owner.Send(Script2002.Call(0x820E0051u, sent));
            else
                owner.Send(Script2002.HandEquipment(character.Id, item, slot, otherHands, worn, bagPosition));
            // Other players see a held item as an object of its own; clothing they see on the body (SendBodyAppearance).
            if (!Apparel.IsHand(slot)) continue;
            foreach (var observer in _clients.Values.Where(other => other != owner && other.Visible.Contains(character.Id)))
            {
                if (observer.Visible.Remove(item.Id)) observer.Send(DestroyObject(item.Id, old));
                if (worn && observer.Visible.Add(item.Id)) observer.Send(Script2002.Item(character, item));
            }
        }
        foreach (var item in movedItems) SendHeldMove(item, Script2002.Parent(character, item));
    }
}
