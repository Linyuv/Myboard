using System.IO;
using System.Text.Json;

namespace Linboard;

public sealed class AppSettings
{
    public string PenColor { get; set; } = "#1E2A38";
    public double PenSize { get; set; } = 4;
    public double EraserSize { get; set; } = 28;
    public bool LassoErase { get; set; }
    public string BackgroundColor { get; set; } = "#FFFFFF";
    public bool PalmErase { get; set; } = true;
    public double PalmThreshold { get; set; } = 80;
    public bool Multi { get; set; }

    public void Normalize()
    {
        if (PenSize <= 0) PenSize = 4;
        if (EraserSize < 8) EraserSize = 8;
        if (EraserSize > 140) EraserSize = 140;
        if (PalmThreshold < 4) PalmThreshold = 4;
        if (string.IsNullOrWhiteSpace(PenColor)) PenColor = "#1E2A38";
        if (string.IsNullOrWhiteSpace(BackgroundColor)) BackgroundColor = "#FFFFFF";
    }
}

public static class SettingsStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    private static string FilePath
    {
        get
        {
            var folder = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "WangYueBoard");
            return Path.Combine(folder, "settings.json");
        }
    }

    private static string LegacyFilePath
    {
        get
        {
            var folder = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "Linboard");
            return Path.Combine(folder, "settings.json");
        }
    }

    public static AppSettings Load()
    {
        var loaded = TryLoad(FilePath);
        if (loaded != null) return loaded;

        // 从旧名称 Linboard 迁移设置。
        var legacy = TryLoad(LegacyFilePath);
        if (legacy != null)
        {
            Save(legacy);
            return legacy;
        }

        return new AppSettings();
    }

    private static AppSettings? TryLoad(string path)
    {
        try
        {
            if (!File.Exists(path)) return null;
            var text = File.ReadAllText(path);
            var loaded = JsonSerializer.Deserialize<AppSettings>(text, JsonOptions);
            if (loaded == null) return null;
            loaded.Normalize();
            return loaded;
        }
        catch
        {
            // 设置文件损坏时回退到默认值。
            return null;
        }
    }

    public static void Save(AppSettings settings)
    {
        try
        {
            var folder = Path.GetDirectoryName(FilePath);
            if (!string.IsNullOrEmpty(folder))
            {
                Directory.CreateDirectory(folder);
            }
            File.WriteAllText(FilePath, JsonSerializer.Serialize(settings, JsonOptions));
        }
        catch
        {
            // 持久化失败不应影响白板本身。
        }
    }
}
