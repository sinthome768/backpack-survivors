using System.Diagnostics;
using Velopack;
using Velopack.Sources;

VelopackApp.Build().SetAutoApplyOnStartup(false).Run();

using var instance = new Mutex(true, @"Local\BackpackSurvivorsLauncher", out bool firstInstance);
if (!firstInstance)
    return 0;

try
{
    var updater = new UpdateManager(new GithubSource(
        "https://github.com/sinthome768/backpack-survivors", accessToken: null, prerelease: false));
    if (updater.IsInstalled)
    {
        var update = updater.CheckForUpdatesAsync().GetAwaiter().GetResult();
        if (update != null)
        {
            updater.DownloadUpdatesAsync(update).GetAwaiter().GetResult();
            updater.ApplyUpdatesAndRestart(update, args);
        }
    }
}
catch (Exception error)
{
    Trace.TraceWarning("Update check or download failed: {0}", error.Message);
}

var game = new ProcessStartInfo
{
    FileName = Path.Combine(AppContext.BaseDirectory, "BackpackSurvivorsGame.exe"),
    WorkingDirectory = AppContext.BaseDirectory,
    UseShellExecute = false,
};
foreach (string arg in args)
    game.ArgumentList.Add(arg);

using var process = Process.Start(game)!;
process.WaitForExit();
return process.ExitCode;
