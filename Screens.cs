using System.Diagnostics;
using System.Text.RegularExpressions;

// Экраны раздела: каждый раздел — отдельный «экран» на всю консоль.
static partial class Screens
{
    public static List<Profile> Profiles = new();

    static void Save() => ProfileStore.Save(Profiles);

    static Profile? Find(string name)
        => Profiles.FirstOrDefault(p => p.ProfileName.Equals(name, StringComparison.OrdinalIgnoreCase));

    static string Describe(Profile p)
        => p.IsShortcut ? "ярлык" : $"Minecraft {p.GameVersion}" + (p.Loader != "" ? $" + {p.Loader}" : "");

    static string JavaLabel(string java)
        => java is "" or "auto" ? "автоматически (скачается нужная)" : java == "java" ? "из PATH" : java;

    static string Short(string text, int max = 40)
        => text.Length > max ? text[..(max - 1)] + "…" : text;

    // Выбор профиля из списка. Вернёт null, если список пуст или нажат Esc.
    static Profile? Pick(string title, bool minecraftOnly)
    {
        Ui.Screen(title);
        var list = Profiles.Where(p => !minecraftOnly || !p.IsShortcut).ToList();
        if (list.Count == 0)
        {
            Ui.Warn(minecraftOnly ? "Нет сборок Minecraft. Создай её в главном меню." : "Профилей пока нет. Создай первый в главном меню.");
            Ui.Pause();
            return null;
        }

        Ui.WriteLine("  Выбери профиль:", ConsoleColor.White);
        Console.WriteLine();
        int index = Ui.Menu(list.Select(p => $"{p.ProfileName,-24} {Describe(p)}").ToList());
        return index < 0 ? null : list[index];
    }

    static void ShowCard(Profile p)
    {
        var rows = new List<(string Label, string Value)>();
        if (p.IsShortcut)
        {
            rows.Add(("Тип", "Ярлык или программа"));
            rows.Add(("Путь", p.ProfileLink));
        }
        else
        {
            rows.Add(("Minecraft", p.GameVersion));
            rows.Add(("Загрузчик", p.Loader == "" ? "нет" : $"{p.Loader} {p.LoaderVersion}"));
            rows.Add(("Ник", p.Username));
            rows.Add(("Память", $"{p.MinMemoryMb}–{p.MemoryMb} МБ"));
            rows.Add(("Java", JavaLabel(p.JavaPath)));
            if (p.JvmArgs != "") rows.Add(("Флаги Java", p.JvmArgs));
            if (p.PresetIds.Count > 0) rows.Add(("Пресеты", PresetNames(p)));
            rows.Add(("Статус", GameLauncher.IsRunning(p.ProfileName) ? "запущена" : "остановлена"));
        }
        if (p.ProfileDescription != "") rows.Add(("Описание", p.ProfileDescription));
        Ui.Card(p.ProfileName, rows);
    }

    // ---------- Играть ----------

    public static async Task PlayAsync()
    {
        var profile = Pick("Играть", false);
        if (profile != null) await LaunchAsync(profile);
    }

    static async Task LaunchAsync(Profile profile)
    {
        Ui.Screen("Запуск  ›  " + profile.ProfileName);
        try
        {
            if (profile.IsShortcut)
            {
                Process.Start(new ProcessStartInfo { FileName = profile.ProfileLink, UseShellExecute = true });
                Ui.Ok("Запущено.");
            }
            else
            {
                await GameLauncher.LaunchAsync(profile);
                Ui.Ok("Игра запускается, окно появится через несколько секунд.");
            }
        }
        catch (Exception ex)
        {
            Ui.Error(ex.Message);
        }
        Ui.Pause();
    }

    // ---------- Список профилей ----------

    public static async Task ProfilesAsync()
    {
        while (true)
        {
            Ui.Screen("Список профилей");
            if (Profiles.Count == 0)
            {
                Ui.Warn("Профилей пока нет. Создай первый в главном меню.");
                Ui.Pause();
                return;
            }

            int index = Ui.Menu(Profiles.Select(p => $"{p.ProfileName,-24} {Describe(p)}").ToList());
            if (index < 0) return;
            await ProfileAsync(Profiles[index]);
        }
    }

