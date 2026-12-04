using System.Numerics;
using AC2RE.Definitions;
using MODAC2.WorldCraft;

namespace MODAC2.Remaster;

/// <summary>
/// Kingsland's headpieces (0.4.77 "Armor-Ethics", ArmouryCatalog.Headgear) for the Remastery copies: per headpiece a material,
/// modifier, texture and colour strip in its own colours; per (headpiece, body) a helmet mesh shaped round that body's head
/// (HollowCrown.Fits) and the worn look naming it. Shapes are in the head's radius R from its brow (the fit's Z): on the human heads
/// the eyes lie 0.15-0.4R below the brow, the nose tip 0.9R and the chin 1.6R; the hair rises to about 1R above it.
/// </summary>
internal static class Headgear
{
    private const uint BaseMaterial = 0x31000036, BaseModifier = 0x30000035, BaseTexture = 0x4000005D;
    private const int Segments = 32;
    // The colour strip's rows (a vertex's V picks one).
    private const int Open = -1, Slit = 0, Trim = 1, Shade = 2, Main = 3, Bright = 4, Lining = 5, Accent = 6;
    // Tumerok snouts reach 0.45 m forward and would pierce a closed face: their closed helms are open-faced.
    private static readonly uint[] Snouted = [0x1004, 0x2004];

    /// <summary>Room a body's heads need beyond its fit, measured against the portal's heads: Room widens every piece, Nape draws the
    /// back out, Crown raises what is above the brow, Ears cuts holes for the Tumerok male's ears, Circlet widens the native circlets.</summary>
    internal readonly record struct Allowance(float Room = 1, float Nape = 0, float Crown = 1, bool Ears = false, float Circlet = 1);

    private static Allowance AllowanceFor(uint body) => body switch
    {
        0x2001 => new(Room: 1.05f, Circlet: 1.1f),
        0x2002 => new(Nape: .18f),
        0x1004 => new(Crown: 1.2f, Ears: true),
        0x2004 => new(Nape: .1f),
        _ => new(Room: 1), // Not new(), which would zero the struct instead of taking the defaults.
    };

    internal static Dictionary<uint, byte[]> Records(DatReader dat)
    {
        var material = dat.readFileBytes(new(BaseMaterial));
        var modifier = dat.readFileBytes(new(BaseModifier));
        var records = new Dictionary<uint, byte[]>();
        foreach (var item in ArmouryCatalog.Headgear)
        {
            var h = (uint)item.HeadIndex;
            uint ownMaterial = ArmouryCatalog.FirstMaterial + h, ownModifier = ArmouryCatalog.FirstModifier + h;
            uint texture = ArmouryCatalog.FirstTexture + h, surface = ArmouryCatalog.FirstSurface + h;
            var m = (byte[])material.Clone();
            HollowCrown.Substitute(m, BaseMaterial, ownMaterial);
            HollowCrown.Substitute(m, BaseModifier, ownModifier);
            var mod = (byte[])modifier.Clone();
            HollowCrown.Substitute(mod, BaseModifier, ownModifier);
            HollowCrown.Substitute(mod, BaseTexture, texture);
            records[ownMaterial] = m;
            records[ownModifier] = mod;
            records[texture] = HollowCrown.Pack(w => { w.Write(texture); w.Write((uint)RenderTexture.TextureType.TWO_D); w.Write(1); w.Write(surface); });
            records[surface] = Strip(surface, item);
        }
        var natives = new Dictionary<uint, byte[]>();
        foreach (var (item, body, appearance, mesh) in ArmouryCatalog.HeadLooks())
        {
            var native = OrnamentOf(item.Head);
            var ornament = native == 0 ? null : natives.TryGetValue(native, out var bytes) ? bytes : natives[native] = dat.readFileBytes(new DataId(native));
            var shape = Build(item.Head, HollowCrown.Fits.Single(f => f.Body == body), ornament);
            records.Add(mesh, Mesh(mesh, ArmouryCatalog.FirstMaterial + (uint)item.HeadIndex, shape));
            records.Add(appearance, HollowCrown.Worn(appearance, mesh));
        }
        return records;
    }

