using System;
using System.Linq;
using System.Threading;
using Godot;
using Velopack;
using Velopack.Locators;
using Velopack.Sources;
using Environment = System.Environment;

public partial class MenuUpdateStatus : Control
{
    private const string FeedUrl = "https://github.com/sinthome768/backpack-survivors/releases/latest/download/";
    private const string RestartArgument = "--backpack-update-from=";

    [Export] public StyleBox FilledSegment { get; set; } = null!;
    [Export] public PackedScene NotesSection { get; set; } = null!;

    private Button[] _menuButtons = [];
    private Label _status = null!;
    private Control _progress = null!;
    private Panel[] _segments = [];
    private Label _percentage = null!;
    private ScrollContainer _notes = null!;
    private Label _notesVersion = null!;
    private Button _quit = null!;
    private Button _continue = null!;
    private int _percent;
    private int _shownPercent = -1;
    private int _segmentStart = -1;
    private int _segmentCount;
    private double _checkElapsed;
    private bool _checking;

    internal string Message => _status.Text;

    public override async void _Ready()
    {
        SetProcess(false);
        _status = GetNode<Label>("%UpdateMessage");
        _progress = GetNode<Control>("%UpdateProgress");
        _segments = GetNode<Control>("%UpdateSegments").GetChildren().OfType<Panel>().ToArray();
        _percentage = GetNode<Label>("%UpdatePercentage");
        _notes = GetNode<ScrollContainer>("%UpdateNotes");
        _notesVersion = GetNode<Label>("%UpdateNotesVersion");
        _quit = GetNode<Button>("%UpdateQuit");
        _continue = GetNode<Button>("%UpdateContinue");
        _menuButtons = GetParent().GetChildren().OfType<Button>().Where(button => !button.Disabled).ToArray();
        _quit.Pressed += () => GetParent().GetParent<Main>().QuitGame();
        _continue.Pressed += CloseDialog;

        if (!OperatingSystem.IsWindows() || OS.HasFeature("editor") ||
            !uint.TryParse(Environment.GetEnvironmentVariable("BACKPACK_SURVIVORS_LAUNCHER_PID"), out uint launcherPid) ||
            launcherPid == 0)
            return;

        try
        {
            var source = new SimpleWebSource(FeedUrl, timeout: 0.5);
            var locator = new WindowsVelopackLocator(processImpl: null, customLog: null);
            var updater = new UpdateManager(source, locator: locator);
            if (updater.CurrentVersion is not { } installedVersion)
                return;

            string? restartFrom = OS.GetCmdlineUserArgs()
                .FirstOrDefault(arg => arg.StartsWith(RestartArgument, StringComparison.Ordinal));
            if (restartFrom != null)
            {
                if (SemanticVersion.TryParse(restartFrom[RestartArgument.Length..], out var previousVersion) &&
                    installedVersion > previousVersion)
                    ShowUpdatedNotes(installedVersion);
                else
                    ShowFailure();
                return;
            }
            if (Environment.GetEnvironmentVariable("BACKPACK_SURVIVORS_UPDATE_RESTART") == "1")
            {
                ShowUpdatedNotes(installedVersion);
                return;
            }

            ShowDialog("Connecting");
            _quit.GrabFocus(hideFocus: true);
            _checking = true;
            DrawSegments(0, 1);
            SetProcess(true);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

            var update = await updater.CheckForUpdatesAsync();
            if (update == null)
            {
                CloseDialog();
                return;
            }

            _status.Text = "Downloading update";
            _checking = false;
            _percentage.Show();
            ShowProgress(0);
            source.Timeout = 30;
            await updater.DownloadUpdatesAsync(update, value => Volatile.Write(ref _percent, value));

            SetProcess(false);
            ShowProgress(100);
            _status.Text = "Update complete, restarting";
            _quit.Hide();
            await ToSignal(GetTree().CreateTimer(1.0, ignoreTimeScale: true), SceneTreeTimer.SignalName.Timeout);

            // Leave both Windows executables in the install directory closed during replacement.
            GetParent().GetParent<Main>().QuitForUpdate(() =>
                UpdateExe.Apply(locator, update.TargetFullRelease, silent: true, waitPid: launcherPid,
                    restart: true, restartArgs: RestartArguments(installedVersion.ToString())));
        }
        catch (Exception error)
        {
            GD.PushWarning($"Update failed: {error.Message}");
            ShowFailure();
        }
    }

    public override void _Process(double delta)
    {
        if (_checking)
        {
            _checkElapsed += delta;
            DrawSegments((int)(_checkElapsed * 12) % _segments.Length, 1);
        }
        else
        {
            ShowProgress(Volatile.Read(ref _percent));
        }
    }

    private void ShowProgress(int percent)
    {
        if (percent == _shownPercent) return;
        _shownPercent = percent;
        _percentage.Text = $"{percent}%";
        DrawSegments(0, percent * _segments.Length / 100);
    }

    private void DrawSegments(int start, int count)
    {
        if (_segmentStart == start && _segmentCount == count) return;
        _segmentStart = start;
        _segmentCount = count;
        for (int i = 0; i < _segments.Length; i++)
        {
            if (i >= start && i < start + count)
                _segments[i].AddThemeStyleboxOverride("panel", FilledSegment);
            else
                _segments[i].RemoveThemeStyleboxOverride("panel");
        }
    }

    private void ShowDialog(string message)
    {
        foreach (var button in _menuButtons)
            button.Disabled = true;
        _status.Text = message;
        Show();
    }

    private void ShowUpdatedNotes(SemanticVersion installedVersion)
    {
        if (PatchNotes.FindRelease($"v{installedVersion}") is not { } release)
            return;
        PatchNotes.FillSections(_notes.GetNode<VBoxContainer>("Inset/Sections"), NotesSection, release);
        _notes.ScrollVertical = 0;
        _notesVersion.Text = release.Version;
        _notesVersion.Show();
        _notes.Show();
        ShowDismissibleDialog("Patch Notes");
    }

    private void ShowFailure() => ShowDismissibleDialog("Update failed");

    private void ShowDismissibleDialog(string message)
    {
        SetProcess(false);
        _progress.Hide();
        _quit.Hide();
        _continue.Show();
        ShowDialog(message);
        _continue.GrabFocus(hideFocus: true);
    }

    private void CloseDialog()
    {
        SetProcess(false);
        Hide();
        foreach (var button in _menuButtons)
            button.Disabled = false;
        var play = GetParent().GetNode<Button>("Play");
        if (play.IsVisibleInTree() && !play.Disabled && GetViewport().GuiGetFocusOwner() == null)
            play.GrabFocus(hideFocus: true);
    }

    private static string[] RestartArguments(string installedVersion)
    {
        string[] args = Environment.GetCommandLineArgs()[1..];
        if (!args.Contains("--"))
            args = [.. args, "--"];
        return [.. args, RestartArgument + installedVersion];
    }
}