    static async Task ProfileAsync(Profile p)
    {
        while (Profiles.Contains(p))
        {
            Ui.Screen("Профиль  ›  " + p.ProfileName);
            ShowCard(p);

            string[] items = p.IsShortcut
                ? new[] { "Запустить", "Удалить", "Назад" }
                : new[] { "Запустить", "Лог игры", "Настройки", "Моды и ресурсы (Modrinth)", "Список модов", "Скин и гардероб", "Удалить", "Назад" };

            int index = Ui.Menu(items);
            if (index < 0 || items[index] == "Назад") return;

            switch (items[index])
            {
                case "Запустить": await LaunchAsync(p); break;
                case "Лог игры": ShowLog(p); break;
                case "Настройки": Settings(p); break;
                case "Моды и ресурсы (Modrinth)": await ModrinthAsync(p); break;
                case "Список модов": ListMods(p); break;
                case "Скин и гардероб": await WardrobeAsync(p); break;
                case "Удалить": Delete(p); break;
            }
        }
    }

    // ---------- Создание профиля ----------

    public static async Task CreateAsync()
    {
        Ui.Screen("Создание профиля");
        try
        {
            Ui.WriteLine("  Что создаём?", ConsoleColor.White);
            int type = Ui.Menu(new[]
            {
                "Minecraft с нуля (версия и загрузчик на выбор)",
                "Импорт сборки из файла .mrpack",
                "Ярлык или программа"
            }, hint: "↑↓ выбор   Enter — выбрать   Esc — отмена");
            if (type < 0) return;

            if (type == 1)
            {
                await ImportMrpackAsync();
                return;
            }

            var profile = new Profile();

            profile.ProfileName = Ui.Prompt("Название профиля");
            if (profile.ProfileName == "")
            {
                Ui.Warn("Название не может быть пустым.");
                Ui.Pause();
                return;
            }
            if (Find(profile.ProfileName) != null)
            {
                Ui.Warn("Профиль с таким названием уже есть.");
                Ui.Pause();
                return;
            }

            if (type == 2)
            {
                Console.WriteLine();
                profile.ProfileLink = Ui.PromptFile("Ярлык или программа", "Выбери ярлык или программу",
                    ("Ярлыки и программы", "*.lnk;*.exe;*.bat;*.cmd;*.jar"));
                if (profile.ProfileLink == "")
                {
                    Ui.Warn("Файл не выбран, профиль не создан.");
                    Ui.Pause();
                    return;
                }
            }
            else
            {
                string latest = "";
                try { latest = await Installer.GetLatestReleaseAsync(); } catch { }

                profile.GameVersion = Ui.Prompt("Версия Minecraft", latest);
                if (profile.GameVersion == "")
                {
                    Ui.Warn("Версия не указана.");
                    Ui.Pause();
                    return;
                }

                Console.WriteLine();
                Ui.WriteLine("  Загрузчик модов", ConsoleColor.White);
                int loader = Ui.Menu(new[] { "Без модов (чистый Minecraft)", "Fabric", "Quilt", "Forge", "NeoForge" }, hint: "↑↓ выбор   Enter — выбрать");
                profile.Loader = loader switch { 1 => "fabric", 2 => "quilt", 3 => "forge", 4 => "neoforge", _ => "" };
                if (profile.Loader != "")
                {
                    Ui.Info("Ищу последнюю версию загрузчика…");
                    string latestLoader = await LoaderInstaller.ResolveLatestAsync(profile.Loader, profile.GameVersion);
                    profile.LoaderVersion = Ui.Prompt("Версия загрузчика", latestLoader);
                }

                string nick = Ui.Prompt("Ник игрока", "Player");
                profile.Username = Regex.IsMatch(nick, "^[A-Za-z0-9_]{3,16}$") ? nick : "Player";

                bool memoryOk = int.TryParse(Ui.Prompt("Память, МБ", "2048"), out int memory) && memory >= 512;
                profile.MemoryMb = memoryOk ? memory : 2048;

                Console.WriteLine();
                profile.JavaPath = PickJava("auto");
            }

            profile.ProfileDescription = Ui.Prompt("Описание (можно пропустить)");

            Profiles.Add(profile);
            Save();

            Console.WriteLine();
            Ui.Ok($"Профиль «{profile.ProfileName}» создан. Файлы игры скачаются при первом запуске.");
            await ReportSystemPresetAsync(profile);
        }
        catch (Exception ex)
        {
            Ui.Error(ex.Message);
        }
        Ui.Pause();
    }