    /// <summary>Turbine's unused 2002 helmets that crown the crested, winged and horned helms (fitted to the human male head).</summary>
    private static uint OrnamentOf(HeadShape shape) => shape switch
    {
        HeadShape.Crested => 0x06000E44, HeadShape.Winged => 0x06000E42, HeadShape.Horned => 0x06000E46, _ => 0,
    };

    private static byte[] Strip(uint id, ArmouryItem item) => HollowCrown.Pack(w =>
    {
        const int width = 4, height = 8;
        w.Write(id); w.Write(0u); w.Write(width); w.Write(height); w.Write((uint)PixelFormat.X8R8G8B8); w.Write(width * height * 4);
        uint[] rows = [Tone(item.Primary, .12f), Tone(item.Trim, 1), Tone(item.Primary, .8f), Tone(item.Primary, 1), Tone(item.Primary, 1.15f),
            Tone(item.Secondary, .9f), Tone(item.Secondary, 1.05f), Tone(item.Trim, .75f)];
        foreach (var colour in rows)
            for (var x = 0; x < width; x++) w.Write(colour);
    });

    private static uint Tone(uint rgb, float scale)
    {
        uint Channel(int shift) => (uint)Math.Clamp(MathF.Round(((rgb >> shift) & 0xFF) * scale), 0, 255) << shift;
        return 0xFF000000 | Channel(16) | Channel(8) | Channel(0);
    }

