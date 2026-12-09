// Режим просмотра лога: лаунчер запускает сам себя в отдельном окне cmd с аргументом --log <файл>
if (args.Length >= 2 && args[0] == "--log")
{
    Paths.DataRoot = LauncherLocation.TryLoad() ?? LauncherLocation.DefaultRoot;
    LauncherSettings.Apply();
    LangFiles.Initialize(null);
    LogViewer.Run(args[1]);
    return;
}

Ui.Init();

// Корневая папка данных: сохранённая или выбранная в мастере первого запуска.
// На первом запуске сначала спрашиваем язык (по-английски), и только потом диск.
string? savedRoot = LauncherLocation.TryLoad();
string? firstRunLanguage = null;
if (savedRoot != null && Directory.Exists(savedRoot))
{
    Paths.DataRoot = savedRoot;
}
else
{
    firstRunLanguage = FirstRun.ChooseLanguage();
    LangFiles.UseBuiltIn(firstRunLanguage);
    Paths.DataRoot = FirstRun.Run(savedRoot);
}

LauncherSettings.Apply();
LangFiles.Initialize(firstRunLanguage);
Directory.CreateDirectory(Paths.Root);
Screens.Profiles = ProfileStore.Load();

string[] menuItems =
{
    "Играть",
    "Профили",
    "Создать профиль",
    "Настройки",
    "Лог игры",
    "Моды и сборки (Modrinth)",
    "Версии Minecraft",
    "Выход"
};

while (true)
{
    Ui.Logo();

    // Строка состояния под логотипом
    Ui.Info($"Профилей: {Screens.Profiles.Count}");
    var running = GameLauncher.RunningNames;
    if (running.Count > 0) Ui.Ok("Запущено: " + string.Join(", ", running));
    string? lastEvent = GameLauncher.LastEvent;
    GameLauncher.LastEvent = null;
    if (lastEvent != null) Ui.Warn(lastEvent);
    Console.WriteLine();

    int choice = Ui.Menu(menuItems, hint: "↑↓ выбор   Enter — открыть   1–8 — быстрый выбор");
    if (choice < 0) continue;

    try
    {
        switch (choice)
        {
            case 0: await Screens.PlayAsync(); break;
            case 1: await Screens.ProfilesAsync(); break;
            case 2: await Screens.CreateAsync(); break;
            case 3: Screens.SettingsMenu(); break;
            case 4: Screens.ShowLog(); break;
            case 5: await Screens.ModrinthAsync(null); break;
            case 6: await Screens.VersionsAsync(); break;
        }
    }
    catch (Exception ex)
    {
        Ui.Error(ex.Message);
        Ui.Pause();
    }

    if (choice == 7)
    {
        if (GameLauncher.RunningCount > 0 &&
            !Ui.Confirm("Игра ещё запущена. Если выйти из лаунчера, лог перестанет записываться, а игра может закрыться. Выйти?"))
        {
            continue;
        }
        break;
    }
}

Console.Clear();
Ui.WriteLine();
Ui.Write("  FreeDom MC Launcher", Ui.Accent);
Ui.WriteLine("  —  до встречи!", Ui.Dim);
Ui.WriteLine();
