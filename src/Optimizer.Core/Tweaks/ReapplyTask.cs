using System.Security;
using System.Text.RegularExpressions;
using Optimizer.Core.Actions;

namespace Optimizer.Core.Tweaks;

/// <summary>
/// The opt-in task that applies the user's changes again after a Windows update reset them: two
/// minutes after the user signs in, Task Scheduler starts this exe with <see cref="Argument"/>, and it applies only the
/// reset changes the Overview's "Apply again" offers. No service and no process stays running: the run ends when it is
/// done. It is a change like any other (<see cref="OwnTaskAction"/>), listed on the Changes page; undo removes the task.
/// <para>
/// The task runs as SYSTEM and names the account it works for (<see cref="AccountArgument"/>). Run as the user with
/// administrator rights, as up to 1.8, it got the user's environment: any program of the user could write a profiler or a
/// garbage collector of its own into HKCU\Environment, and the .NET runtime loads those before the app's first line, here
/// without the prompt that stands before every other elevated start. SYSTEM's environment is admin-only. What such a run
/// cannot do is what needs the user's own session: SystemParametersInfo settings and display modes read as unavailable
/// (<see cref="Platform.SystemAccessibilitySettings"/>), so they stay on the Overview, and a user setting Windows reads only
/// at sign-in counts from the next one. Backups, the change lock and the data folder are the same for every account.
/// </para>
/// </summary>
public static partial class ReapplyTask
{
    public const string TweakId = "app.reapplyTask";
    /// <summary>One task per account, named after its SID as Windows names per-user tasks: each administrator turns their own on and off.</summary>
    public static string TaskPath(string userSid) => $@"\{TaskPrefix}{userSid}";

    private const string TaskPrefix = @"Tunero\Apply changes again ";

    /// <summary>
    /// A scheduled task's path (with or without the leading backslash) is one of these tasks: the prefix and an account's
    /// SID, nothing more. Another task whose name only starts the same way is not given Tunero's name.
    /// </summary>
    public static bool IsOwnTask(string taskPath) => OwnTaskPath().IsMatch(taskPath.TrimStart('\\'));

    [GeneratedRegex(@"^Tunero\\Apply changes again S-1-\d+(-\d+)+$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex OwnTaskPath();

    public const string Argument = "--reapply";

    /// <summary>The account (SID) the task's run works for; only a run as SYSTEM takes it (<see cref="Platform.ElevationInfo.WorkFor"/>).</summary>
    public const string AccountArgument = "--account";

    private const string SystemSid = "S-1-5-18";

    /// <summary>
    /// The task an earlier version registered for this exe, which ran as the user with administrator rights: it starts the
    /// same exe with other arguments. Registered anew at the next start (<see cref="ChangeSession.RenewReapplyTaskAsync"/>).
    /// </summary>
    public static bool IsOlderForm(string registeredXml, string exe, string userSid) =>
        string.Equals(Startup.ScheduledTaskXml.Program(registeredXml), exe, StringComparison.OrdinalIgnoreCase)
        && !string.Equals(Startup.ScheduledTaskXml.Command(registeredXml), Startup.ScheduledTaskXml.Command(Xml(exe, userSid)), StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The task runs the exe elevated without asking, so the exe must be one only administrators can change (Program
    /// Files, a machine-wide winget or Chocolatey install): one in Downloads could be swapped by any program of the
    /// user. <paramref name="isAdminOnly"/> checks the path and the folders above it.
    /// </summary>
    public static bool CanRegister(string? exe, Func<string, bool> isAdminOnly) => exe is { Length: > 0 } && isAdminOnly(exe);

    public static string Xml(string exe, string userSid) => $"""
        <?xml version="1.0" encoding="UTF-16"?>
        <Task version="1.2" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
          <RegistrationInfo>
            <Author>Tunero</Author>
            <Description>Applies your Tunero changes again that a Windows update has reset, two minutes after you sign in. Turn it off in Tunero's Settings or undo it on the Changes page.</Description>
            <URI>{SecurityElement.Escape(TaskPath(userSid))}</URI>
          </RegistrationInfo>
          <Triggers>
            <LogonTrigger>
              <Enabled>true</Enabled>
              <UserId>{SecurityElement.Escape(userSid)}</UserId>
              <Delay>PT2M</Delay>
            </LogonTrigger>
          </Triggers>
          <Principals>
            <Principal id="Author">
              <UserId>{SystemSid}</UserId>
              <RunLevel>HighestAvailable</RunLevel>
            </Principal>
          </Principals>
          <Settings>
            <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>
            <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
            <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
            <AllowHardTerminate>true</AllowHardTerminate>
            <StartWhenAvailable>false</StartWhenAvailable>
            <AllowStartOnDemand>false</AllowStartOnDemand>
            <Enabled>true</Enabled>
            <ExecutionTimeLimit>PT30M</ExecutionTimeLimit>
            <Priority>7</Priority>
          </Settings>
          <Actions Context="Author">
            <Exec>
              <Command>{SecurityElement.Escape(exe)}</Command>
              <Arguments>{Argument} {AccountArgument} {SecurityElement.Escape(userSid)}</Arguments>
            </Exec>
          </Actions>
        </Task>
        """;

    public static TweakDefinition Definition(string exe, string userSid) => new()
    {
        Id = TweakId,
        Docs = TweakId,
        Category = "App",
        Impact = new ImpactInfo { Gaming = 0, Basis = "situational", Effect = ["none"] },
        Risk = Risk.Safe,
        Hidden = true,
        Actions = [new OwnTaskAction { Path = TaskPath(userSid), Xml = Xml(exe, userSid) }],
        Sources = ["https://learn.microsoft.com/en-us/windows/win32/taskschd/logon-trigger-example--xml-"],
    };
}