    internal static Builder Build(HeadShape shape, HollowCrown.Fit fit, byte[]? ornament)
    {
        var room = AllowanceFor(fit.Body);
        var b = new Builder(fit, room);
        var snouted = Snouted.Contains(fit.Body);
        static bool Face(float degrees, float spread) => MathF.Abs(degrees - 90) < spread;
        static bool Within(float z, float low, float high) => z > low && z < high;
        int Visor(float degrees, float z, int row) =>
            Ear(degrees, z, snouted && Face(degrees, 50) && z < .3f ? Open : Within(z, -.42f, -.12f) && Face(degrees, 55) ? Slit : row);
        int Ear(float degrees, float z, int row) =>
            room.Ears && (degrees < 32 || degrees > 328 || MathF.Abs(degrees - 180) < 32) && Within(z, -1.15f, -.55f) ? Open : row;
        Ring[] Holes(Ring[] rings) => room.Ears ? Cut(rings, -.55f, -1.15f) : rings;
        switch (shape)
        {
            case HeadShape.Coif:
            {
                var rings = Holes(Cut(Refine([.. Dome(1.12f, 1.08f, 0, 6), new(1.12f, -.5f), new(1.06f, -1f, .06f), new(1f, -1.4f, .08f),
                    new(.97f, -1.65f, .1f), new(1.15f, -1.88f), new(1.45f, -2.05f)], .16f), .25f, -1.45f));
                b.Shell(rings, (band, deg, z) => Ear(deg, z, Face(deg, 50) && (snouted ? z < .25f : Within(z, -1.45f, .25f)) ? Open
                    : z < -1.9f ? Trim : band % 2 == 0 ? Main : Shade), Shade);
                break;
            }
            case HeadShape.Hood:
            {
                var rings = Holes(Cut([new(0, 1.22f, Dy: -.4f), new(.55f, 1.15f, Dy: -.33f), new(.9f, .95f, Dy: -.22f), new(1.12f, .6f, Dy: -.12f),
                    new(1.2f, .15f, Dy: -.05f), new(1.2f, -.5f), new(1.14f, -1.15f, .05f), new(1.1f, -1.6f, .08f), new(1.3f, -1.85f), new(1.6f, -2.08f)],
                    .45f, -1.55f));
                b.Shell(rings, (_, deg, z) => Ear(deg, z, Face(deg, 58) && (snouted ? z < .45f : Within(z, -1.55f, .45f)) ? Open
                    : z < -1.9f ? Trim : Main), Lining);
                break;
            }
            case HeadShape.Hat:
            {
                // Crown, hatband (band 6) and brim (bands 7-9, its edge trimmed); the underside and inside in shade.
                Ring[] rings = [new(0, 1.45f), new(.8f, 1.45f), new(.97f, 1.4f), new(1.07f, 1.25f), new(1.12f, .9f), new(1.15f, .45f),
                    new(1.16f, .32f), new(1.16f, .1f), new(1.6f, .05f), new(1.95f, -.03f), new(2.1f, -.1f)];
                b.Shell(rings, (band, _, _) => band <= 1 ? Bright : band is 6 or 9 ? Trim : Main, Shade);
                break;
            }
            case HeadShape.GreatHelm:
            {
                var rings = Holes(Cut([new(0, 1.12f), new(.82f, 1.12f), new(1.06f, 1.05f), new(1.18f, .85f), new(1.2f, .4f, .04f), new(1.2f, -.12f, .06f),
                    new(1.2f, -.42f, .06f), new(1.2f, -.9f, .08f), new(1.18f, -1.4f, .08f), new(1.2f, -1.7f, .07f), new(1.22f, -1.85f, .06f)], .3f));
                b.Shell(rings, (_, deg, z) => Visor(deg, z, z < -1.7f ? Trim : Main), Shade);
                // A cross of trim down the face and over the brow.
                b.Shell(Between(rings, 1f, -.12f), (_, _, _) => Trim, Open, 84, 96, .03f);
                if (!snouted) b.Shell(Between(rings, -.42f, -1.7f), (_, _, _) => Trim, Open, 84, 96, .03f);
                b.Shell(Between(rings, .1f, -.12f), (_, deg, _) => snouted && Face(deg, 50) ? Open : Trim, Open, 35, 145, .03f);
                break;
            }
            case HeadShape.Sallet:
            {
                var rings = Holes(Cut([.. Dome(1.1f, 1.05f, 0, 6), new(1.12f, -.4f, .04f, .2f), new(1.1f, -.75f, .06f, .45f), new(1.12f, -1f, .08f, .65f),
                    new(1.18f, -1.12f, .1f, .75f)], .3f, -.12f, -.42f, -.6f));
                b.Shell(rings, (_, deg, z) => Face(deg, 52) && z < -.6f ? Open : Visor(deg, z, Main), Shade);
                b.Fin(rings, .2f, -.6f, .1f, Trim);
                break;
            }
            case HeadShape.Armet:
            {
                var rings = Holes(Cut([.. Dome(1.1f, 1.05f, 0, 6), new(1.12f, -.12f, .08f), new(1.12f, -.42f, .12f), new(1.08f, -.9f, .14f),
                    new(1f, -1.35f, .12f), new(.95f, -1.62f, .08f), new(1.15f, -1.85f), new(1.4f, -2f)], .3f, -.65f, -.75f, -.85f, -.95f));
                bool Breath(float deg, float z) => (Within(z, -.75f, -.65f) || Within(z, -.95f, -.85f)) && (Within(deg, 60, 76) || Within(deg, 104, 120));
                b.Shell(rings, (_, deg, z) => Visor(deg, z, Breath(deg, z) ? Slit : z < -1.62f ? Trim : Main), Shade);
                b.Fin(rings, .1f, -.8f, .08f, Trim);
                break;
            }
            case HeadShape.CrownedHelm:
            {
                var rings = Holes(Cut([.. Dome(1.1f, 1.05f, 0, 6), new(1.12f, -.4f), new(1.1f, -1f, .04f), new(1.05f, -1.45f, .06f), new(1.15f, -1.7f)],
                    .05f, -1.5f));
                b.Shell(rings, (_, deg, z) => Ear(deg, z, Face(deg, 42) && (snouted ? z < .05f : Within(z, -1.5f, .05f)) ? Open : Main), Shade);
                if (!snouted) b.Shell(Between(rings, .05f, -.95f), (_, _, _) => Trim, Trim, 85, 95, .04f); // The nasal.
                b.Shell([new(1.1f, .3f), new(1.15f, -.05f)], (_, _, _) => Accent, Accent); // The crown, and its points.
                b.Spikes(new(1.1f, .3f), new(1.04f, .75f), 8, 90, 13, Accent);
                break;
            }
            case HeadShape.Crested or HeadShape.Winged or HeadShape.Horned:
            {
                // A skull cap, open over the face below the brow, under the native circlet and its crest, wings or horns.
                var rings = Cut([.. Dome(1.08f, .98f, 0, 6), new(1.1f, -.3f), new(1.08f, -.5f)], -.05f);
                b.Shell(rings, (_, deg, z) => Face(deg, 45) && z < -.05f ? Open : Main, Shade);
                if (ornament is not null) b.Ornament(ornament);
                break;
            }
            default: throw new InvalidDataException($"No headpiece shape {shape}.");
        }
        return b;
    }

