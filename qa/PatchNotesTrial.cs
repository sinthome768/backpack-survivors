using Godot;
using System;
using System.Linq;
using System.Threading.Tasks;

public partial class PatchNotesTrial : Node
{
    public override async void _Ready()
    {
        var game = GetNode<Main>("Game");
        int exit = 0;
        try
        {
            await game.VerifyPatchNotes();
            GD.Print("PATCH NOTES PASSED");
        }
        catch (Exception error)
        {
            GD.PushError(error.ToString());
            exit = 1;
        }
        foreach (var player in game.FindChildren("*", "AudioStreamPlayer").OfType<AudioStreamPlayer>())
            player.Stop();
        await game.StopMusicForExit();
        game.QueueFree();
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        GC.Collect();
        GC.WaitForPendingFinalizers();
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        GetTree().Quit(exit);
    }
}

public partial class Main
{
    internal async Task VerifyPatchNotes()
    {
        static void Check(bool ok, string message)
        {
            if (!ok) throw new InvalidOperationException(message);
        }
        async Task Frame() => await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        async Task Settle()
        {
            for (int i = 0; InputLocked && i < 500; i++) await Frame();
            Check(!InputLocked, "Screen transition timed out");
            for (int i = 0; i < 5; i++) await Frame();
        }
        async Task Capture(string name)
        {
            string target = OS.GetEnvironment("BACKPACK_PATCH_CAPTURE");
            if (target.Length == 0 || DisplayServer.GetName() == "headless") return;
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            using var image = GetViewport().GetTexture().GetImage();
            Check(image.SavePng($"{target}/{name}.png") == Error.Ok, name);
        }
        var entry = GetNode<Button>("MainMenu/Version");
        var page = GetNode<PatchNotes>("PatchNotes");
        var rows = page.GetNode("List/Versions").GetChildren().Cast<Button>().ToArray();
        var scroll = page.GetNode<ScrollContainer>("Paper/Scroll");
        var sections = scroll.GetNode<Control>("Inset/Sections");
        var title = page.GetNode<Label>("Paper/Heading");
        await Settle();
        Check(rows.Length >= 5 && entry.Text == rows[0].Text, "Menu version or release count");
        var versions = rows.Select(row => Version.Parse(row.Text.TrimStart('v'))).ToArray();
        Check(versions.Zip(versions.Skip(1)).All(pair => pair.First > pair.Second), "Version order");
        foreach (var locale in new[] { "zh_CN", "en" })
        {
            TranslationServer.SetLocale(locale);
            await Settle();
            Check(entry.IsVisibleInTree() && !entry.Disabled, "Version unavailable");
            await Capture(locale + "-menu");
            entry.EmitSignal(BaseButton.SignalName.Pressed);
            await Settle();
            Check(_screen == page && rows[0].ButtonPressed && rows.Count(r => r.ButtonPressed) == 1, "Default selection");
            for (int i = 0; i < rows.Length; i++)
            {
                if (i > 0)
                {
                    rows[i].ButtonPressed = true;
                    rows[i].EmitSignal(BaseButton.SignalName.Pressed);
                    await Settle();
                }
                Check(rows[i].ButtonPressed && rows.Count(r => r.ButtonPressed) == 1, "Version selection");
                Check(scroll.ScrollVertical == 0 && sections.GetChildren().Select(s => s.GetNode<Label>("Topic").Text)
                    .SequenceEqual(new[] { "Content Updates", "Bug Fixes", "Quality of Life" }), "Release sections or scroll position");
                Check(title.GetMinimumSize().X <= 800, $"Title overflow: {title.Text}");
                foreach (var label in page.FindChildren("*", "Label").OfType<Label>().Where(l => l.IsVisibleInTree()))
                {
                    if (label.Name == "Date" || label.Text == "—") continue;
                    Check(label.Text.Length > 0 && (label.Tr(label.Text) != label.Text) == (locale == "zh_CN"),
                        $"Translation {locale}: {label.Text}");
                }
                GD.Print($"{locale} {rows[i].Text} {title.Tr(title.Text)} {sections.Size}");
                if (i == 0 || rows[i].Text == "v0.1.4") await Capture($"{locale}-{rows[i].Text}");
                if (sections.Size.Y > scroll.Size.Y)
                {
                    scroll.ScrollVertical = 10000;
                    await Settle();
                    Check(scroll.ScrollVertical > 0 && sections.GetGlobalRect().End.Y <= scroll.GetGlobalRect().End.Y + 1,
                        "End of release unreachable");
                    await Capture(locale + "-end");
                }
            }
            if (locale == "zh_CN")
                page.GetNode<Button>("Back").EmitSignal(BaseButton.SignalName.Pressed);
            else
                _UnhandledKeyInput(new InputEventKey { Keycode = Key.Escape, Pressed = true });
            await Settle();
            Check(_screen.Name == "MainMenu" && GetViewport().GuiGetFocusOwner() == entry, "Return to version button");
        }
    }
}
