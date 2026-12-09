using System.Diagnostics;

// Скин, который ещё не добавлен в гардероб (загруженный PNG или найденный по нику).
record PendingSkin(byte[] Png, string Name, string Source, string Model, string Origin, string Uuid);

// Экраны гардероба скинов (часть Screens).
static partial class Screens
{
    static string ModelName(string model) => model == "slim" ? "тонкие руки" : "классическая";

    static string WornSkinName(Profile p)
        => p.SkinId == "" ? "—" : Wardrobe.Find(p.SkinId)?.Name ?? "—";

    static long SkinFileSize(SkinCard card)
    {
        try { return new FileInfo(Wardrobe.FilePath(card)).Length; }
        catch { return 0; }
    }

    // Рисует скин цветными символами, если консоль поддерживает 24-битный цвет. true — предпросмотр показан.
    static bool PrintPreview(byte[] png, bool slim)
    {
        if (!Terminal.SupportsTrueColor) return false;

        try
        {
            var lines = SkinPreview.Render(PngImage.Decode(png), slim);
            Console.WriteLine();
            foreach (string line in lines) Console.WriteLine("      " + line);
            Console.WriteLine();
            return true;
        }
        catch (Exception ex)
        {
            Ui.Info("Предпросмотр недоступен для этого файла: " + ex.Message);
            return false;
        }
    }

