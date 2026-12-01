using System.Text;

// Красивый консольный интерфейс: логотип, рамки, меню со стрелками, запросы.
static class Ui
{
    public const string Version = "0.6.0";

    public const ConsoleColor Accent = ConsoleColor.DarkYellow;
    public const ConsoleColor Bright = ConsoleColor.Yellow;
    public const ConsoleColor Dim = ConsoleColor.DarkGray;

    static readonly string[] LogoLines =
    {
        "███████╗██████╗ ███████╗███████╗██████╗  ██████╗ ███╗   ███╗",
        "██╔════╝██╔══██╗██╔════╝██╔════╝██╔══██╗██╔═══██╗████╗ ████║",
        "█████╗  ██████╔╝█████╗  █████╗  ██║  ██║██║   ██║██╔████╔██║",
        "██╔══╝  ██╔══██╗██╔══╝  ██╔══╝  ██║  ██║██║   ██║██║╚██╔╝██║",
        "██║     ██║  ██║███████╗███████╗██████╔╝╚██████╔╝██║ ╚═╝ ██║",
        "╚═╝     ╚═╝  ╚═╝╚══════╝╚══════╝╚═════╝  ╚═════╝ ╚═╝     ╚═╝"
    };

    public static void Init()
    {
        Console.OutputEncoding = Encoding.UTF8;
        Console.InputEncoding = Encoding.UTF8;
        Console.Title = "FreeDom MC Launcher";
    }

    static int ScreenWidth()
    {
        try { return Console.WindowWidth; }
        catch { return 100; }
    }

    // Ширина рамки: по окну, но не больше 100 символов
    public static int PanelWidth => Math.Clamp(ScreenWidth() - 2, 50, 100);

    // ---------- вывод ----------

    public static void Write(string text, ConsoleColor color)
    {
        Console.ForegroundColor = color;
        Console.Write(text);
        Console.ResetColor();
    }

    public static void WriteLine(string text = "", ConsoleColor color = ConsoleColor.Gray)
    {
        Write(text, color);
        Console.WriteLine();
    }

    public static void Ok(string text) { Write("  ● ", ConsoleColor.Green); WriteLine(text); }
    public static void Warn(string text) { Write("  ● ", ConsoleColor.Yellow); WriteLine(text); }
    public static void Error(string text) { Write("  ● ", ConsoleColor.Red); WriteLine(text); }
    public static void Info(string text) => WriteLine("  " + text, Dim);

    // ---------- экраны ----------

    // Главный экран с большим логотипом.
    public static void Logo()
    {
        Console.Clear();
        Console.WriteLine();

        if (ScreenWidth() >= 66)
        {
            for (int row = 0; row < LogoLines.Length; row++)
            {
                Console.Write("  ");
                // верхние строки ярче, нижние темнее, тень букв (рамочные символы) серая
                ConsoleColor fill = row < 3 ? Bright : Accent;
                foreach (char c in LogoLines[row])
                {
                    Console.ForegroundColor = c == '█' ? fill : Dim;
                    Console.Write(c);
                }
                Console.WriteLine();
            }
        }
        else
        {
            WriteLine("  ▐▛███▜▌  FreeDom", Bright);
            WriteLine("  ▝▜█████▛▘", Accent);
        }

        Console.ResetColor();
        Console.Write("  ");
        Write("M C   L A U N C H E R", Accent);
        Write("   •   by FreeDom Studio   •   v" + Version, Dim);
        Console.WriteLine();
        Console.WriteLine();
    }

    // Отдельный «экран» раздела: очищает консоль и рисует шапку-рамку с названием.
    public static void Screen(string title)
    {
        Console.Clear();
        int width = PanelWidth;
        string brand = "FreeDom MC Launcher";
        string separator = "  ›  ";
        int used = 3 + brand.Length + separator.Length + title.Length;
        string pad = new string(' ', Math.Max(1, width - 1 - used));

        Write("╭" + new string('─', width - 2) + "╮", Dim);
        Console.WriteLine();
        Write("│", Dim);
        Console.Write("  ");
        Write(brand, Accent);
        Write(separator, Dim);
        Write(title, ConsoleColor.White);
        Console.Write(pad);
        Write("│", Dim);
        Console.WriteLine();
        Write("╰" + new string('─', width - 2) + "╯", Dim);
        Console.WriteLine();
        Console.WriteLine();
    }

