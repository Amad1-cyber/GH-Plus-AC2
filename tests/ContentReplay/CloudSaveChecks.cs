using System.Net;
using MODAC2.Server;

internal static class CloudSaveChecks
{
    internal static int Run()
    {
        var root = Directory.CreateTempSubdirectory("modac2-cloud-save-").FullName;
        var before = Directory.CreateDirectory(Path.Combine(root, "before")).FullName;
        var after = Directory.CreateDirectory(Path.Combine(root, "after")).FullName;
        using var storage = new TestStorage();
        using var http = new HttpClient(storage);
        const string address = "http://saves.invalid/";
        const string social = "social.json";
        try
        {
            var refused = new CloudWorld.SaveSync(http, address, after);
            if (refused.Send()) return Fail("a server that had not restored its files could upload them");
            var first = new CloudWorld.SaveSync(http, address, before);
            if (!first.Restore()) return Fail("the initial save restore failed");
            foreach (var file in CloudWorld.Kept.Where(file => file != social))
                File.WriteAllText(Path.Combine(before, file), $$"""{"fixture":"{{file}}"}""");
            var store = new MessengerStore(Path.Combine(before, social));
            if (!store.AddContact("reader", "writer", _ => true).Ok) return Fail("the test contact was not saved");
            storage.RefuseWrites = true;
            if (first.Send()) return Fail("a rejected upload was reported as successful");
            storage.RefuseWrites = false;
            if (!first.Send()) return Fail("the retry did not upload the world saves");

            var next = new CloudWorld.SaveSync(http, address, after);
            if (!next.Restore()) return Fail("the fresh server did not restore its files");
            foreach (var file in CloudWorld.Kept)
                if (!File.ReadAllBytes(Path.Combine(before, file)).SequenceEqual(File.ReadAllBytes(Path.Combine(after, file))))
                    return Fail($"{file} changed during the restart");
            var restored = new MessengerStore(Path.Combine(after, social));
            if (!restored.Contacts("reader").SequenceEqual(["writer"]))
                return Fail("the restored Messenger contacts could not be read");
            Console.WriteLine($"PASS Cloud storage restores all {CloudWorld.Kept.Length} world save files byte for byte after restart, including retry after a failed upload.");
            return 0;
        }
        finally { Directory.Delete(root, recursive: true); }

        static int Fail(string reason) { Console.WriteLine($"FAIL Cloud save: {reason}"); return 1; }
    }

    private sealed class TestStorage : HttpMessageHandler
    {
        private readonly Dictionary<string, byte[]> _files = new();
        public bool RefuseWrites { get; set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var path = request.RequestUri!.AbsolutePath;
            if (request.Method == HttpMethod.Get)
                return _files.TryGetValue(path, out var body)
                    ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(body) }
                    : new HttpResponseMessage(HttpStatusCode.NotFound);
            if (RefuseWrites) return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
            _files[path] = await request.Content!.ReadAsByteArrayAsync(cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.OK);
        }
    }
}