    private static byte[] Mesh(uint id, uint material, Builder shape)
    {
        var vertices = shape.Vertices;
        var indices = shape.Indices.ToList();
        if (vertices.Count == 0 || vertices.Count > ushort.MaxValue) throw new InvalidDataException($"Headpiece mesh {id:X8} has {vertices.Count} vertices.");
        // An even triangle count keeps the u16 index list word-aligned, as in the native helmets.
        if (indices.Count / 3 % 2 == 1) indices.AddRange(indices.GetRange(indices.Count - 3, 3));
        var min = vertices.Select(v => v.Position).Aggregate(Vector3.Min);
        var max = vertices.Select(v => v.Position).Aggregate(Vector3.Max);
        var centre = (min + max) / 2;
        var radius = vertices.Max(v => Vector3.Distance(centre, v.Position));
        return HollowCrown.Pack(w =>
        {
            w.Write(id); w.Write((uint)MeshType.Helmet); w.Write(1); w.Write(material);
            w.Write(0x300002D2u); w.Write(vertices.Count); // Native helmet vertex format.
            foreach (var vertex in vertices)
            {
                HollowCrown.Vector(w, vertex.Position); HollowCrown.Vector(w, vertex.Normal);
                w.Write(0xFFFFFFFFu); w.Write(0u);
                var tangent = Vector3.Normalize(Vector3.Cross(MathF.Abs(vertex.Normal.Z) < .9f ? Vector3.UnitZ : Vector3.UnitY, vertex.Normal));
                HollowCrown.Vector(w, tangent); HollowCrown.Vector(w, Vector3.Cross(vertex.Normal, tangent));
                w.Write(.5f); w.Write(vertex.V); w.Write(.5f); w.Write(vertex.V);
            }
            HollowCrown.Vector(w, min); HollowCrown.Vector(w, max); HollowCrown.Vector(w, centre); w.Write(radius);
            w.Write(1); w.Write((uint)DegradeType.NORMAL); w.Write(7); w.Write(1);
            w.Write(0); w.Write(indices.Count);
            foreach (var index in indices) w.Write((ushort)index);
            w.Write(0u); w.Write(0u); w.Write(0u); // Unused tail in the original helmet meshes.
        });
    }

    internal readonly record struct Vertex(Vector3 Position, Vector3 Normal, float V);

    /// <summary>A horizontal outline: its radius (in R; Front and Back draw it out over the face and the nape), height (in R from the
    /// brow) and shift toward the face (in the head's depth).</summary>
    internal readonly record struct Ring(float R, float Z, float Front = 0, float Back = 0, float Dy = 0);

