using System;
using Godot;

public partial class FeedbackButton : Button
{
    internal event Action? Hovered;
    private StyleBoxFlat _rest = null!;
    private StyleBoxFlat _hover = null!;
    private StyleBoxFlat _surface = null!;
    private Tween? _light;
    private Tween? _rebound;
    private float _brightness;
    private float _depth;

    public override void _Ready()
    {
        _rest = (StyleBoxFlat)GetThemeStylebox("normal");
        _hover = (StyleBoxFlat)GetThemeStylebox("hover");
        _surface = (StyleBoxFlat)_rest.Duplicate();
        AddThemeStyleboxOverride("normal", _surface);
        AddThemeStyleboxOverride("hover", _surface);
        MouseEntered += () =>
        {
            if (Disabled) return;
            FadeTo(1);
            Hovered?.Invoke();
        };
        MouseExited += () => FadeTo(0);
        ButtonDown += () =>
        {
            _rebound?.Kill();
            SetDepth(2);
        };
        ButtonUp += () =>
        {
            _rebound?.Kill();
            _rebound = CreateTween().SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
            _rebound.TweenMethod(Callable.From<float>(SetDepth), _depth, 0f, 0.09);
        };
        VisibilityChanged += () =>
        {
            if (IsVisibleInTree()) return;
            _light?.Kill();
            _rebound?.Kill();
            SetDepth(0);
            SetBrightness(0);
        };
    }

    private void FadeTo(float target)
    {
        _light?.Kill();
        _light = CreateTween().SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.Out);
        _light.TweenMethod(Callable.From<float>(SetBrightness), _brightness, target, 0.08);
    }

    private void SetBrightness(float value)
    {
        _brightness = value;
        _surface.BorderColor = _rest.BorderColor.Lerp(_hover.BorderColor, value);
        _surface.BgColor = _rest.BgColor.Lerp(_hover.BgColor, value);
    }

    private void SetDepth(float depth)
    {
        float pixels = Mathf.Round(depth);
        Position += Vector2.Down * (pixels - _depth);
        _depth = pixels;
    }

    // Keep the original clickable rectangle while the artwork travels.
    public override bool _HasPoint(Vector2 point) =>
        new Rect2(Vector2.Zero, Size).HasPoint(point + Vector2.Down * _depth);
}