    // Импорт сборки Modrinth из локального файла .mrpack.
    static async Task ImportMrpackAsync()
    {
        try
        {
            Ui.Screen("Импорт сборки  ›  .mrpack");
            string path = Ui.PromptFile("Файл сборки", "Выбери сборку Modrinth (.mrpack)", ("Сборки Modrinth", "*.mrpack"));
            if (path == "")
            {
                Ui.Pause();
                return;
            }
            path = path.Trim().Trim('"');

            string packName = Modrinth.ReadModpackName(path);
            Console.WriteLine();
            Ui.Ok($"Найдена сборка: {packName}");
            Console.WriteLine();

            string name = Ui.Prompt("Название профиля", packName);
            string nick = Ui.Prompt("Ник игрока", "Player");
            Console.WriteLine();

            Profile created = await Modrinth.ImportModpackFileAsync(path, name, n => Find(n) != null);
            created.Username = Regex.IsMatch(nick, "^[A-Za-z0-9_]{3,16}$") ? nick : "Player";

            // Сборкам обычно нужно больше памяти: 4 ГБ, если в системе не меньше 8 ГБ
            long totalMb = GC.GetGCMemoryInfo().TotalAvailableMemoryBytes / 1024 / 1024;
            created.MemoryMb = totalMb >= 8192 ? 4096 : 2048;

            Profiles.Add(created);
            Save();

            Console.WriteLine();
            Ui.Ok($"Профиль «{created.ProfileName}» создан: Minecraft {created.GameVersion}" +
                  (created.Loader != "" ? $" + {created.Loader}" : "") + ".");
            Ui.Info($"Память: {created.MemoryMb} МБ. Игра и загрузчик скачаются при первом запуске.");
            Ui.Info("Память и Java можно изменить в настройках профиля.");
            await ReportSystemPresetAsync(created);
        }
        catch (Exception ex)
        {
            Ui.Error(ex.Message);
        }
        Ui.Pause();
    }

    static string PickJava(string current)
    {
        Ui.WriteLine("  Java", ConsoleColor.White);
        int index = Ui.Menu(new[]
        {
            "Скачать нужную автоматически (рекомендуется)",
            "Использовать java из PATH",
            "Указать путь к java"
        }, hint: "↑↓ выбор   Enter — выбрать");

        switch (index)
        {
            case 0: return "auto";
            case 1: return "java";
            case 2:
                string path = Ui.PromptFile("Файл java", "Выбери java.exe", ("Java", "java.exe;java"));
                return path == "" ? current : path;
            default: return current;
        }
    }

    // ---------- Настройки ----------

    static readonly (ConsoleColor Color, string Name)[] AccentColors =
    {
        (ConsoleColor.White, "Белый (по умолчанию)"),
        (ConsoleColor.Yellow, "Жёлтый"),
        (ConsoleColor.DarkYellow, "Оранжевый (тёмно-жёлтый)"),
        (ConsoleColor.Red, "Красный"),
        (ConsoleColor.DarkRed, "Тёмно-красный"),
        (ConsoleColor.Magenta, "Пурпурный"),
        (ConsoleColor.DarkMagenta, "Тёмно-пурпурный"),
        (ConsoleColor.Blue, "Синий"),
        (ConsoleColor.DarkBlue, "Тёмно-синий"),
        (ConsoleColor.Cyan, "Бирюзовый"),
        (ConsoleColor.DarkCyan, "Тёмно-бирюзовый"),
        (ConsoleColor.Green, "Зелёный"),
        (ConsoleColor.DarkGreen, "Тёмно-зелёный"),
        (ConsoleColor.Gray, "Серый"),
        (ConsoleColor.DarkGray, "Тёмно-серый"),
        (ConsoleColor.Black, "Чёрный (на чёрном фоне не виден)")
    };

    // Раздел «Настройки»: профиль или сам лаунчер.
    public static void SettingsMenu()
    {
        while (true)
        {
            Ui.Screen("Настройки");
            int index = Ui.Menu(new[] { "Настройки профиля", "Настройки лаунчера" },
                hint: "↑↓ выбор   Enter — открыть   Esc — назад");
            if (index < 0) return;

            if (index == 0)
            {
                var profile = Pick("Настройки профиля", true);
                if (profile != null) Settings(profile);
            }
            else
            {
                LauncherSettingsScreen();
            }
        }
    }

