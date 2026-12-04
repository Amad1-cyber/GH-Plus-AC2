using System.Numerics;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using AC2RE.Definitions;
using MODAC2.WorldCraft;

namespace MODAC2.Remaster;

/// <summary>
/// Remastery Grade 8, the models (2 December 2026, your "next grade of this remastery ... nature, 3D models and enemies beyond
/// textures (new geometry)"): every smooth low-polygon mesh of portal.dat (creatures, people, rocks, trees) is cut once more, each
/// triangle into four, and the new corner points of the long edges are lifted onto the curve the surface was cut from, so a limb
/// or a boulder is rounder against the sky and in the light, not a faceted solid.
/// <list type="bullet">
/// <item>Only the first (nearest) detail level is cut; the farther levels keep their old triangles, which use the old vertices
/// (new ones are added after them), so a model seen from afar is as before and costs no more.</item>
/// <item>No old vertex moves. A new point on an edge is the edge's middle, lifted along the surface normal by at most what the bend
/// between its two faces asks for (about an eighth of the edge's length times the angle between the faces): a flat face stays flat,
/// a hard edge (a box's corner, normals that part ways) and an open border stay exactly as they were, so nothing opens a crack
/// between two parts of one model or between neighbours.</item>
/// <item>Every other vertex quantity (normal, tangents, colours, both texture coordinate pairs, the bones and their weights) is
/// carried to the new points, so a skinned creature moves as before.</item>
/// </list>
/// </summary>
internal static class ModelGrade8
{
    /// <summary>The 16-bit index lists of the 2002 meshes: the most vertices a cut mesh may have.</summary>
    internal const int MaximumVertices = 65000;
    /// <summary>The bend between two faces above which an edge is a corner (about 57 degrees) and is not lifted; below the other the faces are flat.</summary>
    private const float CornerAngle = 1.0f, FlatAngle = 0.05f;
    /// <summary>A mesh is cut only if at least this many tenths of its edges are curved (lifted): 3 of 10.</summary>
    private const int MinimumCurvedTenths = 3;
    private const uint KnownFormatBits = 0x2 | 0x10 | 0x40 | 0x80 | 0xF00 | 0xFF0000 | 0x30000000;

    internal readonly record struct Report(int Edges, int Lifted, float LargestLift);

    /// <summary>The most the records of a portal.dat may add up to: the 2002 archive's 2 GiB offset limit, less its free chain and room for the block links.</summary>
    internal const long RecordBudget = 2_020_000_000;

    internal readonly record struct Result(int Cut, int Left, long Added, bool Already);

