using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using Godot;

internal enum Discovery { Unknown, Seen, Owned }

internal sealed class CodexProgress
{
    private readonly Dictionary<string, Discovery> _entries = new();
    private readonly string? _path;

    // Embedded test scenes keep their progress in memory unless given an isolated path.
    internal CodexProgress(string? path = null)
    {
        _path = path;
        if (path == null || !File.Exists(path)) return;
        try
        {
            _entries = JsonSerializer.Deserialize<Dictionary<string, Discovery>>(File.ReadAllText(path)) ?? new();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            GD.PushWarning($"Cannot read codex: {error.Message}");
        }
    }

    internal Discovery this[string key] => _entries.GetValueOrDefault(key);
    internal static string ModuleKey(Module module) => "module/" + module.DeviceScene;
    internal static string Character(ModuleRole role) => "character/" + role;
    internal static string Study(ModuleRole role, Tech tech) => $"study/{role}/{tech}";
    internal static string Animal(AnimalKind kind, int level) => $"animal/{kind}/{level}";
    internal static string Foe(Enemy enemy) => "enemy/" + (enemy.Special?.Kind.ToString() ?? enemy.Kind.ToString());

    internal void Mark(string key, Discovery state = Discovery.Owned)
    {
        if (this[key] >= state) return;
        _entries[key] = state;
        if (_path == null) return;
        try
        {
            File.WriteAllText(_path + ".tmp", JsonSerializer.Serialize(_entries));
            File.Move(_path + ".tmp", _path, overwrite: true);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            GD.PushWarning($"Cannot save codex: {error.Message}");
        }
    }
}

public partial class Main
{
    private CodexProgress _codex = null!;
    private string _codexOrigin = "MainMenu";
    private ModuleRole CurrentRole => _druid ? ModuleRole.Druid : _gambler ? ModuleRole.Gambler : ModuleRole.Engineer;

    private void BindCodex()
    {
        _codex = new CodexProgress(GetParent() is Window ? ProjectSettings.GlobalizePath("user://codex.json") : null);
        var page = GetNode<CodexPage>("Codex");
        GetNode<Button>("MainMenu/Codex").Pressed += OpenCodex;
        GetNode<Button>("Shop/Codex").Pressed += OpenCodex;
        page.GetNode<Button>("Back").Pressed += CloseCodex;
    }

    private void OpenCodex()
    {
        if (InputLocked || (_screen.Name != "MainMenu" &&
            (_screen.Name != "Shop" || !CanShop || _floating.Following))) return;
        _codexOrigin = _screen.Name;
        GetNode<CodexPage>("Codex").Open(_codex, _researchPanel);
        ShowScreen("Codex", "Tabs/Modules");
    }

    private void CloseCodex()
    {
        if (!InputLocked && _screen.Name == "Codex") ShowScreen(_codexOrigin, "Codex");
    }

    private void RecordCodexStart()
    {
        _codex.Mark(CodexProgress.Character(CurrentRole));
        foreach (var item in _backpack.Items) _codex.Mark(CodexProgress.ModuleKey(item.Module));
        if (_research.Catalog.ContainsKey(Tech.BaseI)) _codex.Mark(CodexProgress.Study(CurrentRole, Tech.BaseI));
    }

    private void RestockShop()
    {
        _stock.Refresh(_research, _wave);
        for (int i = 0; i < ShopStock.SlotCount; i++)
            if (_stock[i] is { } offer) _codex.Mark(CodexProgress.ModuleKey(offer.Module), Discovery.Seen);
    }
}
