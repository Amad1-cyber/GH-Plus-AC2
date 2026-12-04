using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;

namespace MODAC2.ServerTool;

internal sealed class WorldProcess : IDisposable
{
    private readonly Process _process;
    private readonly TaskCompletionSource _listening = new(TaskCreationOptions.RunContinuationsAsynchronously);

    internal Task Listening => _listening.Task;
    internal Task<int> Exited { get; }

    internal static string EnginePath => Path.Combine(AppContext.BaseDirectory, "server", "MODAC2.Server.exe");

    internal WorldProcess(WorldProfile profile, string folder, Action<string> log, string? enginePath = null)
    {
        var engine = enginePath ?? EnginePath;
        if (!File.Exists(engine)) throw new FileNotFoundException("The bundled server engine is missing. Keep the server folder next to the app.", engine);
        var info = new ProcessStartInfo(engine)
        {
            WorkingDirectory = folder,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardInputEncoding = new UTF8Encoding(false),
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };
        var port = profile.Port.ToString(CultureInfo.InvariantCulture);
        string[] options = ["--bind", profile.LanIp, "--port", port, "--name", profile.Title, "--dats", profile.GameFolder,
            "--data", WorldDataFiles.CharacterPath(folder), "--editor-runtime", Path.Combine(folder, "editor-runtime"),
            "--world-craft", Path.Combine(folder, "world-craft.json"),
            "--require-world-data", "--stop-on-input-close"];
        foreach (var option in options) info.ArgumentList.Add(option);
        if (profile.PublicHost.Length > 0)
        {
            info.ArgumentList.Add("--address");
            info.ArgumentList.Add(profile.PublicHost);
        }

        var ready = $" World '{profile.Title}' listening on {profile.LanIp}, UDP {port} and {profile.Port + 1}.";
        _process = Process.Start(info) ?? throw new InvalidOperationException("The server process could not start.");
        Exited = MonitorAsync(ready, log);
    }

    private async Task<int> MonitorAsync(string ready, Action<string> log)
    {
        var output = ReadLogAsync(_process.StandardOutput, ready, log);
        var errors = ReadLogAsync(_process.StandardError, ready, log);
        await _process.WaitForExitAsync().ConfigureAwait(false);
        await Task.WhenAll(output, errors).ConfigureAwait(false);
        return _process.ExitCode;
    }

    private async Task ReadLogAsync(StreamReader reader, string ready, Action<string> log)
    {
        while (await reader.ReadLineAsync().ConfigureAwait(false) is { } line)
        {
            log(line);
            if (line.EndsWith(ready, StringComparison.Ordinal)) _listening.TrySetResult();
        }
    }

    internal async Task StopAsync()
    {
        if (!_process.HasExited)
        {
            try
            {
                _process.StandardInput.WriteLine("stop");
                _process.StandardInput.Flush();
            }
            catch (IOException) when (_process.HasExited) { }
        }
        await Exited.WaitAsync(TimeSpan.FromSeconds(15)).ConfigureAwait(false);
    }

    public void Dispose() => _process.Dispose();
}
