using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;

// Проект внутри пресета (мод, ресурспак или шейдер с Modrinth).
class PresetProject
{
    public string ProjectId { get; set; } = "";
    public string Title { get; set; } = "";
    public string Type { get; set; } = "mod";   // mod, resourcepack, shader
}

// Пресет: набор проектов (модовый или ресурс-паковый) либо системный (файл настроек игры).
class Preset
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..8];
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public string Kind { get; set; } = "mods";   // mods, resources, system
    public DateTimeOffset Created { get; set; } = DateTimeOffset.Now;
    public List<PresetProject> Projects { get; set; } = new();

    // Только для системного пресета
    public string SourceProfile { get; set; } = "";
    public string GameVersion { get; set; } = "";
    public string OptionsText { get; set; } = "";
}

static class PresetStore
{
    static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    public static List<Preset> Load()
    {
        if (!File.Exists(Paths.PresetsFile)) return new List<Preset>();

        try
        {
            return JsonSerializer.Deserialize<List<Preset>>(File.ReadAllText(Paths.PresetsFile), Options) ?? new List<Preset>();
        }
        catch (JsonException ex)
        {
            // не затираем повреждённый файл молча: пользователь мог поправить его вручную
            throw new Exception($"Файл {Paths.PresetsFile} повреждён: {ex.Message}");
        }
    }

    public static void Save(List<Preset> presets)
        => File.WriteAllText(Paths.PresetsFile, JsonSerializer.Serialize(presets, Options));
}

record SystemPresetResult(bool Applied, string Message);

static class PresetManager
{
    public static string KindName(string kind) => kind switch
    {
        "mods" => "Модовый пресет",
        "resources" => "Пресет ресурсов",
        "system" => "Системный пресет",
        _ => kind
    };

    // ---------- модовые и ресурс-паковые пресеты ----------

    // При запуске докачивает проекты пресетов профиля, которых ещё нет, и предупреждает о неподходящих.
    public static async Task SyncAsync(Profile profile)
    {
        if (profile.PresetIds.Count == 0) return;

        try
        {
            var presets = PresetStore.Load()
                .Where(p => p.Kind != "system" && profile.PresetIds.Contains(p.Id))
                .ToList();
            if (presets.Count == 0) return;

            Ui.Section("Пресеты");
            foreach (var preset in presets)
            {
                if (preset.Kind == "mods" && profile.Loader == "")
                {
                    Ui.Warn($"Пресет «{preset.Name}» пропущен: у профиля нет загрузчика модов.");
                    continue;
                }

                var missing = preset.Projects.Where(p => !InstanceMods.IsInstalled(profile, p.ProjectId)).ToList();
                if (missing.Count == 0) continue;

                Ui.Info($"«{preset.Name}»: нужно скачать {missing.Count} из {preset.Projects.Count}");
                var unsupported = new List<string>();

                foreach (var project in missing)
                {
                    bool installed = await Modrinth.TryInstallProjectAsync(profile, project.ProjectId, project.Type);
                    if (!installed) unsupported.Add(project.Title);
                }

                if (unsupported.Count > 0)
                {
                    string target = $"Minecraft {profile.GameVersion}" + (preset.Kind == "mods" ? $" ({profile.Loader})" : "");
                    Ui.Warn($"Пресет «{preset.Name}»: не поддерживают {target}: {string.Join(", ", unsupported)}");
                }
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            Ui.Warn("Нет соединения с Modrinth: недостающие проекты пресетов скачаются при следующем запуске.");
        }
        catch (Exception ex)
        {
            Ui.Warn("Пресеты не применены: " + ex.Message);
        }
    }

    // ---------- системный пресет (файл настроек игры) ----------

    public static Preset? GetSystemPreset()
        => PresetStore.Load().FirstOrDefault(p => p.Kind == "system");

    static string OptionsPath(Profile profile)
        => Path.Combine(Paths.InstanceDir(profile.ProfileName), "options.txt");

    // Делает настройки игры этого профиля системным пресетом для всех новых профилей.
    public static (bool Ok, string Message) SaveSystemPreset(Profile profile)
    {
        string path = OptionsPath(profile);
        if (!File.Exists(path))
        {
            return (false, "У профиля ещё нет файла настроек (options.txt). Запусти игру, измени настройки, закрой её и повтори.");
        }

        string text;
        try
        {
            text = File.ReadAllText(path);
        }
        catch (IOException)
        {
            return (false, "Не удалось прочитать options.txt: закрой игру и повтори.");
        }

        var all = PresetStore.Load();
        all.RemoveAll(p => p.Kind == "system");
        all.Add(new Preset
        {
            Name = "Системный пресет",
            Description = $"Настройки игры из профиля «{profile.ProfileName}»",
            Kind = "system",
            SourceProfile = profile.ProfileName,
            GameVersion = profile.GameVersion,
            OptionsText = SanitizeOptions(text)
        });
        PresetStore.Save(all);

        return (true, $"Готово: новые профили Minecraft получат настройки игры из «{profile.ProfileName}» (Minecraft {profile.GameVersion}).");
    }

    public static bool RemoveSystemPreset()
    {
        var all = PresetStore.Load();
        int removed = all.RemoveAll(p => p.Kind == "system");
        if (removed > 0) PresetStore.Save(all);
        return removed > 0;
    }

    // Убираем то, что привязано к конкретной сборке: список ресурспаков и последний сервер.
    static string SanitizeOptions(string text)
        => Regex.Replace(text, @"^(resourcePacks|incompatibleResourcePacks|lastServer):.*\r?\n?", "", RegexOptions.Multiline);

    // Для нового профиля копирует файл настроек из системного пресета, если версия игры его поддерживает.
    // Вернёт null, если системного пресета нет или у профиля уже есть свои настройки.
    public static async Task<SystemPresetResult?> ApplySystemPresetAsync(Profile profile)
    {
        if (profile.IsShortcut) return null;

        var preset = GetSystemPreset();
        if (preset == null || preset.OptionsText == "") return null;

        string target = OptionsPath(profile);
        if (File.Exists(target)) return null; // сборка принесла свои настройки

        var (ok, reason) = await CheckSupportAsync(preset.GameVersion, profile.GameVersion);
        if (!ok)
        {
            return new SystemPresetResult(false,
                $"Системный пресет не применён: {reason} Для Minecraft {profile.GameVersion} останутся стандартные настройки игры.");
        }

        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        File.WriteAllText(target, preset.OptionsText);
        return new SystemPresetResult(true, $"Применён системный пресет: настройки игры из «{preset.SourceProfile}».");
    }

    // Файл настроек можно читать в той же или более новой версии игры, но не в более старой.
    static async Task<(bool Ok, string Reason)> CheckSupportAsync(string sourceVersion, string targetVersion)
    {
        if (sourceVersion == targetVersion) return (true, "");

        var source = await Installer.GetReleaseTimeAsync(sourceVersion);
        var target = await Installer.GetReleaseTimeAsync(targetVersion);

        bool? targetIsNewerOrSame = null;
        if (source != null && target != null)
        {
            targetIsNewerOrSame = target >= source;
        }
        else if (Version.TryParse(sourceVersion, out var sourceNumber) && Version.TryParse(targetVersion, out var targetNumber))
        {
            targetIsNewerOrSame = targetNumber >= sourceNumber;
        }

        if (targetIsNewerOrSame == null) return (false, "не удалось сравнить версии игры.");
        if (targetIsNewerOrSame == false)
        {
            return (false, $"настройки сохранены в Minecraft {sourceVersion}, а {targetVersion} старше и может их не прочитать.");
        }
        return (true, "");
    }
}
