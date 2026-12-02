// Экраны пресетов (часть Screens).
static partial class Screens
{
    // Названия применённых к профилю пресетов для карточки профиля.
    static string PresetNames(Profile p)
    {
        try
        {
            var all = PresetStore.Load();
            var names = p.PresetIds.Select(id => all.FirstOrDefault(x => x.Id == id)?.Name).Where(n => n != null);
            string text = string.Join(", ", names);
            return text == "" ? $"{p.PresetIds.Count} шт." : text;
        }
        catch
        {
            return $"{p.PresetIds.Count} шт.";
        }
    }

    // Новому профилю даём настройки игры из системного пресета (если версия игры их поддерживает).
    static async Task ReportSystemPresetAsync(Profile profile)
    {
        try
        {
            var result = await PresetManager.ApplySystemPresetAsync(profile);
            if (result == null) return;
            if (result.Applied) Ui.Ok(result.Message); else Ui.Warn(result.Message);
        }
        catch (Exception ex)
        {
            Ui.Warn("Системный пресет не применён: " + ex.Message);
        }
    }

    // ---------- создание пресета из выбранных проектов (Ctrl+P в каталоге Modrinth) ----------

    static void CreatePresetFromSelection(string type, Dictionary<string, ModrinthHit> chosen)
    {
        Ui.Screen("Новый пресет");

        if (chosen.Count == 0)
        {
            Ui.Warn("Сначала отметь проекты: пробел на нужном проекте.");
            Ui.Pause();
            return;
        }

        Ui.Section($"Выбрано проектов: {chosen.Count}");
        foreach (var hit in chosen.Values.Take(12)) Console.WriteLine("  • " + hit.Title);
        if (chosen.Count > 12) Ui.Info($"… и ещё {chosen.Count - 12}");
        Console.WriteLine();

        Ui.WriteLine("  Создать пресет из этих проектов?", ConsoleColor.White);
        int answer = Ui.Menu(new[] { "Да, создать пресет", "Нет, вернуться к выбору" },
            hint: "↑↓ выбор   Enter — подтвердить   Esc — вернуться");
        if (answer != 0) return;

        Console.WriteLine();
        string name = Ui.Prompt("Название пресета");
        if (name == "")
        {
            Ui.Warn("Название не может быть пустым, пресет не создан.");
            Ui.Pause();
            return;
        }

        var presets = PresetStore.Load();
        if (presets.Any(p => p.Kind != "system" && p.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
        {
            Ui.Warn("Пресет с таким названием уже есть, пресет не создан.");
            Ui.Pause();
            return;
        }

        string description = Ui.Prompt("Описание (можно пропустить)");

        presets.Add(new Preset
        {
            Name = name,
            Description = description,
            Kind = type == "mod" ? "mods" : "resources",
            Projects = chosen.Values
                .Select(h => new PresetProject { ProjectId = h.Id, Title = h.Title, Type = h.Type })
                .ToList()
        });
        PresetStore.Save(presets);

        Console.WriteLine();
        Ui.Ok($"Пресет «{name}» сохранён в Presets.json ({Ui.Plural(chosen.Count, "проект", "проекта", "проектов")}).");
        Ui.Info("Чтобы применить его: Настройки профиля → Пресеты.");
        chosen.Clear();
        Ui.Pause();
    }

    // ---------- пресеты профиля ----------

    static void PresetsScreen(Profile p)
    {
        int selected = 0;
        string? message = null;
        bool warning = false;

        while (true)
        {
            Ui.Screen("Пресеты  ›  " + p.ProfileName);

            List<Preset> presets;
            try
            {
                presets = PresetStore.Load().Where(x => x.Kind != "system").ToList();
            }
            catch (Exception ex)
            {
                Ui.Error(ex.Message);
                Ui.Pause();
                return;
            }

            if (presets.Count == 0)
            {
                Ui.Warn("Пресетов пока нет.");
                Ui.Info("Создай их в каталоге Modrinth: найди проекты, отметь их пробелом и нажми Ctrl+P.");
                Ui.Pause();
                return;
            }

            if (message != null)
            {
                if (warning) Ui.Warn(message); else Ui.Ok(message);
                message = null;
                warning = false;
            }
            Ui.Info("Enter — добавить пресет профилю или убрать. Проекты скачаются при запуске игры.");
            Console.WriteLine();

            var items = presets.Select(x => new RichItem(
                x.Name,
                x.Description == "" ? "—" : x.Description,
                Ui.Plural(x.Projects.Count, "проект", "проекта", "проектов"),
                "(" + PresetManager.KindName(x.Kind) + ")",
                ConsoleColor.Cyan)).ToList();

            int index = Ui.RichMenu(items, selected,
                hint: "↑↓ выбор   Enter — добавить/убрать   Del — удалить пресет   Esc — назад",
                isChecked: i => p.PresetIds.Contains(presets[i].Id),
                exitKey: key => key.Key == ConsoleKey.Delete);

            if (index == -1) return;

            if (index == -2)
            {
                selected = Ui.LastIndex;
                DeletePreset(presets[selected]);
                continue;
            }

            selected = index;
            var preset = presets[index];

            if (p.PresetIds.Contains(preset.Id))
            {
                p.PresetIds.Remove(preset.Id);
                message = $"Пресет «{preset.Name}» убран у профиля (скачанные файлы остались).";
            }
            else if (preset.Kind == "mods" && p.Loader == "")
            {
                message = "Модовый пресет нельзя добавить профилю без загрузчика модов (Fabric, Quilt, Forge или NeoForge).";
                warning = true;
            }
            else
            {
                p.PresetIds.Add(preset.Id);
                message = $"Пресет «{preset.Name}» добавлен: проекты скачаются при запуске игры.";
            }
            Save();
        }
    }

    static void DeletePreset(Preset preset)
    {
        Ui.Screen("Удаление пресета");
        if (!Ui.Confirm($"Удалить пресет «{preset.Name}» навсегда?")) return;

        try
        {
            var all = PresetStore.Load();
            all.RemoveAll(x => x.Id == preset.Id);
            PresetStore.Save(all);

            foreach (var profile in Profiles) profile.PresetIds.Remove(preset.Id);
            Save();

            Ui.Ok("Пресет удалён. Уже скачанные файлы в профилях остались.");
        }
        catch (Exception ex)
        {
            Ui.Error(ex.Message);
        }
        Ui.Pause();
    }

    // ---------- системный пресет (настройки игры) ----------

    static void SystemPresetScreen(Profile p)
    {
        string? message = null;
        bool warning = false;

        while (true)
        {
            Ui.Screen("Системный пресет  ›  " + p.ProfileName);

            Preset? current;
            try
            {
                current = PresetManager.GetSystemPreset();
            }
            catch (Exception ex)
            {
                Ui.Error(ex.Message);
                Ui.Pause();
                return;
            }

            if (message != null)
            {
                if (warning) Ui.Warn(message); else Ui.Ok(message);
                Console.WriteLine();
                message = null;
                warning = false;
            }

            Ui.Info("Системный пресет — это файл настроек игры (options.txt): управление, графика, звук.");
            Ui.Info("Все новые профили Minecraft получат его. Если версия игры нового профиля его не поддерживает,");
            Ui.Info("лаунчер сообщит об этом и оставит стандартные настройки для этой версии.");
            Console.WriteLine();

            if (current != null)
            {
                Ui.Card("Сейчас используется", new[]
                {
                    ("Профиль-источник", current.SourceProfile),
                    ("Версия игры", current.GameVersion),
                    ("Создан", current.Created.ToLocalTime().ToString("dd.MM.yyyy HH:mm"))
                });
            }
            else
            {
                Ui.Info("Системного пресета пока нет.");
                Console.WriteLine();
            }

            var actions = new List<string> { "Использовать этот профиль для системного пресета" };
            if (current != null) actions.Add("Убрать системный пресет");
            actions.Add("Назад");

            int index = Ui.Menu(actions, hint: "↑↓ выбор   Enter — выбрать   Esc — назад");
            if (index < 0 || actions[index] == "Назад") return;

            try
            {
                if (index == 0)
                {
                    string question = current != null
                        ? $"Заменить системный пресет настройками профиля «{p.ProfileName}»?"
                        : $"Использовать профиль «{p.ProfileName}» для системного пресета?";
                    if (!Ui.Confirm(question)) continue;

                    var (ok, text) = PresetManager.SaveSystemPreset(p);
                    message = text;
                    warning = !ok;
                }
                else
                {
                    PresetManager.RemoveSystemPreset();
                    message = "Системный пресет убран. Новые профили получат стандартные настройки игры.";
                }
            }
            catch (Exception ex)
            {
                message = ex.Message;
                warning = true;
            }
        }
    }
}