    static void LauncherSettingsScreen()
    {
        string? message = null;

        while (true)
        {
            Ui.Screen("Настройки  ›  Лаунчер");
            if (message != null)
            {
                Ui.Ok(message);
                Console.WriteLine();
                message = null;
            }

            Ui.Card("О лаунчере", new[]
            {
                ("Версия", Ui.Version),
                ("Корневая папка", Paths.DataRoot),
                ("Файл профилей", Paths.ProfilesFile)
            });

            string colorName = AccentColors.First(c => c.Color == Ui.Accent).Name;
            string iconsState = LauncherSettings.Current.ProjectIcons ? "вкл" : "выкл";
            int index = Ui.Menu(new[]
            {
                $"Акцентный цвет      {colorName}",
                $"Значки проектов в поиске Modrinth (эксперимент)      {iconsState}",
                $"Язык      {LangFiles.List().FirstOrDefault(l => l.Code == Lang.Code)?.Name ?? Lang.Code}",
                "Скачать шаблон языка (.json)",
                "Открыть корневую папку"
            }, hint: "Enter — выбрать   Esc — назад");
            if (index < 0) return;

            if (index == 1)
            {
                LauncherSettings.Current.ProjectIcons = !LauncherSettings.Current.ProjectIcons;
                LauncherSettings.Save();
                message = !LauncherSettings.Current.ProjectIcons
                    ? "Значки проектов выключены."
                    : Terminal.SupportsTrueColor
                        ? "Значки проектов включены: они появятся в результатах поиска Modrinth."
                        : "Значки включены, но эта консоль не поддерживает 24-битные цвета, поэтому показываться они не будут.";
                continue;
            }

            if (index == 2)
            {
                string? code = PickLanguage();
                if (code != null)
                {
                    LauncherSettings.Current.Language = code;
                    LauncherSettings.Save();
                    LangFiles.Apply(code);
                    message = "Язык переключён.";
                }
                continue;
            }

            if (index == 3)
            {
                try
                {
                    string template = LangFiles.ExportTemplate();
                    message = "Шаблон языка сохранён: " + template + ". Переведи значения, смени код и название в meta, сохрани файл под своим именем (например, de.json) и выбери язык здесь.";
                    try { Process.Start(new ProcessStartInfo(LangFiles.Dir) { UseShellExecute = true }); }
                    catch { }
                }
                catch (Exception ex)
                {
                    message = "Не удалось сохранить шаблон: " + ex.Message;
                }
                continue;
            }

            if (index == 4)
            {
                try
                {
                    Process.Start(new ProcessStartInfo(Paths.DataRoot) { UseShellExecute = true });
                }
                catch (Exception ex)
                {
                    message = "Не удалось открыть папку: " + ex.Message;
                }
                continue;
            }

            Ui.Screen("Настройки  ›  Акцентный цвет");
            Ui.WriteLine("  Выбери акцентный цвет (рамки, выделение, логотип):", ConsoleColor.White);
            Console.WriteLine();

            int current = Array.FindIndex(AccentColors, c => c.Color == Ui.Accent);
            var items = AccentColors.Select(c => new RichItem(c.Name, Swatch: c.Color)).ToList();
            int pick = Ui.RichMenu(items, Math.Max(0, current), hint: "↑↓ выбор   Enter — применить   Esc — назад");
            if (pick < 0) continue;

            LauncherSettings.Current.AccentColor = AccentColors[pick].Color.ToString();
            LauncherSettings.Save();
            Ui.Accent = AccentColors[pick].Color;
            message = "Цвет сохранён и уже применён.";
        }
    }