    /// <summary>
    /// Grade 8 on a generated Remastery copy: the meshes cut by <see cref="Subdivide"/>, the portal.dat written again (the old meshes
    /// do not stay behind in it: the archive could not hold both) with the creatures and people first if the 2 GiB limit asks for a
    /// choice. Safe to run again: a copy that has it is left alone (its manifest says so).
    /// </summary>
    internal static Result Apply(string directory)
    {
        var manifestPath = Path.Combine(directory, "remaster-grade1.json");
        if (!File.Exists(manifestPath)) throw new InvalidDataException("Choose a generated Remastery client folder.");
        var manifest = JsonNode.Parse(File.ReadAllText(manifestPath))!;
        var archive = manifest["archives"]!.AsArray().Single(a => a!["name"]!.GetValue<string>() == "portal.dat")!;
        if (archive["models"] is { } done) return new(done["cut"]?.GetValue<int>() ?? 0, 0, 0, true);
        var path = Path.Combine(directory, "portal.dat");
        var temporary = path + ".grade8.tmp";
        Result result;
        using (var source = new DatReader(path))
        {
            long total = 0;
            foreach (var id in source.dids) total += source.getEntry(id).size;
            var cuts = new List<(uint Id, byte[] Bytes, long Delta, bool Skinned)>(); var left = 0;
            foreach (var id in source.dids.Where(d => d.id >> 24 == 0x06))
            {
                var raw = source.readFileBytes(id);
                byte[]? cut;
                try { cut = Subdivide(raw, out _, out _); } catch (Exception e) when (e is InvalidDataException or IndexOutOfRangeException or ArgumentException) { cut = null; }
                if (cut is null) { left++; continue; }
                var skinned = ((BitConverter.ToUInt32(raw, (3 + (int)BitConverter.ToUInt32(raw, 8)) * 4) >> 16) & 0xFF) != 0;
                cuts.Add((id.id, cut, cut.Length - raw.Length, skinned));
            }
            // Creatures and people (skinned meshes) first, then the smaller ones, while the archive has room.
            var chosen = new Dictionary<uint, byte[]>(); long added = 0;
            foreach (var cut in cuts.OrderByDescending(c => c.Skinned).ThenBy(c => c.Bytes.Length))
            {
                if (total + added + cut.Delta > RecordBudget) { left++; continue; }
                chosen[cut.Id] = cut.Bytes; added += cut.Delta;
            }
            if (chosen.Count == 0) return new(0, left, 0, false);
            using (var writer = new NativeDatWriter(temporary, source))
            {
                foreach (var id in source.dids.OrderBy(d => d.id)) writer.Add(id.id, chosen.GetValueOrDefault(id.id) ?? source.readFileBytes(id), source.getEntry(id).date);
                writer.Complete();
            }
            using var verify = new DatReader(temporary);
            if (!source.dids.ToHashSet().SetEquals(verify.dids)) throw new InvalidDataException("The Grade 8 archive lost records.");
            foreach (var (id, bytes) in chosen)
                if (!verify.readFileBytes(new DataId(id)).SequenceEqual(bytes)) throw new InvalidDataException($"The Grade 8 mesh {id:X8} did not round-trip through the DAT archive.");
            var sample = 0;
            foreach (var id in source.dids.Where(d => !chosen.ContainsKey(d.id)))
                if (sample++ % 97 == 0 && !verify.readFileBytes(id).SequenceEqual(source.readFileBytes(id))) throw new InvalidDataException($"The Grade 8 archive changed record {id.id:X8}.");
            archive["models"] = new JsonObject { ["cut"] = chosen.Count, ["left"] = left, ["addedBytes"] = added, ["kind"] = "subdivision with lifted edges (ModelGrade8)" };
            result = new(chosen.Count, left, added, false);
        }
        using (var stream = File.OpenRead(temporary)) archive["outputSha256"] = Convert.ToHexString(SHA256.HashData(stream));
        File.WriteAllText(manifestPath + ".tmp", manifest.ToJsonString(CraftDocument.Json));
        File.Move(temporary, path, overwrite: true);
        File.Move(manifestPath + ".tmp", manifestPath, overwrite: true);
        return result;
    }

