using System.Buffers.Binary;
using AC2RE.Definitions;

namespace MODAC2.Remaster;

internal static partial class Meadow
{
    internal const int Grade = 10;
    internal const uint SurfaceDescription = 0x13000000;
    private static readonly Rgb[] GreenBlades = [Rg(58, 88, 20), Rg(72, 102, 24), Rg(88, 118, 30), Rg(104, 134, 36)];

    /// <summary>
    /// The grass grounds painted as one even grass (4 December 2026, your "change terrain of world green grass areas to not have green dark spots"
    /// and "the scene grass areas have yellow spots, remove these"): the meadows, the steppe, the dry meadow and the forest floor. Grade 9 had
    /// painted shrubs, thorn bushes and vines on them (the dark spots) and grain, dead grass and flowers (the yellow ones); with the grass and
    /// flowers themselves now drawn three times as far (FrillDistance.cs), the ground beyond them is plain grass of the blades' own colour.
    /// </summary>
    private static bool EvenGrass(Ground kind) => kind is Ground.Meadow or Ground.Steppe or Ground.DryMeadow or Ground.Forest;

    /// <summary>The open grasslands whose native vertex tint is lifted (the forest floor keeps its shade).</summary>
    private static bool LiftedTint(Ground kind) => kind is Ground.Meadow or Ground.Steppe or Ground.DryMeadow;

    /// <summary>Each grass ground's colour: the 3D blades' own at midday, measured in the real game at Arwic (about 100, 115, 25 in the light), so
    /// the ground beyond them carries on in the same green.</summary>
    private static Rgb EvenColour(Ground kind) => kind switch
    {
        Ground.Steppe => Rg(90, 108, 28),
        Ground.DryMeadow => Rg(96, 104, 30),
        Ground.Forest => Rg(58, 86, 22),
        _ => Rg(80, 110, 24),
    };

    /// <summary>Keep a faint trace of the texture's fine relief, without its colour blotches or spots, under fine green blades.</summary>
    internal static byte[] PaintEvenGrass(Ground kind, byte[] original, int size, uint seed)
    {
        var grass = new Canvas((byte[])original.Clone(), size, new Random((int)seed));
        var light = new byte[grass.Area];
        for (var index = 0; index < light.Length; index++)
        {
            var at = index * 4;
            light[index] = (byte)((54 * original[at + 2] + 183 * original[at + 1] + 19 * original[at]) >> 8);
        }

        var radius = Math.Max(2, size / 24);
        var window = 2 * radius + 1;
        int Wrap(int index) => (index + size) % size;
        var rows = new int[light.Length];
        for (var y = 0; y < size; y++)
        {
            var row = y * size;
            var sum = 0;
            for (var x = -radius; x <= radius; x++) sum += light[row + Wrap(x)];
            for (var x = 0; x < size; x++)
            {
                rows[row + x] = sum;
                sum += light[row + Wrap(x + radius + 1)] - light[row + Wrap(x - radius)];
            }
        }

        var baseColour = EvenColour(kind);
        for (var x = 0; x < size; x++)
        {
            var sum = 0;
            for (var y = -radius; y <= radius; y++) sum += rows[Wrap(y) * size + x];
            for (var y = 0; y < size; y++)
            {
                var index = y * size + x;
                // A third of the relief, at most 8 levels either way: a painted flower or stone of the old texture is not a spot any more.
                var detail = Math.Clamp((light[index] - sum / (window * window)) / 3, -8, 8);
                var at = index * 4;
                grass.Pixels[at] = (byte)Math.Clamp(baseColour.B + detail / 3, 0, 255);
                grass.Pixels[at + 1] = (byte)Math.Clamp(baseColour.G + detail, 0, 255);
                grass.Pixels[at + 2] = (byte)Math.Clamp(baseColour.R + detail * 2 / 3, 0, 255);
                sum += rows[Wrap(y + radius + 1) * size + x] - rows[Wrap(y - radius) * size + x];
            }
        }

        Blades(grass, GreenBlades, 9, 0.15, 0.98, 0.35);
        return grass.Pixels;
    }

    private static byte[]? GrassVertexColours(DatReader source)
    {
        var id = new DataId(SurfaceDescription);
        if (!source.contains(id)) throw new InvalidDataException("The landscape surface description is missing.");
        var original = source.readFileBytes(id);
        using var input = new AC2Reader(new MemoryStream(original));
        var terrain = new CSurfaceDesc(input);
        if (terrain.did != id || input.BaseStream.Position != input.BaseStream.Length)
            throw new InvalidDataException("The landscape surface description does not use the supported format.");

        var updated = (byte[])original.Clone();
        var grasses = Table.Where(t => LiftedTint(t.Kind)).Select(t => new DataId(t.Texture)).ToHashSet();
        foreach (var group in terrain.surfaces.SelectMany(surface => surface.terrainMaterials))
        {
            var textures = new HashSet<DataId>();
            foreach (var material in group.baseMaterials) EnvironmentGrade5.ReadMaterials(source, material.materialDid, textures);
            if (textures.Count == 0 || !textures.IsSubsetOf(grasses)) continue;
            foreach (var colour in group.vertexColor)
            {
                var offset = checked((int)colour.RecordOffset);
                // Far RGB, near RGB and the lower bound of the native brightness variation.
                // The alpha, hue, saturation, noise frequency and physics material keep their recorded values.
                updated[offset] = Math.Max(updated[offset], (byte)68);
                updated[offset + 1] = Math.Max(updated[offset + 1], (byte)128);
                updated[offset + 2] = Math.Max(updated[offset + 2], (byte)49);
                for (var channel = 4; channel < 7; channel++) updated[offset + channel] = Math.Max(updated[offset + channel], (byte)239);
                if (colour.minBrightness < 0) BinaryPrimitives.WriteSingleLittleEndian(updated.AsSpan(offset + 32), 0);
            }
        }
        return original.AsSpan().SequenceEqual(updated) ? null : updated;
    }
}