    static void Settings(Profile p)
    {
        long totalMb = GC.GetGCMemoryInfo().TotalAvailableMemoryBytes / 1024 / 1024;
        string? message = null;
        bool messageIsWarning = false;

        while (true)
        {
            Ui.Screen("Настройки  ›  " + p.ProfileName);
            if (message != null)
            {
                if (messageIsWarning) Ui.Warn(message); else Ui.Ok(message);
                Console.WriteLine();
                message = null;
            }

            string[] items =
            {
                $"Память, максимум     {p.MemoryMb} МБ   (в системе ~{totalMb} МБ)",
                $"Память, при старте   {p.MinMemoryMb} МБ",
                $"Флаги Java           {(p.JvmArgs == "" ? "нет" : Short(p.JvmArgs))}",
                $"Java                 {JavaLabel(p.JavaPath)}",
                $"Ник                  {p.Username}",
                $"Пресеты              {(p.PresetIds.Count == 0 ? "нет" : p.PresetIds.Count + " шт.")}",
                "Системный пресет",
                "Скин и гардероб",
                "Готово"
            };

            int index = Ui.Menu(items, hint: "↑↓ выбор   Enter — изменить   Esc — назад");
            if (index < 0 || index == 8) return;

            switch (index)
            {
                case 0:
                    if (int.TryParse(Ui.Prompt("Максимум памяти, МБ (например, 4096)"), out int max) && max >= 512)
                    {
                        p.MemoryMb = max;
                        if (p.MinMemoryMb > max) p.MinMemoryMb = max;
                        if (totalMb > 0 && max > totalMb * 0.8)
                        {
                            message = "Это больше 80% памяти системы: всё может тормозить.";
                            messageIsWarning = true;
                        }
                        else
                        {
                            message = "Сохранено.";
                        }
                    }
                    else
                    {
                        message = "Нужно число не меньше 512.";
                        messageIsWarning = true;
                    }
                    break;

                case 1:
                    if (int.TryParse(Ui.Prompt("Память при старте, МБ (например, 1024)"), out int min) && min >= 256 && min <= p.MemoryMb)
                    {
                        p.MinMemoryMb = min;
                        message = "Сохранено.";
                    }
                    else
                    {
                        message = $"Нужно число от 256 до {p.MemoryMb}.";
                        messageIsWarning = true;
                    }
                    break;

                case 2:
                    int flags = Ui.Menu(new[] { "Ввести свои флаги", "Поставить оптимизированный набор (G1GC)", "Очистить" },
                        hint: "↑↓ выбор   Enter — выбрать");
                    if (flags == 0)
                    {
                        string custom = Ui.Prompt("Флаги через пробел");
                        if (custom != "") { p.JvmArgs = custom; message = "Сохранено."; }
                    }
                    else if (flags == 1)
                    {
                        p.JvmArgs = JvmPresets.Optimized;
                        message = "Оптимизированный набор флагов включён.";
                    }
                    else if (flags == 2)
                    {
                        p.JvmArgs = "";
                        message = "Флаги очищены.";
                    }
                    break;

                case 3:
                    p.JavaPath = PickJava(p.JavaPath);
                    message = "Сохранено.";
                    break;

                case 4:
                    string nick = Ui.Prompt("Новый ник (3–16 символов: буквы, цифры, _)");
                    if (Regex.IsMatch(nick, "^[A-Za-z0-9_]{3,16}$")) { p.Username = nick; message = "Сохранено."; }
                    else { message = "Неподходящий ник."; messageIsWarning = true; }
                    break;

                case 5:
                    PresetsScreen(p);
                    break;

                case 6:
                    SystemPresetScreen(p);
                    break;

                case 7:
                    WardrobeAsync(p).GetAwaiter().GetResult();
                    break;
            }

            Save();
        }
    }

    // ---------- Лог ----------

    public static void ShowLog(Profile? p = null)
    {
        if (p == null)
        {
            var running = GameLauncher.RunningNames;
            if (running.Count == 1) p = Find(running[0]);
            p ??= GameLauncher.LastLaunched != null ? Find(GameLauncher.LastLaunched) : null;
            p ??= Pick("Лог игры", true);
            if (p == null) return;
        }

        string path = GameLauncher.LogPathFor(p);
        if (!File.Exists(path))
        {
            Ui.Screen("Лог игры");
            Ui.Warn("Лога ещё нет: сначала запусти игру.");
            Ui.Pause();
            return;
        }

        GameLauncher.OpenLogWindow(path);
    }

    // ---------- Моды ----------

    static void ListMods(Profile p)
    {
        Ui.Screen("Моды  ›  " + p.ProfileName);

        var mods = InstanceMods.List(p);
        if (mods.Count == 0)
        {
            Ui.Warn("Модов нет.");
            Ui.Pause();
            return;
        }

        Ui.Info($"Модов: {mods.Count}   общий размер: {Ui.Size(mods.Sum(m => m.SizeBytes))}");
        Console.WriteLine();

        var items = mods.Select(m => new RichItem(
            m.Title,
            m.Description == "" ? "—" : m.Description,
            Ui.Size(m.SizeBytes),
            m.FromModrinth ? "(Modrinth)" : "(Файл)",
            m.FromModrinth ? ConsoleColor.Green : ConsoleColor.DarkGray)).ToList();

        Ui.RichMenu(items, hint: "↑↓ прокрутка   Esc — назад", enterSelects: false);
    }

    // ---------- Modrinth ----------

    public static async Task ModrinthAsync(Profile? fixedProfile)
    {
        Ui.Screen("Modrinth");
        Ui.WriteLine("  Что ищем?", ConsoleColor.White);
        Console.WriteLine();

        var kinds = new List<(string Title, string Type)>
        {
            ("Моды", "mod"),
            ("Ресурспаки", "resourcepack"),
            ("Шейдеры", "shader")
        };
        if (fixedProfile == null) kinds.Insert(1, ("Сборки целиком (modpack)", "modpack"));

        int index = Ui.Menu(kinds.Select(k => k.Title).ToList());
        if (index < 0) return;
        await SearchAsync(kinds[index].Type, fixedProfile);
    }

    static string TypeName(string type) => type switch
    {
        "mod" => "Мод",
        "modpack" => "Сборка",
        "resourcepack" => "Ресурспак",
        "shader" => "Шейдеры",
        _ => type
    };

