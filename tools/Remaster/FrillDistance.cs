namespace MODAC2.Remaster;

/// <summary>
/// Remastery Grade 10's grass distance (4 December 2026, your "the far away distance of grass is not showing - solve this"). The 2002 game
/// draws its blades of grass and its flowers, the landscape "frills", only within a radius of the player, and beyond it the ground is a
/// flat texture: the hard edge in your pictures. Grade 9 found that no option or record moves that edge, and the program's own
/// <c>--frill</c> and <c>--farview</c> switches are accepted but do nothing in the released build. The radius is worked out in two places
/// of ac2client.exe (where the frills are gathered, 0x529E5A, and where they are drawn and faded over their last 8 m, 0x5286DD): a whole
/// number of cells times the cell size, and only for the Options window's "Low" Landscape Frill Distance is it shortened, by 0.65 (a
/// constant at 0x956964 that nothing else reads). Here that branch is turned round and the constant made <see cref="Factor"/>: at Medium
/// and High (High is what the Remastery sets) the grass reaches three times as far, and Low draws what High drew before. Then (your
/// "adjust draw distance to full") High's level, which the Options turn into that whole number (0x51B730: Low and Medium 1, High 2), is
/// made 5, the most the program's own switch allowed: with both, the grass and flowers reach 2.5 x 3 = 7.5 times the 2002 distance.
/// Seen in the real game at Arwic and Old Cragstone on 4 December: the blades cover the meadow past its ruins and the forest floor,
/// the game's memory unchanged (294 MB against 299 MB) and the window responsive.
/// Seven bytes of a Remastery copy's own ac2client.exe, checked before they are changed; the installed game is never touched, and a program
/// that is not the 2002 client these addresses belong to is left as it is.
/// </summary>
internal static class FrillDistance
{
    internal const float Factor = 3.0f;
    private const float Retail = 0.65f;

    /// <summary>The level the Options window's High gives the grass (2 in 2002); 5 is the most the program's own <c>--frill</c> switch allowed.</summary>
    internal const byte HighLevel = 5;

    private static (uint Address, byte[] Original, byte[] Patched)[] Edits(float factor) =>
    [
        (0x0051B730, [0xBE, 0x02, 0x00, 0x00, 0x00], [0xBE, HighLevel, 0x00, 0x00, 0x00]), // High: mov esi, 2 -> 5 (your "adjust draw distance to full")
        (0x005286FA, [0x75, 0x0E], [0x74, 0x0E]),   // drawing: jne -> je (scale unless Low)
        (0x00529EBC, [0x75, 0x06], [0x74, 0x06]),   // gathering: jne -> je
        (0x00956964, BitConverter.GetBytes(Retail), BitConverter.GetBytes(factor)),
    ];

    internal enum State { Retail, Extended, Unknown }

    /// <summary>Whether a copy's program draws the grass at the 2002 distance, farther (this step), or is not the program the step knows.</summary>
    internal static State Of(string clientFolder) => Of(File.ReadAllBytes(Path.Combine(clientFolder, "ac2client.exe")));

    internal static State Of(byte[] exe)
    {
        var edits = Edits(Factor);
        bool All(Func<(uint Address, byte[] Original, byte[] Patched), byte[]> pick) =>
            edits.All(e => Offset(exe, e.Address) is { } at && at + pick(e).Length <= exe.Length && exe.AsSpan(at, pick(e).Length).SequenceEqual(pick(e)));
        return All(e => e.Original) ? State.Retail : All(e => e.Patched) ? State.Extended : State.Unknown;
    }

    /// <summary>The grass drawn <see cref="Factor"/> times as far. True when the program was changed now, false when it already was (or is not the
    /// program these addresses belong to: then it is left alone and <see cref="Of(string)"/> says Unknown).</summary>
    internal static bool Apply(string clientFolder) => Set(clientFolder, extended: true);

    /// <summary>The 2002 distance back (Remastery switched off, or a grade below 10 chosen).</summary>
    internal static bool Restore(string clientFolder) => Set(clientFolder, extended: false);

    private static bool Set(string clientFolder, bool extended)
    {
        var path = Path.Combine(clientFolder, "ac2client.exe");
        var exe = File.ReadAllBytes(path);
        var state = Of(exe);
        if (state == State.Unknown || state == (extended ? State.Extended : State.Retail)) return false;
        foreach (var (address, original, patched) in Edits(Factor))
            (extended ? patched : original).CopyTo(exe, Offset(exe, address)!.Value);
        var pe = BitConverter.ToInt32(exe, 0x3C);
        var checksumAt = pe + 24 + 64;
        if (BitConverter.ToUInt32(exe, checksumAt) != 0) BitConverter.GetBytes(LargeAddress.Checksum(exe, checksumAt)).CopyTo(exe, checksumAt);
        File.WriteAllBytes(path + ".tmp", exe);
        File.Move(path + ".tmp", path, true);
        return true;
    }

    /// <summary>The file offset of a virtual address, from the program's own section table (null when no section holds it).</summary>
    internal static int? Offset(byte[] exe, uint address)
    {
        if (exe.Length < 0x40 || exe[0] != 'M' || exe[1] != 'Z') return null;
        var pe = BitConverter.ToInt32(exe, 0x3C);
        if (pe <= 0 || pe + 24 > exe.Length || BitConverter.ToUInt32(exe, pe) != 0x00004550) return null;
        var sections = BitConverter.ToUInt16(exe, pe + 6);
        var optionalSize = BitConverter.ToUInt16(exe, pe + 20);
        if (pe + 24 + 32 > exe.Length) return null;
        var imageBase = BitConverter.ToUInt32(exe, pe + 24 + 28);
        var table = pe + 24 + optionalSize;
        for (var i = 0; i < sections; i++)
        {
            var at = table + i * 40;
            if (at + 40 > exe.Length) return null;
            var virtualAddress = BitConverter.ToUInt32(exe, at + 12);
            var rawSize = BitConverter.ToUInt32(exe, at + 16);
            var rawPointer = BitConverter.ToUInt32(exe, at + 20);
            var relative = address - imageBase;
            if (relative >= virtualAddress && relative < virtualAddress + rawSize) return (int)(rawPointer + relative - virtualAddress);
        }
        return null;
    }
}
