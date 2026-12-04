namespace MODAC2.Trailer;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        if (args is ["--test", var path])
        {
            // Three seconds of moving colour bars: the encoder works on this PC.
            const int w = 1280, h = 720, fps = 30;
            using var writer = new MfWriter(path, w, h, fps, 2_000_000);
            var frame = new byte[w * h * 4];
            for (var f = 0; f < fps * 3; f++)
            {
                for (var y = 0; y < h; y++)
                    for (var x = 0; x < w; x++)
                    {
                        var i = (y * w + x) * 4; var band = ((x + f * 8) / 160) % 8;
                        frame[i] = (byte)(band * 32); frame[i + 1] = (byte)(y * 255 / h); frame[i + 2] = (byte)(255 - band * 32); frame[i + 3] = 255;
                    }
                writer.Write(frame);
            }
            Console.WriteLine($"wrote {writer.Frames} frames to {path}");
            return 0;
        }
        if (args.Contains("--tiktok")) return TikTokCommercial.Run(args);
        return Film.Run(args);
    }
}
