using System.Text.Json;

// Где лежит корневая папка данных лаунчера (профили, пресеты, настройки, файлы Minecraft, Java).
// Выбор пользователя запоминается в %APPDATA%\FreeDomMCLauncher\location.json: этот маленький файл
// всегда лежит в одном и том же месте, даже если сама корневая папка находится на другом диске.
// Этот файл используют и лаунчер, и установщик.
static class LauncherLocation
{
    public static string BootstrapDir
        => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "FreeDomMCLauncher");

    // Корневая папка по умолчанию: %APPDATA%\FreeDomMCLauncher
    public static string DefaultRoot => BootstrapDir;

    static string FilePath => Path.Combine(BootstrapDir, "location.json");

    // Сохранённая корневая папка или null, если пользователь ещё ничего не выбирал.
    public static string? TryLoad()
    {
        try
        {
            if (!File.Exists(FilePath)) return null;

            using var document = JsonDocument.Parse(File.ReadAllText(FilePath));
            string? root = document.RootElement.GetProperty("DataRoot").GetString();
            return string.IsNullOrWhiteSpace(root) ? null : root;
        }
        catch
        {
            return null;
        }
    }

    public static void Save(string root)
    {
        Directory.CreateDirectory(BootstrapDir);
        string json = JsonSerializer.Serialize(new { DataRoot = root }, new JsonSerializerOptions { WriteIndented = true });
        File.WriteAllText(FilePath, json);
    }

    // Забывает выбор (используется при удалении корневой папки).
    public static void Forget()
    {
        try
        {
            if (File.Exists(FilePath)) File.Delete(FilePath);
        }
        catch
        {
            // не критично
        }
    }
}
