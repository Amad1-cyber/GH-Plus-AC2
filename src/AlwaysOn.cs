#if !OPEN_EDITION
using System.Diagnostics;
using System.Security;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;

namespace MODAC2;

/// <summary>
/// Kingsland around the clock (0.4.55, your "the server should be on 24/7, nothing can shut it down unless I command it to
/// shut down here in VS Code"). A scheduled task of this Windows user starts the background host at sign-in and every
/// <see cref="Minutes"/> minutes after it (<c>--host-keepalive</c>). When a host is running, the new copy finds it and ends at
/// once; when none is (it was ended in Task Manager, or failed), the copy becomes the host. The task never stops anything,
/// ignores the battery, has no time limit, and stands aside after a shutdown ordered in VS Code
/// (<see cref="BackgroundHost.StoppedOnOrder"/>) until a start is asked for.
/// </summary>
internal static class AlwaysOn
{
    internal const string TaskName = "MOD-AC2S Kingsland 24-7";
    internal const string Argument = "--host-keepalive";
    internal const int Minutes = 2;

    /// <summary>The task as Windows stores it (Task Scheduler schema 1.2).</summary>
    internal static string TaskXml(string exe, string user, DateTime start)
    {
        static string X(string text) => SecurityElement.Escape(text);
        return $"""
            <?xml version="1.0" encoding="UTF-16"?>
            <Task version="1.2" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
              <RegistrationInfo>
                <Description>Keeps Kingsland (MOD-AC2S) running around the clock: starts its background host at sign-in and every {Minutes} minutes when it is not running. It never stops it: only a shutdown ordered in VS Code does.</Description>
              </RegistrationInfo>
              <Triggers>
                <LogonTrigger>
                  <Enabled>true</Enabled>
                  <UserId>{X(user)}</UserId>
                </LogonTrigger>
                <TimeTrigger>
                  <Repetition>
                    <Interval>PT{Minutes}M</Interval>
                    <StopAtDurationEnd>false</StopAtDurationEnd>
                  </Repetition>
                  <StartBoundary>{start:yyyy-MM-dd'T'HH:mm:ss}</StartBoundary>
                  <Enabled>true</Enabled>
                </TimeTrigger>
              </Triggers>
              <Principals>
                <Principal id="Author">
                  <UserId>{X(user)}</UserId>
                  <LogonType>InteractiveToken</LogonType>
                  <RunLevel>LeastPrivilege</RunLevel>
                </Principal>
              </Principals>
              <Settings>
                <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>
                <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
                <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
                <AllowHardTerminate>true</AllowHardTerminate>
                <StartWhenAvailable>true</StartWhenAvailable>
                <RunOnlyIfNetworkAvailable>false</RunOnlyIfNetworkAvailable>
                <IdleSettings>
                  <StopOnIdleEnd>false</StopOnIdleEnd>
                  <RestartOnIdle>false</RestartOnIdle>
                </IdleSettings>
                <AllowStartOnDemand>true</AllowStartOnDemand>
                <Enabled>true</Enabled>
                <Hidden>false</Hidden>
                <RunOnlyIfIdle>false</RunOnlyIfIdle>
                <WakeToRun>false</WakeToRun>
                <ExecutionTimeLimit>PT0S</ExecutionTimeLimit>
                <Priority>4</Priority>
              </Settings>
              <Actions Context="Author">
                <Exec>
                  <Command>"{X(exe)}"</Command>
                  <Arguments>{Argument}</Arguments>
                  <WorkingDirectory>{X(Path.GetDirectoryName(exe)!)}</WorkingDirectory>
                </Exec>
              </Actions>
            </Task>
            """;
    }

    /// <summary>Puts the task in place (or replaces it) for this program.</summary>
    internal static void Install(string? exe = null)
    {
        exe ??= Environment.ProcessPath ?? throw new InvalidOperationException("The program's own path is unknown.");
        var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), AppInfo.Name);
        Directory.CreateDirectory(folder);
        var file = Path.Combine(folder, "kingsland-24-7-task.xml");
        File.WriteAllText(file, TaskXml(Path.GetFullPath(exe), WindowsIdentity.GetCurrent().Name, DateTime.Now), Encoding.Unicode);
        try
        {
            var (code, output) = Schtasks("/Create", "/TN", TaskName, "/XML", file, "/F");
            if (code != 0) throw new InvalidOperationException("Windows did not accept the 24/7 task: " + output.Trim());
        }
        finally
        {
            try { File.Delete(file); } catch (IOException) { }
        }
    }

    /// <summary>Removes the task (a running Kingsland keeps running).</summary>
    internal static void Remove()
    {
        if (InstalledProgram() is null) return;
        var (code, output) = Schtasks("/Delete", "/TN", TaskName, "/F");
        if (code != 0) throw new InvalidOperationException("Windows did not remove the 24/7 task: " + output.Trim());
    }

    /// <summary>The program the task starts; null when there is no task.</summary>
    internal static string? InstalledProgram()
    {
        var (code, output) = Schtasks("/Query", "/TN", TaskName, "/XML", "ONE");
        if (code != 0) return null;
        var command = Regex.Match(output, "<Command>\"?(?<path>[^<\"]+)\"?</Command>");
        return command.Success ? command.Groups["path"].Value : "";
    }

    private static (int Code, string Output) Schtasks(params string[] arguments)
    {
        var info = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "schtasks.exe"))
        { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var argument in arguments) info.ArgumentList.Add(argument);
        using var process = Process.Start(info) ?? throw new InvalidOperationException("schtasks could not start.");
        var output = process.StandardOutput.ReadToEndAsync();
        var errors = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(30000))
        {
            try { process.Kill(); } catch (InvalidOperationException) { }
            throw new TimeoutException("schtasks did not answer.");
        }
        return (process.ExitCode, output.Result + errors.Result);
    }
}
#endif
