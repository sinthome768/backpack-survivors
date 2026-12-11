using System.Diagnostics;
using Velopack;

bool restartedAfterUpdate = false;
VelopackApp.Build()
    .SetAutoApplyOnStartup(false)
    .OnRestarted(_ => restartedAfterUpdate = true)
    .Run();

using var instance = new Mutex(true, @"Local\BackpackSurvivorsLauncher", out bool firstInstance);
if (!firstInstance)
    return 0;

var game = new ProcessStartInfo
{
    FileName = Path.Combine(AppContext.BaseDirectory, "BackpackSurvivorsGame.exe"),
    WorkingDirectory = AppContext.BaseDirectory,
    UseShellExecute = false,
};
game.Environment["BACKPACK_SURVIVORS_LAUNCHER_PID"] = Environment.ProcessId.ToString();
if (restartedAfterUpdate)
    game.Environment["BACKPACK_SURVIVORS_UPDATE_RESTART"] = "1";
foreach (string arg in args)
    game.ArgumentList.Add(arg);

using var process = Process.Start(game)!;
process.WaitForExit();
return process.ExitCode;