    /// <summary>
    /// "preview-models GAME OUT.png [mesh ids in hex]": the meshes drawn flat-lit from the front-left, each as it is (top row) and cut (bottom row),
    /// to judge the cut by eye. With no ids, a spread of cut meshes is chosen (people, creatures, rocks and trees).
    /// </summary>
    internal static int Preview(string game, string output, IEnumerable<uint> chosen)
    {
        using var portal = new DatReader(Path.Combine(game, "portal.dat"));
        var ids = chosen.ToList();
        if (ids.Count == 0 && Environment.GetEnvironmentVariable("G8_PEOPLE") == "1")
        {
            // The people's own parts (the first of each kind of body part), for a close look at what players see most.
            foreach (var type in new[] { MeshType.UpperBody, MeshType.LowerBody, MeshType.Head, MeshType.Hands, MeshType.Feet })
                foreach (var id in portal.dids.Where(d => d.id >> 24 == 0x06))
                {
                    var raw = portal.readFileBytes(id);
                    if (BitConverter.ToUInt32(raw, 4) != (uint)type) continue;
                    if (ids.Count(i => BitConverter.ToUInt32(portal.readFileBytes(new DataId(i)), 4) == (uint)type) >= 2) break;
                    ids.Add(id.id);
                }
        }
        if (ids.Count == 0)
        {
            var candidates = new List<(uint Id, bool Skinned, int Triangles, int Lifted)>();
            foreach (var id in portal.dids.Where(d => d.id >> 24 == 0x06))
            {
                var raw = portal.readFileBytes(id);
                var cut = Subdivide(raw, out _, out var report);
                if (cut is null || report.Lifted < 40) continue;
                var triangles = (int)(report.Edges * 2 / 3 / 1.5);
                var skinned = ((BitConverter.ToUInt32(raw, (3 + (int)BitConverter.ToUInt32(raw, 8)) * 4) >> 16) & 0xFF) != 0;
                if (triangles is >= 150 and <= 2500) candidates.Add((id.id, skinned, triangles, report.Lifted));
            }
            var skinnedOnes = candidates.Where(c => c.Skinned).ToList(); var staticOnes = candidates.Where(c => !c.Skinned).ToList();
            ids.AddRange(Enumerable.Range(0, 5).Select(i => skinnedOnes.Count == 0 ? 0u : skinnedOnes[i * Math.Max(1, skinnedOnes.Count / 5)].Id).Where(i => i != 0));
            ids.AddRange(Enumerable.Range(0, 7).Select(i => staticOnes.Count == 0 ? 0u : staticOnes[i * Math.Max(1, staticOnes.Count / 7)].Id).Where(i => i != 0));
        }
        const int Cell = 300;
        using var sheet = new System.Drawing.Bitmap(Cell * ids.Count, Cell * 2 + 16, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using (var g = System.Drawing.Graphics.FromImage(sheet)) g.Clear(System.Drawing.Color.FromArgb(32, 34, 44));
        for (var column = 0; column < ids.Count; column++)
        {
            var raw = portal.readFileBytes(new DataId(ids[column]));
            var cut = Subdivide(raw, out var reason, out var report);
            foreach (var (row, bytes) in new[] { (0, raw), (1, cut ?? raw) })
            {
                var image = Rasterize(bytes, Cell);
                for (var y = 0; y < Cell; y++) for (var x = 0; x < Cell; x++) sheet.SetPixel(column * Cell + x, row * (Cell + 16) + y, System.Drawing.Color.FromArgb(image[y * Cell + x]));
            }
            using var g2 = System.Drawing.Graphics.FromImage(sheet);
            g2.DrawString($"{ids[column]:X8} {(cut is null ? "not cut: " + reason : $"lifted {report.Lifted}/{report.Edges}")}", new System.Drawing.Font("Consolas", 8), System.Drawing.Brushes.White, column * Cell + 2, Cell + 1);
        }
        sheet.Save(output);
        Console.WriteLine($"preview-models: {ids.Count} meshes -> {output} ({string.Join(' ', ids.Select(i => i.ToString("X8")))})");
        return 0;
    }

    /// <summary>A mesh's first detail level drawn flat-lit (a depth buffer, smooth vertex normals), seen from the front-left and a little above.</summary>
    private static int[] Rasterize(byte[] mesh, int size)
    {
        var pixels = new int[size * size]; Array.Fill(pixels, unchecked((int)0xFF20222C));
        using var read = new AC2Reader(new MemoryStream(mesh)); read.ReadDataId();
        var parsed = new CStaticMesh(read);
        var f = parsed.vertexArray.vertexFormat; var data = parsed.vertexArray.vertexData; var stride = (int)f.vertexSize;
        var count = data.Length / stride;
        Vector3 At(int v, uint offset) => new(BitConverter.ToSingle(data, v * stride + (int)offset), BitConverter.ToSingle(data, v * stride + (int)offset + 4), BitConverter.ToSingle(data, v * stride + (int)offset + 8));
        // Z is up in these meshes (their people stand along Z); look from the front-left, 15 degrees above the horizon.
        var yaw = 0.6f; var pitch = 0.26f;
        var rotation = Matrix4x4.CreateRotationZ(yaw) * Matrix4x4.CreateRotationX(-pitch - MathF.PI / 2);
        var projected = new Vector3[count]; var normals = new Vector3[count];
        for (var v = 0; v < count; v++) { projected[v] = Vector3.Transform(At(v, f.offsetOrigin), rotation); normals[v] = Vector3.TransformNormal(At(v, f.offsetNormal), rotation); }
        var min = projected.Aggregate(Vector3.Min); var max = projected.Aggregate(Vector3.Max);
        var scale = (size - 20) / Math.Max(max.X - min.X, max.Y - min.Y); var centre = (min + max) / 2;
        var depth = new float[size * size]; Array.Fill(depth, float.MaxValue);
        var light = Vector3.Normalize(new Vector3(-.4f, .6f, -.7f)); // toward the viewer (the view looks along +Z after the rotation)
        foreach (var fragment in parsed.geometry.degrades[0].materials)
            for (var i = 0; i + 2 < fragment.indices.Count; i += 3)
            {
                int a = fragment.indices[i], b = fragment.indices[i + 1], c = fragment.indices[i + 2];
                Vector2 S(int v) => new(size / 2 + (projected[v].X - centre.X) * scale, size / 2 - (projected[v].Y - centre.Y) * scale);
                var (pa, pb, pc) = (S(a), S(b), S(c));
                var area = (pb.X - pa.X) * (pc.Y - pa.Y) - (pc.X - pa.X) * (pb.Y - pa.Y);
                if (MathF.Abs(area) < 1e-4f) continue;
                for (var y = (int)MathF.Max(0, MathF.Min(pa.Y, MathF.Min(pb.Y, pc.Y))); y <= (int)MathF.Min(size - 1, MathF.Max(pa.Y, MathF.Max(pb.Y, pc.Y))); y++)
                    for (var x = (int)MathF.Max(0, MathF.Min(pa.X, MathF.Min(pb.X, pc.X))); x <= (int)MathF.Min(size - 1, MathF.Max(pa.X, MathF.Max(pb.X, pc.X))); x++)
                    {
                        float w0 = ((pb.X - x) * (pc.Y - y) - (pc.X - x) * (pb.Y - y)) / area, w1 = ((pc.X - x) * (pa.Y - y) - (pa.X - x) * (pc.Y - y)) / area, w2 = 1 - w0 - w1;
                        if (w0 < 0 || w1 < 0 || w2 < 0) continue;
                        var z = w0 * projected[a].Z + w1 * projected[b].Z + w2 * projected[c].Z;
                        if (z >= depth[y * size + x]) continue;
                        depth[y * size + x] = z;
                        var n = Unit(w0 * normals[a] + w1 * normals[b] + w2 * normals[c]);
                        var lit = Math.Clamp(Math.Abs(Vector3.Dot(n, light)) * .8f + .2f, 0, 1); // two-sided
                        var level = (int)(60 + 180 * lit);
                        pixels[y * size + x] = unchecked((int)(0xFF000000u | (uint)(level << 16) | (uint)(level * 15 / 16 << 8) | (uint)(level * 3 / 4)));
                    }
            }
        return pixels;
    }

    /// <summary>A vector made unit length; a zero (or not finite) one stays zero, never NaN.</summary>
    private static Vector3 Unit(Vector3 v) => v.LengthSquared() > 1e-12f && float.IsFinite(v.LengthSquared()) ? Vector3.Normalize(v) : Vector3.Zero;

    /// <summary>The cut mesh, or null when the mesh is left as it is (and why, in <paramref name="reason"/>).</summary>
    internal static byte[]? Subdivide(byte[] mesh, out string reason, out Report report)
    {
        report = default; reason = "";
        uint U(int word) => BitConverter.ToUInt32(mesh, word * 4);
        if (mesh.Length < 64) { reason = "short"; return null; }
        var meshType = U(1);
        if (meshType == (uint)MeshType.Helmet) { reason = "helmet"; return null; } // the armoury's headgear is built from these (Headgear.cs)
        var at = 3 + (int)U(2);
        var format = new VertexFormatInfo(U(at));
        if ((format.format & ~KnownFormatBits) != 0 || (format.format & 0x10) == 0 || !format.hasOrigin || format.numWeights != 0) { reason = "format"; return null; }
        var size = (int)format.vertexSize;
        var count = (int)U(at + 1);
        var dataStart = (at + 2) * 4;
        var dataEnd = dataStart + count * size;
        var padded = (dataEnd + 3) & ~3;
        var boundsStart = padded;
        var degradeStart = boundsStart + 40;
        if (count == 0 || degradeStart + 4 > mesh.Length) { reason = "short"; return null; }
        var cursor = degradeStart;
        int Word() { var v = BitConverter.ToInt32(mesh, cursor); cursor += 4; return v; }
        var degrades = Word();
        if (degrades < 1 || degrades > 8) { reason = "degrades"; return null; }
        var lists = new List<(uint Type, uint Detail, List<(uint Material, ushort[] Indices)> Fragments)>();
        for (var d = 0; d < degrades; d++)
        {
            var type = (uint)Word(); var detail = (uint)Word(); var fragmentCount = Word();
            if (fragmentCount < 0 || fragmentCount > 256) { reason = "fragments"; return null; }
            var fragments = new List<(uint, ushort[])>();
            for (var f = 0; f < fragmentCount; f++)
            {
                var material = (uint)Word(); var indexCount = Word();
                if (indexCount < 0 || cursor + indexCount * 2 > mesh.Length) { reason = "indices"; return null; }
                var indices = new ushort[indexCount];
                Buffer.BlockCopy(mesh, cursor, indices, 0, indexCount * 2);
                cursor += indexCount * 2; cursor = (cursor + 3) & ~3;
                fragments.Add((material, indices));
            }
            lists.Add((type, detail, fragments));
        }
        var tailStart = cursor;
        if (lists[0].Type != (uint)DegradeType.NORMAL) { reason = "billboard"; return null; }
        if (lists[0].Fragments.Any(f => f.Indices.Length % 3 != 0 || f.Indices.Any(i => i >= count))) { reason = "indices"; return null; }
        var triangles = lists[0].Fragments.Sum(f => f.Indices.Length) / 3;
        if (triangles == 0) { reason = "no triangles"; return null; }

        var vertices = new List<byte[]>(count * 2);
        for (var v = 0; v < count; v++) vertices.Add(mesh.AsSpan(dataStart + v * size, size).ToArray());
        Vector3 Get(byte[] vertex, uint offset) => new(BitConverter.ToSingle(vertex, (int)offset), BitConverter.ToSingle(vertex, (int)offset + 4), BitConverter.ToSingle(vertex, (int)offset + 8));
        void Set(byte[] vertex, uint offset, Vector3 value)
        {
            BitConverter.TryWriteBytes(vertex.AsSpan((int)offset), value.X); BitConverter.TryWriteBytes(vertex.AsSpan((int)offset + 4), value.Y); BitConverter.TryWriteBytes(vertex.AsSpan((int)offset + 8), value.Z);
        }
        var position = new Vector3[count]; var normal = new Vector3[count];
        for (var v = 0; v < count; v++)
        {
            position[v] = Get(vertices[v], format.offsetOrigin); normal[v] = Get(vertices[v], format.offsetNormal);
            if (!float.IsFinite(position[v].X + position[v].Y + position[v].Z) || !float.IsFinite(normal[v].X + normal[v].Y + normal[v].Z)) { reason = "not finite"; return null; }
        }
        // Vertices at one place (the same point with another normal or texture coordinate) are one corner of the surface.
        var weldOf = new int[count]; var welds = new Dictionary<(int, int, int), int>();
        for (var v = 0; v < count; v++)
        {
            var key = ((int)MathF.Round(position[v].X * 1000), (int)MathF.Round(position[v].Y * 1000), (int)MathF.Round(position[v].Z * 1000));
            if (!welds.TryGetValue(key, out var w)) welds[key] = w = welds.Count;
            weldOf[v] = w;
        }
        var weldNormal = new Vector3[welds.Count];
        for (var v = 0; v < count; v++) weldNormal[weldOf[v]] += normal[v];
        var weldPosition = new Vector3[welds.Count];
        for (var v = 0; v < count; v++) weldPosition[weldOf[v]] = position[v];

        // The faces on each welded edge: the cut lifts an edge only if exactly two faces meet there.
        var faceNormals = new Dictionary<(int, int), List<Vector3>>();
        var vertexEdges = new List<(int A, int B)>(); var seen = new HashSet<(int, int)>();
        foreach (var (_, indices) in lists[0].Fragments)
            for (var i = 0; i < indices.Length; i += 3)
            {
                int a = indices[i], b = indices[i + 1], c = indices[i + 2];
                var cross = Vector3.Cross(position[b] - position[a], position[c] - position[a]);
                var area = cross.Length();
                var face = area > 1e-12f ? cross / area : Vector3.Zero;
                foreach (var (p, q) in new[] { (a, b), (b, c), (c, a) })
                {
                    var key = (Math.Min(p, q), Math.Max(p, q));
                    if (seen.Add(key)) vertexEdges.Add(key);
                    var weld = (Math.Min(weldOf[p], weldOf[q]), Math.Max(weldOf[p], weldOf[q]));
                    if (!faceNormals.TryGetValue(weld, out var list)) faceNormals[weld] = list = [];
                    list.Add(face);
                }
            }
        if (count + vertexEdges.Count > MaximumVertices) { reason = "too many vertices"; return null; }

        var middle = new Dictionary<(int, int), int>(); int lifted = 0; var largest = 0f;
        foreach (var (a, b) in vertexEdges)
        {
            var va = vertices[a]; var vb = vertices[b];
            var mid = new byte[size];
            // Everything the vertices carry, halfway: floats and bytes by their formats.
            Blend(mid, va, vb, format, Get, Set);
            var centre = (position[a] + position[b]) / 2;
            var p = centre;
            var weld = (Math.Min(weldOf[a], weldOf[b]), Math.Max(weldOf[a], weldOf[b]));
            if (weld.Item1 != weld.Item2 && faceNormals.TryGetValue(weld, out var faces) && faces.Count == 2 && faces[0] != Vector3.Zero && faces[1] != Vector3.Zero)
            {
                var angle = MathF.Acos(Math.Clamp(Vector3.Dot(faces[0], faces[1]), -1f, 1f));
                var na = Unit(weldNormal[weldOf[a]]); var nb = Unit(weldNormal[weldOf[b]]);
                // The normals at both ends must agree with the welded corner's (else this is a hard edge) and with the faces.
                var smooth = Vector3.Dot(Unit(normal[a]), na) > .9f && Vector3.Dot(Unit(normal[b]), nb) > .9f;
                if (smooth && angle is > FlatAngle and < CornerAngle)
                {
                    // Phong tessellation: the edge's middle laid on each end's tangent plane, the two averaged; the lift is
                    // measured along the mean normal and held to what the bend between the faces asks for.
                    var (low, high) = weldOf[a] < weldOf[b] ? (weldOf[a], weldOf[b]) : (weldOf[b], weldOf[a]); // the same points whichever side asks
                    var (pl, ph) = (weldPosition[low], weldPosition[high]);
                    var (nl, nh) = (Unit(weldNormal[low]), Unit(weldNormal[high]));
                    var m = (pl + ph) / 2;
                    var onLow = m - Vector3.Dot(m - pl, nl) * nl; var onHigh = m - Vector3.Dot(m - ph, nh) * nh;
                    var mean = Unit(nl + nh);
                    var lift = Vector3.Dot((onLow + onHigh) / 2 - m, mean);
                    var limit = (ph - pl).Length() * angle / 8;
                    lift = Math.Clamp(lift, -limit, limit);
                    if (float.IsFinite(lift) && mean != Vector3.Zero && lift != 0) { p = m + mean * lift; lifted++; largest = Math.Max(largest, MathF.Abs(lift) / (ph - pl).Length()); }
                }
            }
            Set(mid, format.offsetOrigin, p);
            middle[(a, b)] = vertices.Count; vertices.Add(mid);
        }
        // A mesh whose edges are mostly flat or hard (a hut, a wall, a crate, the cards a tree's leaves are drawn on) gains nothing from the
        // cut and would only grow the archive: left as it is.
        if (lifted * 10 < vertexEdges.Count * MinimumCurvedTenths) { reason = "flat"; return null; }
        int Mid(int a, int b) => middle[(Math.Min(a, b), Math.Max(a, b))];

        var cut = new List<(uint Material, ushort[] Indices)>();
        foreach (var (material, indices) in lists[0].Fragments)
        {
            var output = new List<ushort>(indices.Length * 4);
            for (var i = 0; i < indices.Length; i += 3)
            {
                int a = indices[i], b = indices[i + 1], c = indices[i + 2];
                int ab = Mid(a, b), bc = Mid(b, c), ca = Mid(c, a);
                foreach (var t in new[] { (a, ab, ca), (ab, b, bc), (ca, bc, c), (ab, bc, ca) }) { output.Add((ushort)t.Item1); output.Add((ushort)t.Item2); output.Add((ushort)t.Item3); }
            }
            cut.Add((material, [.. output]));
        }
        lists[0] = (lists[0].Type, lists[0].Detail, cut);

        // The bounds: the old box and sphere, grown to hold the lifted points.
        var minimum = new Vector3(BitConverter.ToSingle(mesh, boundsStart), BitConverter.ToSingle(mesh, boundsStart + 4), BitConverter.ToSingle(mesh, boundsStart + 8));
        var maximum = new Vector3(BitConverter.ToSingle(mesh, boundsStart + 12), BitConverter.ToSingle(mesh, boundsStart + 16), BitConverter.ToSingle(mesh, boundsStart + 20));
        var sphereCentre = new Vector3(BitConverter.ToSingle(mesh, boundsStart + 24), BitConverter.ToSingle(mesh, boundsStart + 28), BitConverter.ToSingle(mesh, boundsStart + 32));
        var radius = BitConverter.ToSingle(mesh, boundsStart + 36);
        for (var v = count; v < vertices.Count; v++)
        {
            var p = Get(vertices[v], format.offsetOrigin);
            minimum = Vector3.Min(minimum, p); maximum = Vector3.Max(maximum, p);
            if (float.IsFinite(radius)) radius = Math.Max(radius, Vector3.Distance(sphereCentre, p)); // a few native meshes have no sphere (NaN): kept so
        }
        report = new(vertexEdges.Count, lifted, largest);
        return HollowCrown.Pack(w =>
        {
            w.Write(mesh.AsSpan(0, at * 4));
            w.Write(U(at)); w.Write(vertices.Count);
            foreach (var vertex in vertices) w.Write(vertex);
            while (w.BaseStream.Position % 4 != 0) w.Write((byte)0);
            HollowCrown.Vector(w, minimum); HollowCrown.Vector(w, maximum); HollowCrown.Vector(w, sphereCentre); w.Write(radius);
            w.Write(lists.Count);
            foreach (var (type, detail, fragments) in lists)
            {
                w.Write(type); w.Write(detail); w.Write(fragments.Count);
                foreach (var (material, indices) in fragments)
                {
                    w.Write(material); w.Write(indices.Length);
                    foreach (var index in indices) w.Write(index);
                    while (w.BaseStream.Position % 4 != 0) w.Write((byte)0);
                }
            }
            w.Write(mesh.AsSpan(tailStart));
        });
    }

    /// <summary>"audit-models" (Grade 8 planning): cuts every mesh of a game's portal.dat in memory, reads each result back as the game
    /// would, and reports what was cut, what was left and why, the archive's growth and the largest lift. Writes nothing.</summary>
    internal static int Audit(string game)
    {
        using var portal = new DatReader(Path.Combine(game, "portal.dat"));
        var reasons = new Dictionary<string, int>(); long before = 0, after = 0; int cutCount = 0, bad = 0, edges = 0, lifted = 0; var largest = 0f;
        foreach (var id in portal.dids.Where(d => d.id >> 24 == 0x06))
        {
            var raw = portal.readFileBytes(id);
            byte[]? result;
            try { result = Subdivide(raw, out var reason, out var report); if (result is null) { reasons[reason] = reasons.GetValueOrDefault(reason) + 1; continue; } edges += report.Edges; lifted += report.Lifted; largest = Math.Max(largest, report.LargestLift); }
            catch (Exception e) { reasons["exception " + e.GetType().Name] = reasons.GetValueOrDefault("exception " + e.GetType().Name) + 1; continue; }
            try
            {
                using var read = new AC2Reader(new MemoryStream(result)); read.ReadDataId();
                var again = new CStaticMesh(read);
                var vertexCount = again.vertexArray.vertexData.Length / (int)again.vertexArray.vertexFormat.vertexSize;
                var okay = read.BaseStream.Position <= result.Length && again.geometry.degrades.All(d => d.materials.All(m => m.indices.All(i => i < vertexCount) && m.indices.Count % 3 == 0)) &&
                           again.boundingSphere.radius > 0 && again.geometry.degrades.Count > 0;
                using var old = new AC2Reader(new MemoryStream(raw)); old.ReadDataId(); var was = new CStaticMesh(old);
                var formatNow = again.vertexArray.vertexFormat;
                for (var v = 0; v < vertexCount && okay; v++)
                {
                    var o = v * (int)formatNow.vertexSize;
                    okay &= float.IsFinite(BitConverter.ToSingle(again.vertexArray.vertexData, o) + BitConverter.ToSingle(again.vertexArray.vertexData, o + 4) + BitConverter.ToSingle(again.vertexArray.vertexData, o + 8) +
                                           BitConverter.ToSingle(again.vertexArray.vertexData, o + (int)formatNow.offsetNormal) + BitConverter.ToSingle(again.vertexArray.vertexData, o + (int)formatNow.offsetNormal + 4));
                }
                okay |= !float.IsFinite(was.boundingSphere.radius) && float.IsNaN(again.boundingSphere.radius) && again.geometry.degrades.Count > 0; // the native sphere was NaN too
                okay &= was.geometry.degrades.Count == again.geometry.degrades.Count && was.materialInstanceDids.SequenceEqual(again.materialInstanceDids) &&
                        again.geometry.degrades[0].materials.Sum(m => m.indices.Count) == was.geometry.degrades[0].materials.Sum(m => m.indices.Count) * 4;
                for (var d = 1; d < was.geometry.degrades.Count; d++) okay &= was.geometry.degrades[d].materials.Zip(again.geometry.degrades[d].materials).All(p => p.First.indices.SequenceEqual(p.Second.indices));
                if (!okay)
                {
                    bad++;
                    Console.WriteLine($"  {id.id:X8}: reads back wrong (position {read.BaseStream.Position} of {result.Length}; radius {again.boundingSphere.radius}; degrades {was.geometry.degrades.Count}/{again.geometry.degrades.Count}; " +
                                      $"triangles {was.geometry.degrades[0].materials.Sum(m => m.indices.Count) / 3} -> {again.geometry.degrades[0].materials.Sum(m => m.indices.Count) / 3}; vertices {vertexCount}; " +
                                      $"indices in range {again.geometry.degrades.All(d => d.materials.All(m => m.indices.All(i => i < vertexCount)))}; materials same {was.materialInstanceDids.SequenceEqual(again.materialInstanceDids)})");
                    continue;
                }
            }
            catch (Exception e) { bad++; Console.WriteLine($"  {id.id:X8}: does not read back: {e.Message}"); continue; }
            cutCount++; before += raw.Length; after += result.Length;
        }
        Console.WriteLine($"cut {cutCount} meshes ({before / 1048576.0:0.0} -> {after / 1048576.0:0.0} MiB, +{(after - before) / 1048576.0:0.0} MiB); {edges} edges, {lifted} lifted, the largest lift {largest:P1} of its edge; {bad} meshes read back wrong");
        foreach (var (reason, n) in reasons.OrderByDescending(p => p.Value)) Console.WriteLine($"  left as they are: {n,5}  {reason}");
        return bad == 0 ? 0 : 1;
    }

    /// <summary>A vertex halfway between two: positions and texture coordinates averaged, normals and tangents averaged and made
    /// unit, colours averaged by channel, a bone's weight carried from the end that holds it more.</summary>
    private static void Blend(byte[] mid, byte[] a, byte[] b, VertexFormatInfo f, Func<byte[], uint, Vector3> get, Action<byte[], uint, Vector3> set)
    {
        a.CopyTo(mid, 0);
        set(mid, f.offsetOrigin, (get(a, f.offsetOrigin) + get(b, f.offsetOrigin)) / 2);
        set(mid, f.offsetNormal, Unit(get(a, f.offsetNormal) + get(b, f.offsetNormal)));
        if ((f.format & 0x10000000) != 0) set(mid, f.offsetVectorS, Unit(get(a, f.offsetVectorS) + get(b, f.offsetVectorS)));
        if ((f.format & 0x20000000) != 0) set(mid, f.offsetVectorT, Unit(get(a, f.offsetVectorT) + get(b, f.offsetVectorT)));
        foreach (var offset in new[] { f.offsetDiffuseColor, f.offsetSpecularColor }.Where((_, i) => (f.format & (i == 0 ? 0x40u : 0x80u)) != 0))
            for (var c = 0; c < 4; c++) mid[offset + c] = (byte)((a[offset + c] + b[offset + c] + 1) / 2);
        foreach (var offset in f.offsetTexCoordPairs)
            for (var c = 0; c < 2; c++) BitConverter.TryWriteBytes(mid.AsSpan((int)offset + c * 4), (BitConverter.ToSingle(a, (int)offset + c * 4) + BitConverter.ToSingle(b, (int)offset + c * 4)) / 2);
        if (f.numMatrices > 0)
        {
            // The bones: both ends' influences together, the heaviest kept as many as the format has slots, the weights made one.
            var influence = new Dictionary<byte, float>();
            foreach (var end in new[] { a, b })
                for (var m = 0; m < f.numMatrices; m++)
                {
                    var weight = BitConverter.ToSingle(end, (int)f.offsetMatrixWeights + m * 4);
                    if (weight > 0) influence[end[f.offsetMatrices + m]] = influence.GetValueOrDefault(end[f.offsetMatrices + m]) + weight / 2;
                }
            var kept = influence.OrderByDescending(p => p.Value).ThenBy(p => p.Key).Take((int)f.numMatrices).ToList();
            var total = kept.Sum(p => p.Value);
            for (var m = 0; m < f.numMatrices; m++)
            {
                var entry = m < kept.Count ? kept[m] : default;
                mid[f.offsetMatrices + m] = m < kept.Count ? entry.Key : a[f.offsetMatrices + m];
                BitConverter.TryWriteBytes(mid.AsSpan((int)f.offsetMatrixWeights + m * 4), m < kept.Count && total > 0 ? entry.Value / total : 0f);
            }
        }
    }
}
