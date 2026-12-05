using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

class Profile
{
    public string ProfileName { get; set; } = "";
    public string ProfileLink { get; set; } = "";          // путь к ярлыку/программе (необязательно)
    public string ProfileDescription { get; set; } = "";
    public string GameVersion { get; set; } = "";          // версия Minecraft, например 1.21.1
    public string Username { get; set; } = "Player";
    public int MemoryMb { get; set; } = 2048;              // максимум (-Xmx)
    public int MinMemoryMb { get; set; } = 512;            // стартовый объём (-Xms)
    public string JvmArgs { get; set; } = "";              // свои флаги Java через пробел
    public string JavaPath { get; set; } = "auto";         // auto = скачать нужную, java = из PATH, или путь
    public string Loader { get; set; } = "";               // "", fabric, quilt, forge, neoforge
    public string LoaderVersion { get; set; } = "";
    public List<string> PresetIds { get; set; } = new();   // применённые пресеты (id из Presets.json)
    public string SkinId { get; set; } = "";               // надетый скин из гардероба (id)

    [JsonIgnore]
    public bool IsShortcut => ProfileLink != "" && GameVersion == "";
}

static class Paths
{
    // Корневая папка данных лаунчера: профили, пресеты, настройки, файлы Minecraft и Java.
    // По умолчанию %APPDATA%\FreeDomMCLauncher; выбор запоминается в LauncherLocation.
    public static string DataRoot { get; set; } = LauncherLocation.DefaultRoot;

    public static string ProfilesFile => Path.Combine(DataRoot, "profiles.json");
    public static string SettingsFile => Path.Combine(DataRoot, "launcher_settings.json");
    public static string PresetsFile => Path.Combine(DataRoot, "Presets.json");

    // Папка с файлами Minecraft (версии, библиотеки, ресурсы, Java, сборки)
    public static string Root => Path.Combine(DataRoot, "minecraft");
    // Гардероб скинов: PNG-файлы и skins.json
    public static string SkinsDir => Path.Combine(DataRoot, "Skins");

    public static string Versions => Path.Combine(Root, "versions");
    public static string Libraries => Path.Combine(Root, "libraries");
    public static string Assets => Path.Combine(Root, "assets");
    public static string Instances => Path.Combine(Root, "instances");

    public static string InstanceDir(string profileName)
    {
        char[] bad = Path.GetInvalidFileNameChars();
        string safe = string.Concat(profileName.Select(c => bad.Contains(c) ? '_' : c));
        return Path.Combine(Instances, safe);
    }
}

static class ProfileStore
{
    static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    public static List<Profile> Load()
    {
        if (!File.Exists(Paths.ProfilesFile))
        {
            File.WriteAllText(Paths.ProfilesFile, "[]");
        }
        string json = File.ReadAllText(Paths.ProfilesFile);
        return JsonSerializer.Deserialize<List<Profile>>(json, Options) ?? new List<Profile>();
    }

    public static void Save(List<Profile> profiles)
    {
        File.WriteAllText(Paths.ProfilesFile, JsonSerializer.Serialize(profiles, Options));
    }
}

static class JvmPresets
{
    // Набор флагов G1GC, который часто используют для Minecraft с большим объёмом памяти
    public const string Optimized =
        "-XX:+UseG1GC -XX:+ParallelRefProcEnabled -XX:MaxGCPauseMillis=200 " +
        "-XX:+UnlockExperimentalVMOptions -XX:+DisableExplicitGC " +
        "-XX:G1NewSizePercent=30 -XX:G1MaxNewSizePercent=40 -XX:G1HeapRegionSize=8M " +
        "-XX:G1ReservePercent=20 -XX:G1HeapWastePercent=5 -XX:G1MixedGCCountTarget=4 " +
        "-XX:InitiatingHeapOccupancyPercent=15 -XX:G1MixedGCLiveThresholdPercent=90 " +
        "-XX:G1RSetUpdatingPauseTimePercent=5 -XX:SurvivorRatio=32 " +
        "-XX:+PerfDisableSharedMem -XX:MaxTenuringThreshold=1";
}
