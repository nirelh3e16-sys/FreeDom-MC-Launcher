// Мастер первого запуска: пользователь выбирает диск (или папку) для корневой папки данных.
static class FirstRun
{
    // Что лаунчер хранит в корневой папке
    static readonly string[] DataItems = { "profiles.json", "Presets.json", "launcher_settings.json", "Skins", "minecraft" };

    static bool Exists(string path) => File.Exists(path) || Directory.Exists(path);

    static bool HasLauncherData(string folder) => DataItems.Any(item => Exists(Path.Combine(folder, item)));

    // Первый вопрос лаунчера: язык. Пока язык не выбран, всё написано по-английски.
    public static string ChooseLanguage()
    {
        string system = LangFiles.SystemLanguage();

        Ui.Screen("Language");
        Ui.Info("Choose the language of the launcher. You can change it later in the launcher settings.");
        Console.WriteLine();

        var items = new List<RichItem>
        {
            new("English", "English interface", "", system == "en" ? "(system)" : "", ConsoleColor.Green, Literal: true),
            new("Русский", "Russian interface", "", system == "ru" ? "(system)" : "", ConsoleColor.Green, Literal: true)
        };

        int index = Ui.RichMenu(items, system == "ru" ? 1 : 0, hint: "↑↓ select   Enter — choose");
        if (index < 0) return system;
        return index == 1 ? "ru" : "en";
    }

    // Спрашивает, где хранить данные, и запоминает выбор. missingPath — прежняя папка, которую не нашли.
    public static string Run(string? missingPath)
    {
        string root;

        if (!OperatingSystem.IsWindows())
        {
            // Дисков в смысле Windows нет: используем папку по умолчанию
            root = LauncherLocation.DefaultRoot;
            Directory.CreateDirectory(root);
            LauncherLocation.Save(root);
            return root;
        }

        while (true)
        {
            root = ChooseRoot(missingPath);
            try
            {
                Directory.CreateDirectory(root);
                string probe = Path.Combine(root, ".write-test");
                File.WriteAllText(probe, "ok");
                File.Delete(probe);
                break;
            }
            catch (Exception ex)
            {
                Ui.Error("В эту папку нельзя записывать: " + ex.Message);
                Ui.Pause();
            }
        }

        LauncherLocation.Save(root);
        OfferMigration(root);
        return root;
    }

    static string ChooseRoot(string? missingPath)
    {
        while (true)
        {
            Ui.Screen("Первый запуск");
            if (missingPath != null)
            {
                Ui.Warn("Прежняя папка данных не найдена: " + missingPath);
                Console.WriteLine();
            }
            Ui.Info("Лаунчер хранит профили, пресеты, настройки, файлы Minecraft и Java в одной корневой папке.");
            Ui.Info("Выбери диск, на котором она будет лежать (для игры нужно несколько гигабайт).");
            Console.WriteLine();

            string systemRoot = Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\";
            var drives = DriveInfo.GetDrives()
                .Where(d => d.IsReady && (d.DriveType == DriveType.Fixed || d.DriveType == DriveType.Removable))
                .ToList();

            var items = new List<RichItem>();
            var paths = new List<string>();
            int defaultIndex = 0;

            foreach (var drive in drives)
            {
                bool isSystem = string.Equals(drive.Name, systemRoot, StringComparison.OrdinalIgnoreCase);
                string path = isSystem ? LauncherLocation.DefaultRoot : Path.Combine(drive.Name, "FreeDomMCLauncher");

                string label;
                try { label = drive.VolumeLabel; }
                catch { label = ""; }

                if (isSystem) defaultIndex = items.Count;
                items.Add(new RichItem(
                    $"{drive.Name.TrimEnd('\\')}  {label}".TrimEnd(),
                    $"{path}    свободно {Ui.Size(drive.AvailableFreeSpace)} из {Ui.Size(drive.TotalSize)}",
                    "",
                    isSystem ? "(по умолчанию)" : "",
                    ConsoleColor.Green));
                paths.Add(path);
            }
            items.Add(new RichItem("Другая папка…", "Выбрать любую папку в окне"));

            int index = Ui.RichMenu(items, defaultIndex, hint: "↑↓ выбор   Enter — выбрать   Esc — выйти");
            if (index < 0)
            {
                if (Ui.Confirm("Выйти из лаунчера?")) Environment.Exit(0);
                continue;
            }

            string root;
            if (index < paths.Count)
            {
                root = paths[index];
            }
            else
            {
                string folder = Ui.PromptFolder("Корневая папка", "Выбери папку для данных лаунчера");
                if (folder == "") continue;
                root = Dedicated(folder);
            }

            Ui.Screen("Первый запуск");
            string drivePath = Path.GetPathRoot(root) ?? "";
            string free = "";
            try { free = Ui.Size(new DriveInfo(drivePath).AvailableFreeSpace); }
            catch { }

            Ui.Card("Корневая папка", new[]
            {
                ("Путь", root),
                ("Свободно на диске", free == "" ? "—" : free)
            });
            int confirm = Ui.Menu(new[] { "Использовать эту папку", "Выбрать другую" }, hint: "↑↓ выбор   Enter — подтвердить");
            if (confirm == 0) return root;
        }
    }