    private static Ring Lerp(Ring a, Ring b, float t) =>
        new(a.R + (b.R - a.R) * t, a.Z + (b.Z - a.Z) * t, a.Front + (b.Front - a.Front) * t, a.Back + (b.Back - a.Back) * t, a.Dy + (b.Dy - a.Dy) * t);

    /// <summary>A quarter ellipse from the apex down to the given radius at the given height.</summary>
    private static IEnumerable<Ring> Dome(float radius, float top, float bottom, int steps) => Enumerable.Range(0, steps + 1).Select(k =>
    {
        var angle = k * MathF.PI / 2 / steps;
        return new Ring(radius * MathF.Sin(angle), bottom + (top - bottom) * MathF.Cos(angle));
    });

    /// <summary>Rings added at these heights, so openings and colours change on a ring.</summary>
    private static Ring[] Cut(Ring[] rings, params float[] heights)
    {
        var list = rings.ToList();
        foreach (var z in heights)
            for (var i = 0; i + 1 < list.Count; i++)
                if (list[i].Z - z > 1e-4f && z - list[i + 1].Z > 1e-4f)
                {
                    list.Insert(i + 1, Lerp(list[i], list[i + 1], (list[i].Z - z) / (list[i].Z - list[i + 1].Z)));
                    break;
                }
        return [.. list];
    }

    private static Ring[] Between(Ring[] rings, float top, float bottom) =>
        Cut(rings, top, bottom).Where(r => r.Z <= top + 1e-4f && r.Z >= bottom - 1e-4f).ToArray();

    /// <summary>Bands no taller than the step (the mail's rows).</summary>
    private static Ring[] Refine(Ring[] rings, float step)
    {
        var list = new List<Ring> { rings[0] };
        for (var i = 1; i < rings.Length; i++)
        {
            var parts = Math.Max(1, (int)MathF.Ceiling(MathF.Abs(rings[i - 1].Z - rings[i].Z) / step));
            for (var k = 1; k <= parts; k++) list.Add(Lerp(rings[i - 1], rings[i], k / (float)parts));
        }
        return [.. list];
    }

    internal sealed class Builder(HollowCrown.Fit fit, Allowance room)
    {
        internal readonly List<Vertex> Vertices = [];
        internal readonly List<int> Indices = [];
        internal float R => (fit.XRadius + fit.YRadius) / 2;
        // Normals point away from a point well below the head's middle, so every shell faces out.
        private Vector3 Core => new(0, fit.Y, fit.Z - 3 * R);

        /// <summary>A point on a ring, with the body's allowance; 0 degrees is +x, 90 the face (+y), 270 the nape.</summary>
        internal Vector3 At(Ring ring, float degrees)
        {
            var angle = degrees * MathF.PI / 180;
            var sin = MathF.Sin(angle);
            var r = ring.R * room.Room * (1 + ring.Front * MathF.Max(0, sin) + (ring.Back + room.Nape) * MathF.Max(0, -sin));
            return new(fit.XRadius * r * MathF.Cos(angle), fit.Y + fit.YRadius * (r * sin + ring.Dy), fit.Z + ring.Z * (ring.Z > 0 ? room.Crown : 1) * R);
        }

        private Vector3 Outward(Vector3 position, Vector3 normal)
        {
            var away = position - Core;
            if (normal.LengthSquared() < 1e-14f) normal = away;
            normal = Vector3.Normalize(normal);
            return Vector3.Dot(normal, away) < 0 ? -normal : normal;
        }

        private int Add(Vector3 position, Vector3 normal, int row)
        {
            Vertices.Add(new(position, normal, (row + .5f) / 8));
            return Vertices.Count - 1;
        }

        /// <summary>Wound as the native meshes are (cross(v1-v0, v2-v0) along the normals); slivers of no area are left out.</summary>
        private void Triangle(int a, int b, int c)
        {
            var (pa, pb, pc) = (Vertices[a].Position, Vertices[b].Position, Vertices[c].Position);
            var cross = Vector3.Cross(pb - pa, pc - pa);
            if (cross.LengthSquared() < 1e-14f) return;
            if (Vector3.Dot(cross, Vertices[a].Normal + Vertices[b].Normal + Vertices[c].Normal) < 0) (b, c) = (c, b);
            Indices.AddRange([a, b, c]);
        }

