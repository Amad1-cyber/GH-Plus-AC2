namespace GameplayReplay;

internal static partial class Wire
{
    public const uint TakeItemRequest = 0x820E0036, MoveItemDoneCall = 0x820E005E;

    // A real 2002 session, 0.4.16 build 35, 2026-11-28 03:25:34.841. Captured verbatim, including its graph id and type tags.
    public static readonly byte[] RecordedCorpseTake = Convert.FromHexString(
        "0500000001000000833A000000010044000000000000F8012A0000000100000000000000010000000000002000000000000000000000000001000000000000200800000024000000010000001F000000222E5AE96BA940810000000000000000000000000100000008000000010000000100000000000000010000000000918100000000010000000000002001000000222E5AE96BA940810000000000000000000000000000000001000000000091810000000001000000000000000100000008000000020484CD02020284CD0402020484CD020202020404040284CD0284CD0284CD0204020284CD02020202040000");

    /// <summary>Replay the captured request with only the world identities and pack ordinals changed.</summary>
    public static byte[] TakeCorpseItem(ulong corpse, ulong player, ulong item, uint source = 0, uint destination = 8)
    {
        var bytes = (byte[])RecordedCorpseTake.Clone();
        void Put(int word, uint value) => BitConverter.GetBytes(value).CopyTo(bytes, 28 + 4 * word);
        void Id(int word, ulong value) { Put(word, (uint)value); Put(word + 1, (uint)(value >> 32)); }
        foreach (var word in new[] { 2, 7, 26 }) Id(word, player);
        foreach (var word in new[] { 13, 29 }) Id(word, corpse);
        foreach (var word in new[] { 23, 35 }) Id(word, item);
        Put(1, source); Put(32, source);
        Put(9, destination); Put(19, destination); Put(41, destination);
        return bytes;
    }

    public readonly record struct LootMoveAck(bool WellFormed, ulong Corpse, ulong Player, ulong Original, ulong Granted,
        uint FromSlot, uint PackSlot, uint Error, bool WholeItem);

    public static IEnumerable<LootMoveAck> LootMoveReplies(IEnumerable<byte[]> messages)
    {
        foreach (var call in Calls(messages).Where(c => c.Function == MoveItemDoneCall))
        {
            var b = call.Args;
            if (b.Length != 240 || U32(b, 0) != 5 || U32(b, 4) != 1 || U32(b, 12) != 0x44000100 ||
                U32(b, 20) != 0x01F80000 || U32(b, 24) != 42) { yield return default; continue; }
            uint F(int word) => U32(b, 28 + word * 4);
            ulong Id(int word) => F(word) | (ulong)F(word + 1) << 32;
            var good = Id(7) == Id(2) && Id(29) == Id(13) && b[238] == 0 && b[239] == 0;
            yield return new LootMoveAck(good, Id(13), Id(2), Id(35), Id(23), F(1), F(19), F(33), F(18) == 1);
        }
    }

    /// <summary>The success path of CInventorySystem::MoveItem_Done: remove the original from its source contents,
    /// then add splitItemID at actualTargetSlot. There is no inventory reinitialisation in this path.</summary>
    public static string? ApplyLootMove(List<ulong> corpse, List<ulong> pack, LootMoveAck ack)
    {
        if (!ack.WellFormed) return "not a 2002 MoveItem_Done";
        if (ack.Error != 0) return null;
        if (!ack.WholeItem || ack.FromSlot >= corpse.Count || corpse[(int)ack.FromSlot] != ack.Original)
            return "the source ordinal does not name the corpse item";
        if (ack.Granted == 0 || pack.Contains(ack.Granted)) return "the destination item is missing or duplicated";
        corpse.RemoveAt((int)ack.FromSlot);
        pack.Insert((int)Math.Min(ack.PackSlot, (uint)pack.Count), ack.Granted);
        return null;
    }
}
