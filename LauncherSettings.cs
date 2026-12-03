using System.Text.Encodings.Web;
using System.Text.Json;

// Настройки самого лаунчера (не профилей). Хранятся в launcher_settings.json.
class LauncherSettings
{
    public string AccentColor { get; set; } = "White";

    public static LauncherSettings Current { get; private set; } = new();

    static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    public static ConsoleColor Accent
        => Enum.TryParse<ConsoleColor>(Current.AccentColor, out var color) ? color : ConsoleColor.White;

    // Читает настройки и применяет акцентный цвет к интерфейсу.
    public static void Apply()
    {
        Load();
        Ui.Accent = Accent;
    }

    public static void Load()
    {
        try
        {
            if (File.Exists(Paths.SettingsFile))
            {
                Current = JsonSerializer.Deserialize<LauncherSettings>(File.ReadAllText(Paths.SettingsFile), Options) ?? new();
            }
        }
        catch
        {
            Current = new();
        }
    }

    public static void Save()
        => File.WriteAllText(Paths.SettingsFile, JsonSerializer.Serialize(Current, Options));
}
