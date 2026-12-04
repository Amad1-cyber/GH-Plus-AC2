using AC2RE.Definitions;

namespace MODAC2.Remaster;

/// <summary>
/// "audit-coverage" (Grade 6 planning): which of the game's texture chains the earlier grades enlarge, which they skip and why, and
/// what kinds of record use the ones left over. Reads the installed game (or any client's first, unenlarged levels); writes nothing.
/// </summary>
internal static class CoverageAudit
{
    internal static void Run(string game)
    {
        using var portal = new DatReader(Path.Combine(game, "portal.dat"));
        var materials = MaterialTextures.Read(portal);
        var environment = EnvironmentGrade5.Read(portal, game);
        var counts = new Dictionary<string, int>(); var sizes = new Dictionary<string, long>();
        var left = new Dictionary<uint, (uint Top, uint Width, uint Height, PixelFormat Format)>();
        void Count(string key, long bytes = 0) { counts[key] = counts.GetValueOrDefault(key) + 1; sizes[key] = sizes.GetValueOrDefault(key) + bytes; }
        foreach (var id in portal.dids.Where(d => d.id >> 24 == 0x40).OrderBy(d => d.id))
        {
            try
            {
                using var input = portal.getFileReader(id); var texture = new RenderTexture(input);
                if (input.BaseStream.Position != input.BaseStream.Length) { Count("texture record not understood"); continue; }
                if (texture.textureType != RenderTexture.TextureType.TWO_D) { Count($"not 2D ({texture.textureType})"); continue; }
                var top = texture.levelSurfaceDids.FirstOrDefault(portal.contains);
                if (top == DataId.NULL) { Count("no surface in portal.dat"); continue; }
                using var sr = portal.getFileReader(top); var surface = new RenderSurface(sr);
                var colour = materials.ColourSurfaces.Contains(top.id); var bump = materials.BumpSurfaces.Contains(top.id); var land = environment.Includes(id);
                var size = $"{surface.width}x{surface.height}";
                if (!TextureClarity.Supported(surface)) { Count($"unsupported format {surface.pixelFormat}"); left[id.id] = (top.id, surface.width, surface.height, surface.pixelFormat); continue; }
                if (colour || land)
                {
                    if (surface.width > 512 || surface.height > 512) { Count("colour/landscape: skipped, over 512 px", surface.sourceData.Length); left[id.id] = (top.id, surface.width, surface.height, surface.pixelFormat); }
                    else Count(land ? "landscape/scenery/portal: enlarged" : "colour: enlarged", surface.sourceData.Length);
                }
                else if (bump)
                {
                    if (surface.width > TextureGrade4.LargestSource || surface.height > TextureGrade4.LargestSource) { Count($"bump: skipped, over 256 px ({(environment.Bumps.Contains(id) ? "on landscape, scenery or portals" : "on other things")})", surface.sourceData.Length); left[id.id] = (top.id, surface.width, surface.height, surface.pixelFormat); }
                    else Count("bump: enlarged", surface.sourceData.Length);
                }
                else { Count("not a material's colour or bump map", surface.sourceData.Length); left[id.id] = (top.id, surface.width, surface.height, surface.pixelFormat); }
            }
            catch (Exception e) when (e is InvalidDataException or EndOfStreamException or ArgumentException or IOException) { Count("unreadable"); }
        }
        Console.WriteLine("\nTexture chains (portal.dat, 0x40...):");
        foreach (var (key, n) in counts.OrderByDescending(p => p.Value)) Console.WriteLine($"  {n,6}  {sizes[key] / 1048576.0,8:0.0} MiB  {key}");

        Console.WriteLine($"\nNot enlarged by any grade: {left.Count} chains. By size and format of the top level:");
        foreach (var g in left.Values.GroupBy(v => (Size: $"{v.Width}x{v.Height}", v.Format)).OrderByDescending(g => g.Count()).Take(16))
            Console.WriteLine($"  {g.Count(),6}  {g.Key.Size,-10} {g.Key.Format}");

        // Who refers to the leftovers: any other record whose aligned words name a leftover texture or surface.
        var byTexture = left.ToDictionary(p => p.Key, p => p.Value.Top);
        var surfaceOwner = new Dictionary<uint, uint>(); foreach (var (texture, top) in byTexture) surfaceOwner[top] = texture;
        var users = new Dictionary<string, HashSet<uint>>();
        var scanned = 0;
        foreach (var id in portal.dids.Where(d => d.id >> 24 is not (0x40 or 0x41)))
        {
            var entry = portal.getEntry(id);
            if (entry.size > 4_000_000 || entry.size < 8) continue;
            var raw = portal.readFileBytes(id); scanned++;
            for (var at = 0; at + 4 <= raw.Length; at += 4)
            {
                var word = BitConverter.ToUInt32(raw, at);
                if (word >> 24 is not (0x40 or 0x41)) continue;
                if (!left.ContainsKey(word) && !surfaceOwner.ContainsKey(word)) continue;
                var texture = left.ContainsKey(word) ? word : surfaceOwner[word];
                var kind = $"{id.id >> 24:X2}";
                if (!users.TryGetValue(kind, out var set)) users[kind] = set = [];
                set.Add(texture);
            }
        }
        Console.WriteLine($"\nRecord classes that name those {left.Count} chains ({scanned} records read):");
        foreach (var (kind, set) in users.OrderByDescending(p => p.Value.Count)) Console.WriteLine($"  class 0x{kind}...: {set.Count} chains");
        Console.WriteLine($"  named by no record read: {left.Keys.Count(t => !users.Values.Any(s => s.Contains(t)))} chains");

        // The chains no material uses as colour or bump map, one by one: texture id, top surface, size, format, the classes naming it.
        var loose = new List<string>();
        foreach (var (texture, info) in left.Where(p => !materials.ColourSurfaces.Contains(p.Value.Top) && !materials.BumpSurfaces.Contains(p.Value.Top)).OrderBy(p => p.Key))
        {
            var named = string.Join(",", users.Where(u => u.Value.Contains(texture)).Select(u => "0x" + u.Key));
            loose.Add($"  {texture:X8} surface {info.Top:X8} {info.Width}x{info.Height} {info.Format} named by {(named.Length == 0 ? "-" : named)}");
        }
        Console.WriteLine($"\nChains used by no material as colour or bump map ({loose.Count}):");
        foreach (var line in loose) Console.WriteLine(line);
    }
}