    // Рамка с заголовком и строками «название: значение».
    public static void Card(string title, IEnumerable<(string Label, string Value)> rows)
    {
        var list = rows.ToList();
        int width = PanelWidth;
        int labelWidth = list.Count == 0 ? 0 : list.Max(r => r.Label.Length);

        Write("  ╭─ ", Dim);
        Write(title, ConsoleColor.White);
        Write(" " + new string('─', Math.Max(1, width - 8 - title.Length)) + "╮", Dim);
        Console.WriteLine();

        foreach (var (label, value) in list)
        {
            Write("  │ ", Dim);
            Write(label.PadRight(labelWidth), Accent);
            Write("  ", Dim);
            string text = value;
            int room = width - 8 - labelWidth;
            if (text.Length > room && room > 3) text = text[..(room - 1)] + "…";
            Console.WriteLine(text);
        }

        Write("  ╰" + new string('─', width - 4) + "╯", Dim);
        Console.WriteLine();
        Console.WriteLine();
    }

    // ---------- ввод ----------

    public static string Prompt(string label, string defaultValue = "")
    {
        Console.CursorVisible = true;
        Console.Write("  ");
        Write(label, ConsoleColor.White);
        if (defaultValue != "") Write("  [" + defaultValue + "]", Dim);
        Console.WriteLine();
        Write("  › ", Accent);

        string input = (Console.ReadLine() ?? "").Trim();
        return input == "" ? defaultValue : input;
    }

    public static bool Confirm(string question)
    {
        string answer = Prompt(question + "  (д/н)").ToLowerInvariant();
        return answer is "д" or "да" or "y" or "yes";
    }

    public static void Pause(string text = "Нажми любую клавишу, чтобы продолжить…")
    {
        Console.WriteLine();
        Write("  " + text, Dim);
        Console.CursorVisible = false;
        Console.ReadKey(true);
        Console.CursorVisible = true;
        Console.WriteLine();
    }

    // Меню со стрелками. Enter — выбрать, Esc — назад (вернёт -1), цифры 1-9 — быстрый выбор.
    public static int Menu(IReadOnlyList<string> items, int selected = 0, string hint = "↑↓ выбор   Enter — открыть   Esc — назад")
    {
        if (items.Count == 0) return -1;

        Console.CursorVisible = false;
        int top = Console.CursorTop;
        int width = PanelWidth - 4;
        int freeRows = Math.Max(3, Console.WindowHeight - top - 4);
        int visible = Math.Min(items.Count, freeRows);
        int offset = 0;

        while (true)
        {
            if (selected < offset) offset = selected;
            if (selected >= offset + visible) offset = selected - visible + 1;

            Console.SetCursorPosition(0, top);
            for (int i = 0; i < visible; i++)
            {
                int index = offset + i;
                bool active = index == selected;
                string number = index < 9 ? (index + 1).ToString() : " ";
                string text = items[index];
                if (text.Length > width - 8) text = text[..(width - 9)] + "…";
                string line = ("  " + (active ? " ▸ " : "   ") + number + "  " + text).PadRight(width);

                if (active)
                {
                    Console.BackgroundColor = Accent;
                    Console.ForegroundColor = ConsoleColor.Black;
                }
                else
                {
                    Console.ForegroundColor = ConsoleColor.Gray;
                }
                Console.Write(line);
                Console.ResetColor();
                Console.WriteLine();
            }

            Console.WriteLine();
            string more = items.Count > visible ? $"   ({selected + 1}/{items.Count})" : "";
            Write(("  " + hint + more).PadRight(width), Dim);

            var key = Console.ReadKey(true);
            if (key.Key == ConsoleKey.UpArrow) selected = (selected - 1 + items.Count) % items.Count;
            else if (key.Key == ConsoleKey.DownArrow) selected = (selected + 1) % items.Count;
            else if (key.Key == ConsoleKey.Home) selected = 0;
            else if (key.Key == ConsoleKey.End) selected = items.Count - 1;
            else if (key.Key == ConsoleKey.Escape) { Finish(top, visible); return -1; }
            else if (key.Key == ConsoleKey.Enter) { Finish(top, visible); return selected; }
            else if (key.KeyChar >= '1' && key.KeyChar <= '9')
            {
                int quick = key.KeyChar - '1';
                if (quick < items.Count) { selected = quick; Finish(top, visible); return selected; }
            }
        }
    }

    // Ставит курсор под меню, чтобы дальше можно было писать текст.
    static void Finish(int top, int visible)
    {
        Console.SetCursorPosition(0, top + visible + 2);
        Console.WriteLine();
        Console.CursorVisible = true;
    }
}