    static async Task SearchAsync(string type, Profile? profile)
    {
        try
        {
            if (type != "modpack" && profile == null)
            {
                profile = Pick("Для какой сборки?", true);
                if (profile == null) return;
            }
            if (type == "mod" && profile!.Loader == "")
            {
                Ui.Screen("Modrinth");
                Ui.Warn("У этой сборки нет загрузчика модов (Fabric, Quilt, Forge или NeoForge).");
                Ui.Pause();
                return;
            }

            // Выбранные для пресета проекты сохраняются между поисками
            bool canSelect = type != "modpack";
            var chosen = new Dictionary<string, ModrinthHit>();
            var iconCache = new Dictionary<string, string[]?>();
            bool showIcons = LauncherSettings.Current.ProjectIcons && Terminal.SupportsTrueColor;
            List<ModrinthHit>? hits = null;
            string query = "";
            int selected = 0;

            while (true)
            {
                if (hits == null)
                {
                    Ui.Screen("Modrinth  ›  поиск");
                    if (chosen.Count > 0) Ui.Info($"Выбрано проектов: {chosen.Count}. Они сохранятся, пока ты ищешь дальше.");
                    query = Ui.Prompt("Что искать?  (пустой запрос — вернуться)");
                    if (query == "")
                    {
                        if (chosen.Count == 0 || Ui.Confirm($"Выбрано проектов: {chosen.Count}. Выйти без создания пресета?")) return;
                        continue;
                    }

                    Ui.Info("Ищу…");
                    hits = await Modrinth.SearchAsync(type, query, profile);

                    if (hits.Count == 0)
                    {
                        // умный поиск: неверная раскладка, транслитерация, опечатки. Лаунчер ничего не меняет сам, а спрашивает
                        SearchSuggestion? suggestion = null;
                        try { suggestion = await SmartSearch.SuggestAsync(type, query, profile); }
                        catch { }

                        if (suggestion != null)
                        {
                            Ui.Screen("Modrinth  ›  поиск");
                            Ui.Warn($"По запросу «{query}» ничего не нашлось.");
                            Console.WriteLine();
                            Ui.WriteLine($"  Может, вы имели в виду «{suggestion.Text}»?", ConsoleColor.White);
                            Console.WriteLine();

                            int answer = Ui.Menu(new[] { "Да", "Нет" }, hint: "↑↓ выбор   Enter — выбрать   1 — да   2 — нет");
                            if (answer == 0)
                            {
                                query = suggestion.Text;
                                hits = suggestion.Hits;
                            }
                        }
                    }

                    if (hits.Count == 0)
                    {
                        Ui.Warn("Ничего не найдено.");
                        Ui.Pause();
                        hits = null;
                        continue;
                    }
                    selected = 0;

                    if (showIcons)
                    {
                        Ui.Info("Загружаю значки проектов…");
                        await ProjectIcons.LoadAsync(hits, iconCache);
                    }
                }

                Ui.Screen("Modrinth  ›  результаты");
                Ui.WriteLine($"  Результаты по запросу «{query}»", ConsoleColor.White);
                if (canSelect)
                {
                    Ui.Info(chosen.Count == 0
                        ? "Пробел — отметить проект для пресета"
                        : $"Отмечено для пресета: {chosen.Count}   (Ctrl+P — создать пресет)");
                }
                Console.WriteLine();

                List<ModrinthHit> shown = hits!;
                var items = shown.Select(h => new RichItem(
                    h.Title,
                    h.Description,
                    Ui.Compact(h.Downloads) + " загрузок",
                    "(Modrinth)",
                    ConsoleColor.Green,
                    Icon: iconCache.GetValueOrDefault(h.Id),
                    Literal: true)).ToList();

                Func<int, bool>? isChecked = null;
                Action<int>? toggle = null;
                string hint = "↑↓ выбор   Enter — подробнее   Tab — новый поиск   Esc — назад";
                if (canSelect)
                {
                    isChecked = i => chosen.ContainsKey(shown[i].Id);
                    toggle = i =>
                    {
                        var hit = shown[i];
                        if (!chosen.Remove(hit.Id)) chosen[hit.Id] = hit;
                    };
                    hint = "Пробел — отметить   Ctrl+P — создать пресет   Tab — новый поиск   Enter — подробнее   Esc — назад";
                }

                int index = Ui.RichMenu(items, selected, hint, true, isChecked, toggle,
                    key => key.Key == ConsoleKey.Tab ||
                           (canSelect && key.Key == ConsoleKey.P && key.Modifiers.HasFlag(ConsoleModifiers.Control)));

                if (index == -1)
                {
                    if (chosen.Count == 0 || Ui.Confirm($"Выбрано проектов: {chosen.Count}. Выйти без создания пресета?")) return;
                    continue;
                }

                if (index == -2)
                {
                    selected = Ui.LastIndex;
                    if (Ui.LastKey.Key == ConsoleKey.Tab)
                    {
                        hits = null; // новый поиск, выбор сохраняется
                    }
                    else
                    {
                        CreatePresetFromSelection(type, chosen);
                    }
                    continue;
                }

                selected = index;
                await ProjectDetailAsync(shown[index], type, profile);
            }
        }
        catch (Exception ex)
        {
            Ui.Error(ex.Message);
            Ui.Pause();
        }
    }

