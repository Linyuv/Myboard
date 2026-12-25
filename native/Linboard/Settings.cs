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
                "Linboard");
            return Path.Combine(folder, "settings.json");
        }
    }

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                var text = File.ReadAllText(FilePath);
                var loaded = JsonSerializer.Deserialize<AppSettings>(text, JsonOptions);
                if (loaded != null)
                {
                    loaded.Normalize();
                    return loaded;
                }
            }
        }
        catch
        {
            // 设置文件损坏时直接回退到默认值。
        }

        return new AppSettings();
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