    static void OpenNameMc(string nameOrUuid)
    {
        try
        {
            Process.Start(new ProcessStartInfo("https://namemc.com/profile/" + Uri.EscapeDataString(nameOrUuid)) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            Ui.Error("Не удалось открыть браузер: " + ex.Message);
            Ui.Pause();
        }
    }

    // Надевает скин из гардероба на профиль: прошлый скин заменяется.
    static async Task WearAsync(Profile p, SkinCard card)
    {
        if (p.Loader == "")
        {
            throw new Exception("Скин работает через мод, поэтому нужна сборка с Fabric, Quilt, Forge или NeoForge. Скин сохранён в гардеробе.");
        }

        await Skins.SetAsync(p, Wardrobe.FilePath(card));
        p.SkinId = card.Id;
        Save();
    }

    // ---------- главный экран: PNG или поиск ----------

    static async Task WardrobeAsync(Profile p)
    {
        string? message = null;
        bool warning = false;

        while (true)
        {
            Ui.Screen("Скин  ›  " + p.ProfileName);
            if (message != null)
            {
                if (warning) Ui.Warn(message); else Ui.Ok(message);
                Console.WriteLine();
                message = null;
                warning = false;
            }

            Ui.Card("Профиль", new[]
            {
                ("Ник", p.Username),
                ("Надет сейчас", WornSkinName(p))
            });
            Ui.Info("Свой скин видишь только ты: другие игроки увидят стандартный.");
            Console.WriteLine();

            string[] items =
            {
                $"Гардероб ({Wardrobe.Load().Count})",
                "Загрузить PNG",
                "Найти скин по нику или UUID",
                "Снять скин"
            };
            int index = Ui.Menu(items, hint: "↑↓ выбор   Enter — открыть   Esc — назад");
            if (index < 0) return;

            switch (index)
            {
                case 0: (message, warning) = await WardrobeListAsync(p); break;
                case 1: (message, warning) = await UploadSkinAsync(p); break;
                case 2: (message, warning) = await FindSkinAsync(p); break;
                case 3:
                    if (Skins.Remove(p))
                    {
                        p.SkinId = "";
                        Save();
                        message = "Скин снят: в игре снова стандартный.";
                    }
                    else
                    {
                        message = "У этой сборки нет своего скина.";
                        warning = true;
                    }
                    break;
            }
        }
    }

    // ---------- загрузить PNG ----------

    static async Task<(string? Message, bool Warning)> UploadSkinAsync(Profile p)
    {
        try
        {
            Ui.Screen("Скин  ›  загрузить PNG");
            string path = Ui.PromptFile("Файл скина", "Выбери PNG-скин", ("Картинки PNG", "*.png"));
            if (path == "") return (null, false);

            path = path.Trim().Trim('"');
            byte[] data = File.ReadAllBytes(path);
            Skins.ValidatePng(data);

            Console.WriteLine();
            string name = Ui.Prompt("Название скина", Path.GetFileNameWithoutExtension(path));

            var pending = new PendingSkin(data, name, Wardrobe.SourceFile, Skins.DetectModel(data), Path.GetFileName(path), "");
            return await OfferAsync(p, pending, offerNameMc: false);
        }
        catch (Exception ex)
        {
            return (ex.Message, true);
        }
    }

    // ---------- найти скин по нику или UUID ----------

    static async Task<(string? Message, bool Warning)> FindSkinAsync(Profile p)
    {
        try
        {
            Ui.Screen("Скин  ›  найти");
            string query = Ui.Prompt("Ник Minecraft (лицензия) или UUID");
            if (query == "") return (null, false);

            Ui.Info("Ищу на серверах Mojang…");
            var found = await MojangApi.FindSkinAsync(query);
            Skins.ValidatePng(found.Png);

            var pending = new PendingSkin(found.Png, found.Name, Wardrobe.SourceCatalog,
                found.Slim ? "slim" : "classic", found.Name, found.Uuid);
            return await OfferAsync(p, pending, offerNameMc: true);
        }
        catch (Exception ex)
        {
            return (ex.Message, true);
        }
    }

    // Показывает скин (с предпросмотром, если консоль умеет) и предлагает надеть или добавить в гардероб.
    // Пока пользователь не выбрал, в гардероб ничего не сохраняется.
    static async Task<(string? Message, bool Warning)> OfferAsync(Profile p, PendingSkin skin, bool offerNameMc)
    {
        while (true)
        {
            Ui.Screen("Скин  ›  " + skin.Name);

            var rows = new List<(string Label, string Value)>
            {
                ("Название", skin.Name),
                ("Источник", skin.Source),
                ("Модель", ModelName(skin.Model))
            };
            if (skin.Uuid != "") rows.Add(("UUID", MojangApi.DashedUuid(skin.Uuid)));
            Ui.Card("Скин", rows);

            bool preview = PrintPreview(skin.Png, skin.Model == "slim");

            // Если консоль не умеет рисовать цвета, третий пункт: посмотреть скин на NameMC
            var actions = new List<string> { "Надеть (заменит текущий скин)", "Добавить в гардероб" };
            if (offerNameMc && !preview) actions.Add("Посмотреть на NameMC");

            int choice = Ui.Menu(actions, hint: "↑↓ выбор   Enter — выбрать   Esc — отмена");
            if (choice < 0) return (null, false);

            if (choice == 2)
            {
                OpenNameMc(skin.Uuid != "" ? skin.Uuid : skin.Name);
                continue;
            }

            var card = Wardrobe.Add(skin.Png, skin.Name, skin.Source, skin.Model, skin.Origin, skin.Uuid);
            if (choice == 1) return ($"Скин «{card.Name}» добавлен в гардероб.", false);

            try
            {
                await WearAsync(p, card);
                return ($"Скин «{card.Name}» надет. Прошлый скин заменён (он остался в гардеробе, если был добавлен).", false);
            }
            catch (Exception ex)
            {
                return (ex.Message, true);
            }
        }
    }

    // ---------- гардероб: скины в один клик ----------

    // Строки предпросмотра скина для боковой панели (с кэшем, чтобы не декодировать PNG при каждом нажатии).
    static IReadOnlyList<string>? PreviewLines(SkinCard card, Dictionary<string, List<string>?> cache)
    {
        string key = card.Id + card.Hash;
        if (!cache.TryGetValue(key, out var lines))
        {
            try
            {
                lines = SkinPreview.Render(PngImage.Decode(File.ReadAllBytes(Wardrobe.FilePath(card))), card.Model == "slim");
            }
            catch
            {
                lines = null;
            }
            cache[key] = lines;
        }
        return lines;
    }

    static async Task<(string? Message, bool Warning)> WardrobeListAsync(Profile p)
    {
        var previewCache = new Dictionary<string, List<string>?>();
        int selected = 0;
        string? message = null;
        bool warning = false;

        while (true)
        {
            Ui.Screen("Гардероб  ›  " + p.ProfileName);

            var skins = Wardrobe.Load();
            if (skins.Count == 0)
            {
                Ui.Warn("Гардероб пуст. Загрузи PNG или найди скин по нику.");
                Ui.Pause();
                return (null, false);
            }

            if (message != null)
            {
                if (warning) Ui.Warn(message); else Ui.Ok(message);
                message = null;
                warning = false;
            }
            Ui.Info("Enter — надеть скин сразу.   [x] — скин, который надет сейчас.");
            Console.WriteLine();

            var items = skins.Select(c => new RichItem(
                c.Name,
                (c.Source == Wardrobe.SourceCatalog ? "Ник: " : "Файл: ") + c.Origin +
                    "  •  " + ModelName(c.Model) + "  •  добавлен " + c.Added.ToLocalTime().ToString("dd.MM.yyyy"),
                Ui.Size(SkinFileSize(c)),
                "(" + c.Source + ")",
                c.Source == Wardrobe.SourceCatalog ? ConsoleColor.Green : ConsoleColor.DarkGray)).ToList();

            // Если консоль умеет цвета и в окне хватает места, справа показывается скин выбранной строки
            Func<int, IReadOnlyList<string>?>? panel = null;
            if (Terminal.SupportsTrueColor && Ui.HasRoom(SkinPreview.Width, SkinPreview.Height))
            {
                panel = i => PreviewLines(skins[i], previewCache);
            }

            int index = Ui.RichMenu(items, selected,
                hint: "↑↓ выбор   Enter — надеть   P — предпросмотр   Del — удалить   Esc — назад",
                isChecked: i => skins[i].Id == p.SkinId,
                exitKey: key => key.Key == ConsoleKey.P || key.Key == ConsoleKey.Delete,
                sidePanel: panel, sideWidth: SkinPreview.Width, sideRows: SkinPreview.Height);

            if (index == -1) return (message, warning);

            if (index == -2)
            {
                selected = Ui.LastIndex;
                var card = skins[selected];

                if (Ui.LastKey.Key == ConsoleKey.P)
                {
                    PreviewCard(card);
                }
                else
                {
                    Ui.Screen("Удаление скина");
                    if (Ui.Confirm($"Убрать скин «{card.Name}» из гардероба?"))
                    {
                        Wardrobe.Delete(card);
                        foreach (var profile in Profiles.Where(x => x.SkinId == card.Id)) profile.SkinId = "";
                        Save();
                        message = $"Скин «{card.Name}» удалён из гардероба. Там, где он уже надет, он останется до смены скина.";
                    }
                }
                continue;
            }

            selected = index;
            try
            {
                await WearAsync(p, skins[index]);
                message = $"Скин «{skins[index].Name}» надет. Прошлый скин заменён.";
                warning = false;
            }
            catch (Exception ex)
            {
                message = ex.Message;
                warning = true;
            }
        }
    }

    static void PreviewCard(SkinCard card)
    {
        Ui.Screen("Предпросмотр  ›  " + card.Name);
        Ui.Card("Скин", new[]
        {
            ("Название", card.Name),
            ("Источник", card.Source),
            ("Модель", ModelName(card.Model))
        });

        bool shown = false;
        try
        {
            shown = PrintPreview(File.ReadAllBytes(Wardrobe.FilePath(card)), card.Model == "slim");
        }
        catch (Exception ex)
        {
            Ui.Error(ex.Message);
        }

        if (!shown)
        {
            // консоль не умеет рисовать цвета: для скинов из каталога открываем NameMC
            if (card.Source == Wardrobe.SourceCatalog)
            {
                Ui.Info("Консоль не поддерживает 24-битные цвета, открываю скин на NameMC.");
                OpenNameMc(card.Uuid != "" ? card.Uuid : card.Origin);
            }
            else
            {
                Ui.Warn("Предпросмотр недоступен: консоль не поддерживает 24-битные цвета.");
            }
        }
        Ui.Pause();
    }
}
