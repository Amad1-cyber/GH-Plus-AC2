namespace MODAC2.WorldCraft;

public static class ClientArchiveCheck
{
    public static void Verify(string game, Action<int, string>? progress = null)
    {
        var files = new[] { "portal.dat", "cell_1.dat", "local_English.dat" };
        progress?.Invoke(1, "Opening native client archives");
        for (var i = 0; i < files.Length; i++)
        {
            using var stream = new FileStream(Path.Combine(game, files[i]), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var r = new BinaryReader(stream); stream.Position = 300;
            if (r.ReadUInt32() != 0x5442) throw new InvalidDataException($"{files[i]} has an invalid DAT header.");
            var block = r.ReadUInt32(); var length = r.ReadUInt32(); stream.Position = 332; var root = r.ReadUInt32();
            if (length != stream.Length || block is < 256 or > 65536) throw new InvalidDataException($"{files[i]} is incomplete.");
            var pending = new Queue<uint>(); var seen = new HashSet<uint>(); pending.Enqueue(root);
            while (pending.TryDequeue(out var node))
            {
                if (!seen.Add(node)) throw new InvalidDataException($"{files[i]} has a cyclic native B-tree.");
                var data = new byte[0x4CC]; var at = node; var done = 0;
                while (done < data.Length)
                {
                    // A node whose block chain ends before 0x4CC bytes is how the installed 2002 archives themselves are written
                    // (its unused tail has no block; 0.4.38 refused the original game's own portal.dat for it): the rest reads
                    // as zeros. A block outside the file is real damage.
                    if (at == 0) break;
                    if ((ulong)at + block > (ulong)length) throw new InvalidDataException($"{files[i]} has a B-tree node outside the file. Repair this Remastery client.");
                    stream.Position = at; var next = r.ReadUInt32();
                    if ((next & 0x80000000) != 0) throw new InvalidDataException($"{files[i]} has a free block in its B-tree.");
                    var count = Math.Min(data.Length - done, (int)block - 4); stream.ReadExactly(data.AsSpan(done, count)); done += count; at = next;
                }
                var entries = BitConverter.ToUInt32(data, 248);
                if (entries > 61) throw new InvalidDataException($"{files[i]} has an invalid native node.");
                for (var child = 0; child <= entries; child++) { var offset = BitConverter.ToUInt32(data, child * 4); if (offset != 0) pending.Enqueue(offset); }
            }
            progress?.Invoke((i + 1) * 100 / files.Length, $"{files[i]}: {seen.Count} full native nodes verified");
        }
    }
}
