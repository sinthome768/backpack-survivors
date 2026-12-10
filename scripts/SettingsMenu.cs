using Godot;

public partial class SettingsMenu : Control
{
    private const string Path = "user://settings.cfg";
    private const string English = "en";
    private const string Chinese = "zh_CN";
    private static readonly Vector2I DefaultWindowResolution = new(1920, 1080);
    private static readonly Vector2I[] WindowResolutions = [new(1280, 720), new(1600, 900), DefaultWindowResolution];
    private readonly ConfigFile _config = new();
    private Vector2I _windowResolution = DefaultWindowResolution;
    private Button _damage = null!, _resources = null!;
    private Button _language = null!, _englishChoice = null!, _chineseChoice = null!;
    private Panel _languageOptions = null!;

    internal bool DamageNumbers => _damage.ButtonPressed;
    internal bool ResourceNumbers => _resources.ButtonPressed;
    internal event System.Action? LanguageChanged;

    public override void _Ready()
    {
        _config.Load(Path);
        BindVolume("Master", "Master", "master");
        BindVolume("Music", "Music", "music");
        BindVolume("Effects", "SFX", "effects");
        _damage = BindToggle(GetNode<Button>("Damage"), "display", "damage_numbers");
        _resources = BindToggle(GetNode<Button>("Resources"), "display", "resource_numbers");
        BindLanguage();
        var savedResolution = _config.GetValue("video", "window_resolution", Vector2I.Zero);
        if (savedResolution.VariantType == Variant.Type.Vector2I &&
            System.Array.IndexOf(WindowResolutions, savedResolution.AsVector2I()) >= 0)
        {
            _windowResolution = savedResolution.AsVector2I();
            ResizeWindow(_windowResolution);
        }
    }

    internal void BindVideoPage(Control page, CanvasLayer crtFilter)
    {
        var crt = BindToggle(page.GetNode<Button>("Crt"), "video", "crt_filter");
        crtFilter.Visible = crt.ButtonPressed;
        crt.Toggled += enabled => crtFilter.Visible = enabled;

        var pending = _windowResolution;
        Button ResolutionButton(Vector2I resolution) => page.GetNode<Button>($"Resolution{resolution.X}");
        foreach (var resolution in WindowResolutions)
            ResolutionButton(resolution).Pressed += () => pending = resolution;

        page.VisibilityChanged += () =>
        {
            if (!page.IsVisibleInTree()) return;
            pending = _windowResolution;
            ResolutionButton(pending).ButtonPressed = true;
        };
        page.GetNode<Button>("Apply").Pressed += () =>
        {
            ResizeWindow(pending);
            _windowResolution = pending;
            Save("video", "window_resolution", pending);
        };
    }

    private void ResizeWindow(Vector2I resolution)
    {
        var window = GetTree().Root;
        int screen = window.CurrentScreen;
        if (window.Mode != Window.ModeEnum.Windowed)
            window.Mode = Window.ModeEnum.Windowed;
        window.Size = resolution;

        var usable = DisplayServer.ScreenGetUsableRect(screen);
        if (!usable.HasArea()) return;
        var framePosition = window.GetPositionWithDecorations();
        var maximumPosition = usable.Position + (usable.Size - window.GetSizeWithDecorations()).Max(Vector2I.Zero);
        window.Position += framePosition.Clamp(usable.Position, maximumPosition) - framePosition;
    }

    private void BindLanguage()
    {
        _language = GetNode<Button>("Language");
        _languageOptions = GetNode<Panel>("LanguageOptions");
        _englishChoice = _languageOptions.GetNode<Button>("English");
        _chineseChoice = _languageOptions.GetNode<Button>("Chinese");
        ApplyLanguage(_config.GetValue("display", "language", English).AsString() == Chinese ? Chinese : English);

        _language.Pressed += () => SetLanguageOptions(!_languageOptions.Visible, restoreFocus: true);
        _englishChoice.Pressed += () => SelectLanguage(English);
        _chineseChoice.Pressed += () => SelectLanguage(Chinese);
        VisibilityChanged += () =>
        {
            if (!IsVisibleInTree())
                SetLanguageOptions(false);
        };
    }

    public override void _Input(InputEvent input)
    {
        if (!_languageOptions.IsVisibleInTree()) return;

        if (input.IsActionPressed("ui_cancel"))
        {
            SetLanguageOptions(false, restoreFocus: true);
            GetViewport().SetInputAsHandled();
        }
        else if (input is InputEventMouseButton { Pressed: true } click &&
            !_language.GetGlobalRect().HasPoint(click.Position) &&
            !_languageOptions.GetGlobalRect().HasPoint(click.Position))
        {
            SetLanguageOptions(false, restoreFocus: true);
        }
    }

    private void SetLanguageOptions(bool expanded, bool restoreFocus = false)
    {
        _languageOptions.Visible = expanded;
        _language.SetPressedNoSignal(expanded);
        _language.GetNode<Line2D>("ChevronDown").Visible = !expanded;
        _language.GetNode<Line2D>("ChevronUp").Visible = expanded;
        if (!IsVisibleInTree()) return;
        if (expanded)
            (TranslationServer.GetLocale() == Chinese ? _chineseChoice : _englishChoice).GrabFocus();
        else if (restoreFocus)
            _language.GrabFocus();
    }

    private void SelectLanguage(string locale)
    {
        SetLanguageOptions(false, restoreFocus: true);
        if (TranslationServer.GetLocale() == locale) return;
        ApplyLanguage(locale);
        Save("display", "language", locale);
        LanguageChanged?.Invoke();
    }

    private void ApplyLanguage(string locale)
    {
        bool chinese = locale == Chinese;
        _language.Text = (chinese ? _chineseChoice : _englishChoice).Text;
        _englishChoice.GetNode<ColorRect>("Selected").Visible = !chinese;
        _chineseChoice.GetNode<ColorRect>("Selected").Visible = chinese;
        TranslationServer.SetLocale(locale);
        GetTree().Root.Title = UiText.Translate("Backpack Survivors");
    }

    private void BindVolume(string name, string bus, string key)
    {
        var slider = GetNode<HSlider>(name);
        var percent = GetNode<Label>(name + "Value");
        int index = AudioServer.GetBusIndex(bus);

        void Apply(double value)
        {
            percent.Text = $"{value:0}%";
            AudioServer.SetBusMute(index, value == 0);
            AudioServer.SetBusVolumeDb(index, Mathf.LinearToDb((float)Mathf.Max(value / 100, 0.0001)));
        }

        slider.Value = (double)_config.GetValue("audio", key, 100.0);
        Apply(slider.Value);
        slider.ValueChanged += value =>
        {
            Apply(value);
            Save("audio", key, value);
        };
    }

    private Button BindToggle(Button toggle, string section, string key)
    {
        var onTrack = toggle.GetNode<Panel>("OnTrack");
        var offTrack = toggle.GetNode<Panel>("OffTrack");
        void ShowState(bool enabled)
        {
            onTrack.Visible = enabled;
            offTrack.Visible = !enabled;
        }

        toggle.ButtonPressed = (bool)_config.GetValue(section, key, true);
        ShowState(toggle.ButtonPressed);
        toggle.Toggled += enabled =>
        {
            ShowState(enabled);
            Save(section, key, enabled);
        };
        return toggle;
    }

    private void Save(string section, string key, Variant value)
    {
        _config.SetValue(section, key, value);
        var error = _config.Save(Path);
        if (error != Error.Ok)
            GD.PushWarning($"Could not save player settings ({error}).");
    }
}
