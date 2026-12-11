using Godot;
using System;
using System.Threading.Tasks;

// Exercise Godot's GUI dispatch, including the irregular hit areas and modal dialog.
public partial class PackMenuTrial : Node
{
    public override async void _Ready()
    {
        var game = GetNode<Main>("Game");
        var menu = game.GetNode<PackMenu>("MainMenu");
        var viewport = GetViewport();
        var play = menu.GetNode<Button>("Play");
        var settings = menu.GetNode<Button>("Settings");
        var update = menu.GetNode<Control>("UpdateStatus");
        var capture = OS.GetEnvironment("BACKPACK_MENU_CAPTURE");
        static void Check(bool ok, string what)
        {
            if (!ok) throw new InvalidOperationException(what);
            GD.Print("OK " + what);
        }
        async Task Frame() => await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        async Task Settle()
        {
            await Frame();
            for (int i = 0; game.InputLocked && i < 300; i++) await Frame();
            await Frame();
            if (game.InputLocked) throw new TimeoutException("Menu transition");
        }
        async Task Shot(string name)
        {
            if (capture.Length == 0 || DisplayServer.GetName() == "headless") return;
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            using var image = viewport.GetTexture().GetImage();
            if (image.SavePng($"{capture}/{name}.png") != Error.Ok) throw new Exception(name);
        }
        static Vector2 Cell(int x, int y) => new(390 + x * 100, 246 + y * 100);
        void Button(Vector2 p, bool pressed, MouseButton key = MouseButton.Left)
        {
            using var e = new InputEventMouseButton
            {
                Position = p, GlobalPosition = p, ButtonIndex = key, Pressed = pressed,
                ButtonMask = !pressed ? 0 : key == MouseButton.Left ? MouseButtonMask.Left : MouseButtonMask.Right
            };
            viewport.PushInput(e, true);
        }
        void Click(Vector2 p, MouseButton key = MouseButton.Left)
        {
            Button(p, true, key);
            Button(p, false, key);
        }
        void Drag(Vector2 from, Vector2 to, bool rotate = false)
        {
            Button(from, true);
            using var motion = new InputEventMouseMotion
            {
                Position = to, GlobalPosition = to, Relative = to - from, ButtonMask = MouseButtonMask.Left
            };
            viewport.PushInput(motion, true);
            if (rotate) KeyPress(Key.R);
            Button(to, false);
        }
        void KeyPress(Key key)
        {
            using var e = new InputEventKey { Keycode = key, Pressed = true };
            viewport.PushInput(e, true);
        }
        bool Selected(string name) => menu.GetNode<Control>(name + "/Outline").IsVisibleInTree();
        try
        {
            await Settle();
            TranslationServer.SetLocale("en");
            await Settle();
            await Shot("English");
            TranslationServer.SetLocale("zh_CN");
            await Settle();
            await Shot("Menu");
            Click(Cell(0, 0));
            Check(Selected("Play/Turn0") && !game.InputLocked, "First click highlights only");
            await Shot("Selected");
            Click(Cell(2, 1));
            Check(!Selected("Play/Turn0"), "L-shaped gap clears selection");
            Drag(Cell(0, 0), Cell(4, 0));
            Drag(Cell(0, 0), new Vector2(100, 100));
            Check(play.Position == new Vector2(340, 196) && !game.InputLocked, "Rejected drops restore position");
            Drag(Cell(3, 2), Cell(3, 3));
            Check(settings.Position == new Vector2(640, 496) && !game.InputLocked, "Drop without navigation");
            Click(Cell(3, 3));
            KeyPress(Key.R);
            Check(Selected("Settings/Turn1") && settings.Position == new Vector2(640, 396), "Rotate near lower edge");
            Click(Cell(0, 2), MouseButton.Right);
            Check(Selected("History/Turn0"), "Right click rotates");
            Drag(Cell(3, 2), Cell(5, 1));
            Drag(Cell(0, 2), Cell(3, 2));
            Drag(Cell(0, 0), Cell(1, 0), true);
            Check(play.GetNode<Control>("Turn1").Visible && !Selected("Play/Turn1"), "Rotate while dragging");
            await Shot("Moved");

            update.Show();
            await Settle();
            Click(Cell(0, 0));
            Click(Cell(0, 0));
            Click(Cell(0, 0), MouseButton.Right);
            Check(!game.InputLocked && menu.Visible && play.GetNode<Control>("Turn1").Visible &&
                !Selected("Play/Turn1"), "Update overlay blocks menu");
            update.Hide();
            await Settle();
            Click(menu.GetNode<Button>("Version").GetGlobalRect().GetCenter());
            await Settle();
            Check(game.GetNode<Control>("PatchNotes").Visible, "Single click opens patch notes");
            game.GetNode<Button>("PatchNotes/Back").EmitSignal(BaseButton.SignalName.Pressed);
            await Settle();
            foreach (var (page, cell) in new[] { ("CharacterSelect", Cell(0, 0)), ("Codex", Cell(4, 0)),
                         ("History", Cell(3, 2)), ("Settings", Cell(5, 1)) })
            {
                Click(cell);
                Check(menu.Visible && !game.InputLocked, "Select " + page);
                Click(cell);
                await Settle();
                Check(game.GetNode<Control>(page).Visible, "Enter " + page);
                game.GetNode<Button>(page + "/Back").EmitSignal(BaseButton.SignalName.Pressed);
                await Settle();
                Check(menu.Visible && settings.Position == new Vector2(840, 296), "Return from " + page);
            }
            Click(Cell(5, 3));
            Check(Selected("Quit/Turn0") && !game.InputLocked, "Quit requires confirmation");
            Click(Cell(5, 3));
            Check(game.InputLocked, "Quit requested");
            GD.Print("PACK MENU PASSED");
        }
        catch (Exception error)
        {
            GD.PushError(error.ToString());
            await game.StopMusicForExit();
            GetTree().Quit(1);
        }
    }
}
