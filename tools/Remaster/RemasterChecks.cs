using AC2RE.Definitions;
using PixelFormat = AC2RE.Definitions.PixelFormat;

namespace MODAC2.Remaster;

internal static class RemasterChecks
{
    internal static void Run()
    {
        foreach (var format in new[] { PixelFormat.DXT1, PixelFormat.DXT3, PixelFormat.DXT5, PixelFormat.R8G8B8, PixelFormat.A8R8G8B8, PixelFormat.X8R8G8B8 })
        {
            const int size = 8;
            var pixels = new byte[size * size * 4];
            for (var y = 0; y < size; y++) for (var x = 0; x < size; x++)
            {
                var at = (y * size + x) * 4;
                pixels[at] = 51; pixels[at + 1] = 170; pixels[at + 2] = 221;
                pixels[at + 3] = (byte)(x < 4 ? 0 : 255);
            }
            var payload = TextureUpscale.Encode(pixels, size, size, format);
            byte[] Record(uint id, int width, int height, byte[] data)
            {
                var raw = new byte[24 + data.Length];
                foreach (var (at, value) in new[] { (0, id), (4, 0u), (8, (uint)width), (12, (uint)height), (16, (uint)format), (20, (uint)data.Length) })
                    BitConverter.GetBytes(value).CopyTo(raw, at);
                data.CopyTo(raw, 24); return raw;
            }
            using var reader = new AC2Reader(new MemoryStream(Record(0x41000001, size, size, payload)));
            var surface = new RenderSurface(reader);
            using var decoded = TextureClarity.Preview(surface, surface.sourceData);
            var colour = decoded.GetPixel(6, 2);
            if (Math.Abs(colour.R - 221) > 10 || Math.Abs(colour.G - 170) > 10 || Math.Abs(colour.B - 51) > 10)
                throw new InvalidDataException($"{format}: RGB channels or block colour failed round-trip.");
            if (format is PixelFormat.DXT1 or PixelFormat.DXT3 or PixelFormat.DXT5 or PixelFormat.A8R8G8B8)
                if (decoded.GetPixel(1, 2).A != 0 || decoded.GetPixel(6, 2).A != 255)
                    throw new InvalidDataException($"{format}: transparent/opaque silhouette failed round-trip.");
            var enlarged = TextureUpscale.Build(surface, 0x41080000);
            using var expandedReader = new AC2Reader(new MemoryStream(enlarged)); var expanded = new RenderSurface(expandedReader);
            using var preview = TextureClarity.Preview(expanded, expanded.sourceData);
            if (expanded.did.id != 0x41080000 || expanded.width != 16 || expanded.height != 16 || expanded.pixelFormat != format || expandedReader.BaseStream.Position != enlarged.Length)
                throw new InvalidDataException($"{format}: native 2x surface header/payload failed.");
            if (format is PixelFormat.DXT1 or PixelFormat.DXT3 or PixelFormat.DXT5 or PixelFormat.A8R8G8B8)
                if (preview.GetPixel(1, 4).A != 0 || preview.GetPixel(13, 4).A != 255)
                    throw new InvalidDataException($"{format}: upscaling lost silhouette transparency.");
            Console.WriteLine($"PASS {format}: RGB, alpha, 2x dimensions, native identity and payload boundaries.");
        }
        LargeAddressCheck();
    }

    /// <summary>Grade 2: a minimal 32-bit program header gains the large-address flag once, keeps its other flags, and its checksum is recomputed.</summary>
    private static void LargeAddressCheck()
    {
        var folder = Path.Combine(Path.GetTempPath(), "remaster-laa-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            var image = new byte[0x400];
            image[0] = (byte)'M'; image[1] = (byte)'Z';
            BitConverter.GetBytes(0x80).CopyTo(image, 0x3C);
            BitConverter.GetBytes(0x00004550u).CopyTo(image, 0x80);
            BitConverter.GetBytes((ushort)0x010E).CopyTo(image, 0x80 + 4 + 18); // the 2002 client's own flags
            BitConverter.GetBytes(0x12345u).CopyTo(image, 0x80 + 24 + 64);      // a non-zero checksum to recompute
            File.WriteAllBytes(Path.Combine(folder, "ac2client.exe"), image);
            if (!LargeAddress.Apply(folder) || LargeAddress.Apply(folder) || !LargeAddress.IsSet(folder))
                throw new InvalidDataException("Large address flag: not set once and only once.");
            var after = File.ReadAllBytes(Path.Combine(folder, "ac2client.exe"));
            if (BitConverter.ToUInt16(after, 0x80 + 4 + 18) != 0x012E)
                throw new InvalidDataException("Large address flag: the program's other flags changed.");
            if (BitConverter.ToUInt32(after, 0x80 + 24 + 64) != LargeAddress.Checksum(after, 0x80 + 24 + 64))
                throw new InvalidDataException("Large address flag: the header checksum was not recomputed.");
            Console.WriteLine("PASS grade 2: the client copy becomes large address aware once, other flags kept, checksum recomputed.");
        }
        finally { Directory.Delete(folder, true); }
    }
}
