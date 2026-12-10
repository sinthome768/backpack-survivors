using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Godot;

internal sealed record HistoryPurchase(string Item, int UpgradeLevel, int OrePaid);

internal sealed class HistoryWave
{
    public int Number { get; init; }
    public string Result { get; set; } = "unfinished";
    public int StartHealth { get; init; }
    public int LowestHealth { get; set; }
    public int LastHealth { get; set; }
    public int MaxHealth { get; set; }
    public int BaseOre { get; set; }
    public int DeviceOre { get; set; }
    public int BountyOre { get; set; }
    public int[]? Dice { get; set; }
    public int[]? ResearchDice { get; set; }
    public int OreEarned => BaseOre + DeviceOre + BountyOre + (Dice?.Sum() ?? 0);
    public int ResearchEarned { get; set; }
    public int ExperienceEarned { get; set; }
    public int Kills { get; set; }
    public List<HistoryPurchase> PurchasesAfterWave { get; init; } = new();
}

internal sealed class RunHistory
{
    public int SchemaVersion { get; init; } = 1;
    public Guid RunId { get; init; } = Guid.NewGuid();
    public DateTimeOffset StartedAt { get; init; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; }
    public string Result { get; set; } = "unfinished";
    public List<HistoryWave> Waves { get; init; } = new();

    internal static string Folder => ProjectSettings.GlobalizePath("user://run_history");
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = true
    };

    internal void Save()
    {
        UpdatedAt = DateTimeOffset.UtcNow;
        string path = Path.Combine(Folder, $"{StartedAt:yyyyMMdd-HHmmss}-{RunId:N}.json");
        try
        {
            Directory.CreateDirectory(Folder);
            File.WriteAllText(path + ".tmp", JsonSerializer.Serialize(this, Json));
            File.Move(path + ".tmp", path, overwrite: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            GD.PushError($"Cannot save run history: {e.Message}");
        }
    }

    internal static List<RunHistory> LoadAll()
    {
        var runs = new List<RunHistory>();
        try
        {
            if (!Directory.Exists(Folder)) return runs;
            foreach (string file in Directory.EnumerateFiles(Folder, "*.json"))
            {
                try
                {
                    var run = JsonSerializer.Deserialize<RunHistory>(File.ReadAllText(file), Json);
                    if (run is { SchemaVersion: 1, Waves.Count: > 0 } &&
                        run.Waves.All(w => w?.PurchasesAfterWave != null &&
                            w.PurchasesAfterWave.All(p => !string.IsNullOrEmpty(p?.Item))))
                        runs.Add(run);
                }
                catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
                {
                    GD.PushWarning($"Cannot read run history {file}: {e.Message}");
                }
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            GD.PushWarning($"Cannot list run history: {e.Message}");
        }
        return runs.OrderByDescending(r => r.StartedAt).ToList();
    }
}
