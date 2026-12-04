// SPDX-License-Identifier: AGPL-3.0-only
// The 42-word descriptor and member offsets are from the installed 6330 InvMoveDesc constructor and accessors.
using AC2RE.Definitions;

namespace MODAC2.Server;

internal sealed record PackRequest(uint Function, byte[] Bytes, ulong Source, ulong Target, ulong Item, uint Slot, uint Destination, uint Quantity)
{
    public static PackRequest? Read(uint function, byte[] bytes)
    {
        if (function is not (0x820E0049 or 0x820E0036) || bytes.Length != 240) return null;
        uint W(int offset) => BitConverter.ToUInt32(bytes, offset);
        uint F(int index) => W(28 + index * 4);
        ulong Id(int index) => F(index) | ((ulong)F(index + 1) << 32);
        if (W(0) != 5 || W(4) != 1 || W(8) is 0 or uint.MaxValue || W(12) != 0x44000100 || W(16) != 0 ||
            W(20) != 0x01F80000 || W(24) != 42 || bytes[238] != 0 || bytes[239] != 0) return null;
        var identities = new HashSet<int> { 2, 7, 13, 23, 26, 29, 35 };
        for (var i = 0; i < 42; i++)
        {
            var tag = bytes[196 + i];
            if (identities.Contains(i) ? tag is not (0x82 or 0x84) : identities.Contains(i - 1) ? tag != 0xCD : tag is not (2 or 4)) return null;
        }
        if (Id(13) is 0 or ulong.MaxValue || Id(35) is 0 or ulong.MaxValue || F(32) >= Backpack.Capacity || F(21) is 0 or > CraftCatalog.MaximumStack)
            return null;
        // Actual/result fields are never authority. Only requested identities, source ordinal, destination and quantity are used.
        return new(function, (byte[])bytes.Clone(), Id(13), Id(2), Id(35), F(32), F(9), F(21));
    }

    public RawMessage Reply(SavedItem? moved = null, uint destination = 0, bool whole = true, uint error = 0, bool contain = true)
    {
        var bytes = (byte[])Bytes.Clone();
        void Set(int word, uint value, byte tag = 2) { BitConverter.GetBytes(value).CopyTo(bytes, 28 + word * 4); bytes[196 + word] = tag; }
        void Id(int word, ulong id) { Set(word, (uint)id, 0x84); Set(word + 1, (uint)(id >> 32), 0xCD); }
        Set(33, error);
        if (moved is not null)
        {
            Set(0, 0); Set(1, Slot, 4); Set(6, 1); Id(7, Target); Set(17, moved.Entity); Set(18, whole ? 1u : 0u);
            Set(19, destination, 4); Set(20, 0); Set(21, Quantity, 4); Id(23, moved.Id); Set(25, 1); Id(26, Target);
            Id(29, Source); Set(31, moved.Visual); Set(37, 0); Set(38, contain ? 1u : 0u); Set(39, moved.Quantity, 4); Set(40, 0); Set(41, destination, 4);
        }
        return Script2002.Call(Function == 0x820E0049 ? 0x820E0055u : 0x820E005Eu, bytes);
    }
}

internal sealed partial class GameServer
{
    private void MovePackItem(Connection client, uint function, byte[] bytes)
    {
        var request = PackRequest.Read(function, bytes);
        if (request is null) { client.Send(Script2002.Chat("The pack request could not be read.")); return; }
        void Refuse(string reason) { client.Send(request.Reply(error: 1032)); client.Send(Script2002.Chat(reason)); }
        if (client.Playing is not { Health: > 0 } who) { Refuse("You must be alive to move items."); return; }
        if (function == 0x820E0036 && request.Source == who.Id && request.Target != who.Id)
        {
            if (SellIntoShopWindow(client, request)) return; // dragged into the open shop window: sold (ShopWindowGameplay.cs)
            DropPackItem(client, request); return;
        }
        if (request.Source != who.Id || request.Target != who.Id) { Refuse("You can only rearrange your own backpack."); return; }
        var bag = who.Items.Where(i => i.Equipped == 0).ToList();
        if (request.Slot >= bag.Count || bag[(int)request.Slot].Id != request.Item)
        { Refuse("Your backpack has changed; try the move again."); return; }
        var item = bag[(int)request.Slot];
        if (request.Quantity > item.Quantity || request.Destination > Backpack.Capacity) { Refuse("Invalid item quantity or pack slot."); return; }
        var whole = request.Quantity == item.Quantity;
        if (!whole && (!_world!.Population.Crafting.Materials.Values.Any(m => m.Entity == item.Entity) || item.Mask != 0 || item.Quest != 0 || item.CraftedRecipe != 0 || bag.Count >= Backpack.Capacity))
        { Refuse("Only unbound material stacks can be split, with a free backpack slot."); return; }
        var moved = item;
        if (!whole)
        {
            moved = CraftCopy(who, item); moved.Quantity = request.Quantity;
            item.Quantity -= request.Quantity;
            who.Items.Add(moved);
        }
        var finalSlot = Math.Min((int)request.Destination, bag.Count - (whole ? 1 : 0));
        PutInBag(who, moved, finalSlot);
        _characters.Save();
        if (!whole) { RefreshCraftItem(client, item, true); RefreshCraftItem(client, moved, false); }
        client.Send(request.Reply(moved, (uint)finalSlot, whole));
        client.Send(Script2002.Chat(whole ? $"Moved {item.Name} to backpack slot {finalSlot + 1}." :
            $"Split {moved.Quantity} {item.Name}; {item.Quantity} remain in the original stack.", 8));
    }
}