    // Чтобы случайно не занять чужую папку, для непустой папки создаём внутри FreeDomMCLauncher.
    static string Dedicated(string folder)
    {
        folder = Path.GetFullPath(folder);
        bool named = Path.GetFileName(folder.TrimEnd('\\', '/')).Equals("FreeDomMCLauncher", StringComparison.OrdinalIgnoreCase);
        bool empty = !Directory.Exists(folder) || !Directory.EnumerateFileSystemEntries(folder).Any();

        if (named || empty || HasLauncherData(folder)) return folder;
        return Path.Combine(folder, "FreeDomMCLauncher");
    }

    // ---------- перенос данных, которые лежали рядом с программой ----------

    static void OfferMigration(string root)
    {
        string normalizedRoot = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar);

        var sources = new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory }
            .Select(p => Path.GetFullPath(p).TrimEnd(Path.DirectorySeparatorChar))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Where(dir => !string.Equals(dir, normalizedRoot, StringComparison.OrdinalIgnoreCase) && HasLauncherData(dir))
            .ToList();

        foreach (string source in sources)
        {
            Ui.Screen("Перенос данных");
            Ui.Info("Рядом с лаунчером найдены его данные:");
            Console.WriteLine();
            Ui.Info(source);
            foreach (string item in DataItems.Where(i => Exists(Path.Combine(source, i)))) Ui.Info("  • " + item);
            Console.WriteLine();

            if (!Ui.Confirm("Перенести их в новую корневую папку?")) continue;

            try
            {
                Console.WriteLine();
                MoveData(source, root);
                Ui.Ok("Данные перенесены.");
            }
            catch (Exception ex)
            {
                Ui.Error("Не удалось перенести данные: " + ex.Message);
            }
            Ui.Pause();
        }
    }

    static void MoveData(string source, string root)
    {
        foreach (string item in DataItems)
        {
            string from = Path.Combine(source, item);
            string to = Path.Combine(root, item);
            if (!Exists(from)) continue;

            if (Exists(to))
            {
                Ui.Warn($"{item}: в новой папке уже есть, пропускаю.");
                continue;
            }

            if (File.Exists(from)) File.Move(from, to);
            else MoveDirectory(from, to);
        }
    }

    static void MoveDirectory(string source, string target)
    {
        try
        {
            Directory.Move(source, target);
            return;
        }
        catch (IOException)
        {
            // другой диск: копируем и затем удаляем
        }

        Directory.CreateDirectory(target);
        foreach (string dir in Directory.GetDirectories(source, "*", SearchOption.AllDirectories))
        {
            Directory.CreateDirectory(Path.Combine(target, Path.GetRelativePath(source, dir)));
        }

        var files = Directory.GetFiles(source, "*", SearchOption.AllDirectories);
        var bar = new ProgressBar("Перенос " + Path.GetFileName(source), 24);
        int done = 0;
        foreach (string file in files)
        {
            File.Copy(file, Path.Combine(target, Path.GetRelativePath(source, file)), true);
            done++;
            bar.Report(done / (double)Math.Max(1, files.Length), $"{done}/{files.Length}");
        }
        bar.Done($"{files.Length}/{files.Length}");

        Directory.Delete(source, true);
    }
}
