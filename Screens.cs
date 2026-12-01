using System.Diagnostics;
using System.Text.RegularExpressions;

// Экраны раздела: каждый раздел — отдельный «экран» на всю консоль.
static class Screens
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
                : new[] { "Запустить", "Лог игры", "Настройки", "Моды и ресурсы (Modrinth)", "Список модов", "Свой скин", "Удалить", "Назад" };

            int index = Ui.Menu(items);
            if (index < 0 || items[index] == "Назад") return;

            switch (items[index])
            {
                case "Запустить": await LaunchAsync(p); break;
                case "Лог игры": ShowLog(p); break;
                case "Настройки": Settings(p); break;
                case "Моды и ресурсы (Modrinth)": await ModrinthAsync(p); break;
                case "Список модов": ListMods(p); break;
                case "Свой скин": await SkinAsync(p); break;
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

            Console.WriteLine();
            Ui.WriteLine("  Что создаём?", ConsoleColor.White);
            int type = Ui.Menu(new[] { "Minecraft (скачается автоматически)", "Ярлык или программа" }, hint: "↑↓ выбор   Enter — выбрать   Esc — отмена");
            if (type < 0) return;

            if (type == 1)
            {
                profile.ProfileLink = Ui.Prompt("Путь к ярлыку или программе");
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
                string path = Ui.Prompt("Полный путь к java");
                return path == "" ? current : path;
            default: return current;
        }
    }

    // ---------- Настройки ----------

    public static void SettingsPick()
    {
        var profile = Pick("Настройки", true);
        if (profile != null) Settings(profile);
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
                "Готово"
            };

            int index = Ui.Menu(items, hint: "↑↓ выбор   Enter — изменить   Esc — назад");
            if (index < 0 || index == 5) return;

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
        string dir = Path.Combine(Paths.InstanceDir(p.ProfileName), "mods");
        string[] files = Directory.Exists(dir)
            ? Directory.GetFiles(dir, "*.jar").Select(f => Path.GetFileName(f)).ToArray()
            : Array.Empty<string>();

        if (files.Length == 0)
        {
            Ui.Warn("Модов нет.");
        }
        else
        {
            Ui.Info($"Модов: {files.Length}");
            Console.WriteLine();
            foreach (string file in files) Console.WriteLine("  " + file);
        }
        Ui.Pause();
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

            Ui.Screen("Modrinth  ›  поиск");
            string query = Ui.Prompt("Что искать?");
            if (query == "") return;

            Ui.Info("Ищу…");
            var hits = await Modrinth.SearchAsync(type, query, profile);
            if (hits.Count == 0)
            {
                Ui.Warn("Ничего не найдено.");
                Ui.Pause();
                return;
            }

            Ui.Screen("Modrinth  ›  результаты");
            Ui.WriteLine("  Выбери, что установить:", ConsoleColor.White);
            Console.WriteLine();
            int index = Ui.Menu(hits.Select(h => $"{h.Title}  —  {h.Description}").ToList(),
                hint: "↑↓ выбор   Enter — установить   Esc — назад");
            if (index < 0) return;
            var picked = hits[index];

            Ui.Screen("Установка  ›  " + picked.Title);
            if (type == "modpack")
            {
                Profile created = await Modrinth.InstallModpackAsync(picked.Id, picked.Title, name => Find(name) != null);
                Profiles.Add(created);
                Save();
                Console.WriteLine();
                Ui.Ok($"Сборка добавлена как профиль «{created.ProfileName}». Игра скачается при первом запуске.");
            }
            else
            {
                await Modrinth.InstallProjectAsync(profile!, picked.Id, type);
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

    // ---------- Скин ----------

    static async Task SkinAsync(Profile p)
    {
        Ui.Screen("Скин  ›  " + p.ProfileName);
        if (p.Loader == "")
        {
            Ui.Warn("Скин работает через мод, поэтому нужна сборка с Fabric, Quilt, Forge или NeoForge.");
            Ui.Pause();
            return;
        }

        Ui.Info("Свой скин видишь только ты: другие игроки увидят стандартный.");
        Console.WriteLine();
        int index = Ui.Menu(new[] { "Установить скин (PNG)", "Удалить скин" }, hint: "↑↓ выбор   Enter — выбрать   Esc — назад");

        try
        {
            if (index == 0)
            {
                string path = Ui.Prompt("Путь к PNG-файлу скина");
                if (path == "") return;
                await Skins.SetAsync(p, path);
                Ui.Ok($"Скин установлен для ника {p.Username}.");
                Ui.Pause();
            }
            else if (index == 1)
            {
                if (Skins.Remove(p)) Ui.Ok("Скин удалён."); else Ui.Warn("У этой сборки нет своего скина.");
                Ui.Pause();
            }
        }
        catch (Exception ex)
        {
            Ui.Error(ex.Message);
            Ui.Pause();
        }
    }

    // ---------- Удаление ----------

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
