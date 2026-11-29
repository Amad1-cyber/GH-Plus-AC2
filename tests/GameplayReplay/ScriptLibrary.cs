using AC2RE.Definitions;

namespace GameplayReplay;

/// <summary>
/// The installed game's own script library (portal.dat record 0x56000005, "WLib"). Its section 6 lists, for every script
/// package, how many words an object of that package has. That is the layout the 2002 game reads, so every script object the
/// server sends must have exactly that many. (Four of the counts are confirmed by requests recorded from the real game: the
/// equip descriptor 18, the equip profile 6, the pack-move descriptor 42, the use-object descriptor 20. The reference projects,
/// written for later clients, have different counts for several packages, which is how the drag-equip bug happened.)
/// </summary>
internal static class ScriptLibrary
{
    private static readonly Dictionary<string, Dictionary<uint, uint>> Cache = new();

    public static Dictionary<uint, uint> Slots(string gameDirectory)
    {
        lock (Cache)
        {
            if (Cache.TryGetValue(gameDirectory, out var known)) return known;
            using var portal = new DatReader(Path.Combine(gameDirectory, "portal.dat"));
            var b = portal.readFileBytes(new DataId(0x56000005));
            uint W(int o) => BitConverter.ToUInt32(b, o);
            if (W(0) != 0x56000005) throw new InvalidDataException("Not the script library.");
            int pos = 12, table = -1;
            while (pos + 8 <= b.Length)
            {
                var kind = W(pos); var size = (int)W(pos + 4);
                if (kind == 6) table = pos + 8;
                pos += 8 + size;
            }
            if (table < 0) throw new InvalidDataException("The script library has no package table.");
            var r = table;
            for (var list = 0; list < 2; list++) { var count = W(r); r += 4; for (var i = 0; i < count; i++) { r += 4 + 4 * (int)W(r); } }
            var packages = (int)W(r); r += 4;
            var slots = new Dictionary<uint, uint>();
            for (var p = 0; p < packages; p++) slots[(uint)p] = W(r + 8 * p);
            return Cache[gameDirectory] = slots;
        }
    }

    /// <summary>
    /// Every script object of a package (not a native object) inside the script calls the server sent: the function, the
    /// package and the word count it was sent with.
    /// </summary>
    public static IEnumerable<(uint Function, uint Package, uint Words)> PackageObjects(IEnumerable<byte[]> messages)
    {
        foreach (var call in Wire.Calls(messages))
        {
            var a = call.Args;
            for (var o = 0; o + 16 <= a.Length; o += 4)
            {
                if (BitConverter.ToUInt32(a, o) != 0x44000100 || BitConverter.ToUInt32(a, o + 4) != 0) continue;
                var kind = BitConverter.ToUInt32(a, o + 8);
                if ((kind & 0xFFFF) != 0 || kind == 0) continue; // a native object (0xFFFFxxxx), not a package
                yield return (call.Function, kind >> 16, BitConverter.ToUInt32(a, o + 12));
            }
        }
    }

    /// <summary>Checks every package object in <paramref name="messages"/> against the installed library.</summary>
    public static void Audit(IEnumerable<byte[]> messages, string? gameDirectory, Action<bool, string> check)
    {
        if (gameDirectory is null) return;
        var slots = Slots(gameDirectory);
        var objects = PackageObjects(messages).ToList();
        var wrong = objects.Where(o => slots.GetValueOrDefault(o.Package, uint.MaxValue) != o.Words).Distinct().ToList();
        var kinds = objects.Select(o => o.Package).Distinct().OrderBy(p => p).ToList();
        check(objects.Count > 0 && wrong.Count == 0,
            $"all {objects.Count} script objects the server sent ({kinds.Count} packages: {string.Join(", ", kinds.Select(k => $"0x{k:X}"))}) have the word count " +
            "the installed 2002 script library gives" +
            (wrong.Count == 0 ? "" : ": WRONG " + string.Join("; ", wrong.Select(w => $"0x{w.Package:X} sent with {w.Words} words in call 0x{w.Function:X8}, the library says {slots.GetValueOrDefault(w.Package, uint.MaxValue)}"))));
    }
}