    // Окно проекта: описание, автор, даты, а также «скачать» или «открыть в браузере».
    static async Task ProjectDetailAsync(ModrinthHit hit, string type, Profile? profile)
    {
        ProjectDetails details;
        try
        {
            Ui.Screen("Modrinth  ›  " + hit.Title);
            Ui.Info("Загружаю описание…");
            details = await Modrinth.GetDetailsAsync(hit.Id);
        }
        catch (Exception ex)
        {
            Ui.Error(ex.Message);
            Ui.Pause();
            return;
        }

        while (true)
        {
            Ui.Screen("Modrinth  ›  " + details.Title);

            var rows = new List<(string Label, string Value)>
            {
                ("Автор", details.Author == "" ? "—" : details.Author),
                ("Тип", TypeName(details.Type)),
                ("Опубликован", details.Published.ToLocalTime().ToString("dd.MM.yyyy")),
                ("Существует", Ui.Age(details.Published)),
                ("Обновлён", details.Updated.ToLocalTime().ToString("dd.MM.yyyy") + "  (" + Ui.Ago(details.Updated) + ")"),
                ("Загрузок", Ui.Number(details.Downloads)),
                ("Подписчиков", Ui.Number(details.Followers))
            };
            if (details.GameVersions.Count > 0)
            {
                string range = details.GameVersions.Count == 1
                    ? details.GameVersions[0]
                    : $"{details.GameVersions.First()} – {details.GameVersions.Last()}  ({details.GameVersions.Count})";
                rows.Add(("Версии игры", range));
            }
            if (details.Loaders.Count > 0) rows.Add(("Загрузчики", string.Join(", ", details.Loaders)));
            if (details.License != "") rows.Add(("Лицензия", details.License));
            Ui.Card(details.Title, rows);

            Ui.Section("Описание");
            foreach (string line in Ui.Wrap(details.Description, Ui.PanelWidth - 6)) Console.WriteLine("  " + line);
            Console.WriteLine();

            string installLabel = type == "modpack"
                ? "Скачать сборку (создать профиль)"
                : $"Скачать в «{profile!.ProfileName}»";
            string[] actions = { installLabel, "Читать полное описание", "Открыть страницу в браузере", "Назад" };

            int action = Ui.Menu(actions, hint: "↑↓ выбор   Enter — выбрать   Esc — назад");
            if (action < 0 || action == 3) return;

            if (action == 0)
            {
                await InstallFromDetailAsync(details, type, profile);
            }
            else if (action == 1)
            {
                var lines = Modrinth.BodyToLines(details.Body, Ui.PanelWidth - 6);
                if (lines.Count == 0) lines = Ui.Wrap(details.Description, Ui.PanelWidth - 6);
                Ui.Pager(details.Title + "  ›  описание", lines);
            }
            else
            {
                try
                {
                    Process.Start(new ProcessStartInfo(details.PageUrl) { UseShellExecute = true });
                }
                catch (Exception ex)
                {
                    Ui.Error("Не удалось открыть браузер: " + ex.Message);
                    Ui.Info(details.PageUrl);
                    Ui.Pause();
                }
            }
        }
    }

    static async Task InstallFromDetailAsync(ProjectDetails details, string type, Profile? profile)
    {
        Ui.Screen("Установка  ›  " + details.Title);
        try
        {
            if (type == "modpack")
            {
                Profile created = await Modrinth.InstallModpackAsync(details.Id, details.Title, name => Find(name) != null);
                Profiles.Add(created);
                Save();
                Console.WriteLine();
                Ui.Ok($"Сборка добавлена как профиль «{created.ProfileName}». Игра скачается при первом запуске.");
                await ReportSystemPresetAsync(created);
            }
            else
            {
                await Modrinth.InstallProjectAsync(profile!, details.Id, type);
                Console.WriteLine();
                Ui.Ok("Готово.");
            }
        }
        catch (Exception ex)
        {
            Ui.Error(ex.Message);
        }
        Ui.Pause();
    }

    // ---------- Удаление ----------