        private void Quad(int a, int b, int c, int d) { Triangle(a, b, c); Triangle(a, c, d); }

        /// <summary>A surface through the rings (top to bottom), each band and step coloured by row(band, degrees, height) or left open;
        /// inner lines it 3 mm inside. Lift raises it off the rings (a strip laid over the surface, in R).</summary>
        internal void Shell(Ring[] rings, Func<int, float, float, int> row, int inner, float from = 0, float to = 360, float lift = 0)
        {
            var steps = Math.Max(1, (int)MathF.Round((to - from) / 360 * Segments));
            var cache = new Dictionary<(int Ring, int Step, int Row, bool Inside), int>();
            int Point(int i, int j, int r, bool inside)
            {
                if (cache.TryGetValue((i, j, r, inside), out var index)) return index;
                var degrees = from + (to - from) * j / steps;
                var position = At(rings[i], degrees);
                var around = At(rings[i], degrees + .5f) - At(rings[i], degrees - .5f);
                var down = At(rings[Math.Min(i + 1, rings.Length - 1)], degrees) - At(rings[Math.Max(i - 1, 0)], degrees);
                var normal = Outward(position, Vector3.Cross(around, down));
                position += normal * lift * R;
                if (inside) { position -= normal * .003f; normal = -normal; }
                return cache[(i, j, r, inside)] = Add(position, normal, r);
            }
            for (var i = 0; i + 1 < rings.Length; i++)
                for (var j = 0; j < steps; j++)
                {
                    var r = row(i, from + (to - from) * (j + .5f) / steps, (rings[i].Z + rings[i + 1].Z) / 2);
                    if (r == Open) continue;
                    Quad(Point(i, j, r, false), Point(i, j + 1, r, false), Point(i + 1, j + 1, r, false), Point(i + 1, j, r, false));
                    if (inner != Open) Quad(Point(i, j, inner, true), Point(i, j + 1, inner, true), Point(i + 1, j + 1, inner, true), Point(i + 1, j, inner, true));
                }
        }

        /// <summary>A ridge standing on the crown from the brow (front, in R) over the top to the nape (back), at most tall R high.</summary>
        internal void Fin(Ring[] rings, float front, float back, float tall, int row)
        {
            var cut = Cut(rings, front, back);
            var path = cut.Where(r => r.Z >= front - 1e-4f).Reverse().Select(r => At(r, 90))
                .Concat(cut.Where(r => r.Z >= back - 1e-4f).Skip(1).Select(r => At(r, 270))).ToList();
            var along = new float[path.Count];
            for (var k = 1; k < path.Count; k++) along[k] = along[k - 1] + Vector3.Distance(path[k - 1], path[k]);
            var half = .0015f * R / .1185f;
            var (bases, tops, normals) = (new Vector3[path.Count], new Vector3[path.Count], new Vector3[path.Count]);
            for (var k = 0; k < path.Count; k++)
            {
                var tangent = path[Math.Min(k + 1, path.Count - 1)] - path[Math.Max(k - 1, 0)];
                normals[k] = Outward(path[k], new(0, tangent.Z, -tangent.Y));
                bases[k] = path[k] - normals[k] * .002f;
                tops[k] = path[k] + normals[k] * tall * R * MathF.Sin(MathF.PI * along[k] / along[^1]);
            }
            for (var k = 0; k + 1 < path.Count; k++)
            {
                foreach (var side in new[] { 1f, -1f })
                {
                    var x = Vector3.UnitX * side * half;
                    var n = Vector3.UnitX * side;
                    Quad(Add(bases[k] + x, n, row), Add(bases[k + 1] + x, n, row), Add(tops[k + 1] + x, n, row), Add(tops[k] + x, n, row));
                }
                var cap = Vector3.UnitX * half;
                Quad(Add(tops[k] - cap, normals[k], row), Add(tops[k] + cap, normals[k], row),
                    Add(tops[k + 1] + cap, normals[k + 1], row), Add(tops[k + 1] - cap, normals[k + 1], row));
            }
        }

        /// <summary>Points rising from a ring (seen from both sides), the first at the given angle.</summary>
        internal void Spikes(Ring bottom, Ring tip, int count, float first, float halfWidth, int row)
        {
            for (var k = 0; k < count; k++)
            {
                var degrees = first + 360f * k / count;
                var (a, b, c) = (At(bottom, degrees - halfWidth), At(bottom, degrees + halfWidth), At(tip, degrees));
                var outward = Outward(c, Vector3.Cross(b - a, c - a));
                foreach (var normal in new[] { outward, -outward }) Triangle(Add(a, normal, row), Add(b, normal, row), Add(c, normal, row));
            }
        }

        /// <summary>A native helmet (on the human male head) moved to this head: its circlet and cheek guards in trim, what rises above
        /// in the accent colour. Its back is drawn out a fifth, as on the native heads the circlet's back sinks 12 mm into the nape.</summary>
        internal void Ornament(byte[] mesh)
        {
            var male = HollowCrown.Fits.Single(f => f.Body == 0x1001);
            var maleR = (male.XRadius + male.YRadius) / 2;
            uint U(int word) => BitConverter.ToUInt32(mesh, word * 4);
            float F(int word) => BitConverter.ToSingle(mesh, word * 4);
            var at = 3 + (int)U(2);
            if (U(at) != 0x300002D2) throw new InvalidDataException($"Unexpected helmet vertex format {U(at):X8}.");
            var count = (int)U(at + 1);
            at += 2;
            var wide = room.Room * room.Circlet;
            var (points, normals, heights) = (new Vector3[count], new Vector3[count], new float[count]);
            for (var v = 0; v < count; v++, at += 18)
            {
                var p = new Vector3(F(at), F(at + 1), F(at + 2));
                heights[v] = (p.Z - male.Z) / maleR;
                var scale = new Vector3(fit.XRadius / male.XRadius * wide, fit.YRadius / male.YRadius * wide * (p.Y < male.Y ? 1.2f : 1),
                    R / maleR * (p.Z > male.Z ? room.Crown : 1));
                points[v] = new(p.X * scale.X, (p.Y - male.Y) * scale.Y + fit.Y, (p.Z - male.Z) * scale.Z + fit.Z);
                normals[v] = Vector3.Normalize(new Vector3(F(at + 3), F(at + 4), F(at + 5)) / scale);
            }
            at += 10; // Bounds and radius.
            if (U(at) != 1 || U(at + 3) != 1) throw new InvalidDataException("Expected one index list in the native helmet.");
            var indices = (int)U(at + 5);
            var start = (at + 6) * 4;
            if (indices % 3 != 0 || start + indices * 2 > mesh.Length) throw new InvalidDataException("Malformed native helmet indices.");
            var cache = new Dictionary<(int Vertex, int Row), int>();
            for (var t = 0; t < indices; t += 3)
            {
                int[] corner = [BitConverter.ToUInt16(mesh, start + t * 2), BitConverter.ToUInt16(mesh, start + t * 2 + 2), BitConverter.ToUInt16(mesh, start + t * 2 + 4)];
                if (corner.Any(i => i >= count)) throw new InvalidDataException("Native helmet index out of range.");
                var row = corner.Average(i => heights[i]) < .35f ? Trim : Accent;
                int Use(int i) => cache.TryGetValue((i, row), out var index) ? index : cache[(i, row)] = Add(points[i], normals[i], row);
                Triangle(Use(corner[0]), Use(corner[1]), Use(corner[2]));
            }
        }
    }
}