    // Перечитывает profiles.json и проверяет, что профиль действительно пропал из файла.
    static void VerifyRemoved(Profile p)
    {
        bool stillThere = ProfileStore.Load()
            .Any(x => x.ProfileName.Equals(p.ProfileName, StringComparison.OrdinalIgnoreCase));
        if (stillThere)
        {
            Ui.Error($"Профиль всё ещё записан в {Paths.ProfilesFile}. Закрой программы, которые держат файл, и повтори.");
        }
    }

    static void Delete(Profile p)
    {
        Ui.Screen("Удаление  ›  " + p.ProfileName);

        if (GameLauncher.IsRunning(p.ProfileName))
        {
            Ui.Warn("Сборка сейчас запущена. Закрой игру и повтори.");
            Ui.Pause();
            return;
        }

        try
        {
            if (p.IsShortcut)
            {
                if (!Ui.Confirm($"Удалить профиль «{p.ProfileName}»?")) return;
                Profiles.Remove(p);
                Save();
                Ui.Ok("Профиль удалён.");
                VerifyRemoved(p);
                Ui.Pause();
                return;
            }

            Ui.Info($"Профиль «{p.ProfileName}» будет удалён.");
            Console.WriteLine();

            // Папка сборки: миры, моды, настройки
            string instanceDir = Paths.InstanceDir(p.ProfileName);
            bool deleteInstance = Directory.Exists(instanceDir) &&
                Ui.Confirm($"Удалить также папку сборки: миры, моды, настройки (~{Cleanup.SizeMb(instanceDir)} МБ)? Это нельзя отменить.");

            // Файлы игры удаляем, только если их не использует другая сборка
            bool usedElsewhere = Profiles.Any(o => o != p && !o.IsShortcut && o.GameVersion == p.GameVersion);
            bool deleteVersion = false;
            if (usedElsewhere)
            {
                Ui.Info($"Файлы Minecraft {p.GameVersion} останутся: их использует другая сборка.");
            }
            else
            {
                deleteVersion = Ui.Confirm($"Удалить также файлы игры {p.GameVersion} и её загрузчика (~{Cleanup.VersionFilesSizeMb(p.GameVersion)} МБ)?");
            }

            if (!Ui.Confirm("Подтверждаешь удаление?")) return;

            Console.WriteLine();
            Profiles.Remove(p);
            Save();
            Ui.Ok("Профиль удалён.");
            VerifyRemoved(p);

            if (deleteInstance)
            {
                Cleanup.DeleteInstance(p);
                Ui.Ok("Папка сборки удалена.");
            }
            if (deleteVersion)
            {
                Cleanup.DeleteVersionFiles(p.GameVersion);
                Ui.Ok($"Файлы игры {p.GameVersion} удалены.");
            }

            // Если Minecraft-сборок больше нет, можно убрать и общие файлы
            if (!Profiles.Any(o => !o.IsShortcut) && GameLauncher.RunningCount == 0)
            {
                long sharedMb = Cleanup.SharedFilesSizeMb();
                Console.WriteLine();
                if (sharedMb > 0 && Ui.Confirm($"Это была последняя сборка. Удалить и общие файлы: библиотеки, ресурсы, Java (~{sharedMb} МБ)?"))
                {
                    Cleanup.DeleteSharedFiles();
                    Ui.Ok("Общие файлы удалены.");
                }
            }
        }
        catch (Exception ex)
        {
            Ui.Error(ex.Message);
        }
        Ui.Pause();
    }

    // ---------- Версии ----------

    public static async Task VersionsAsync()
    {
        Ui.Screen("Версии Minecraft");
        Ui.WriteLine("  Показать:", ConsoleColor.White);
        Console.WriteLine();
        int index = Ui.Menu(new[] { "Только релизы", "Все версии (со снапшотами)" }, hint: "↑↓ выбор   Enter — выбрать   Esc — назад");
        if (index < 0) return;

        try
        {
            Ui.Info("Загружаю список…");
            List<string> versions = await Installer.ListVersionsAsync(index == 1);

            Ui.Screen("Версии Minecraft");
            Ui.Info($"Всего: {versions.Count}. Показаны последние 60.");
            Console.WriteLine();

            int perRow = Math.Max(1, (Ui.PanelWidth - 4) / 12);
            var shown = versions.Take(60).ToList();
            for (int n = 0; n < shown.Count; n += perRow)
            {
                Console.WriteLine("  " + string.Concat(shown.Skip(n).Take(perRow).Select(v => v.PadRight(12))));
            }
        }
        catch (Exception ex)
        {
            Ui.Error(ex.Message);
        }
        Ui.Pause();
    }
}
