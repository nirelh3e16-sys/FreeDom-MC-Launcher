using System.Globalization;
using System.Text;

// Элемент двухстрочного меню: название, под ним описание, справа размер (или число) и источник.
record RichItem(
    string Title,
    string Subtitle = "",
    string Right = "",
    string RightNote = "",
    ConsoleColor NoteColor = ConsoleColor.Gray,
    ConsoleColor? Swatch = null);

// Красивый консольный интерфейс: логотип, рамки, меню со стрелками, запросы.
static class Ui
{
    public const string Version = "0.10.0";

    // Акцентный цвет берётся из настроек лаунчера
    public static ConsoleColor Accent { get; set; } = ConsoleColor.White;
    public const ConsoleColor Dim = ConsoleColor.DarkGray;

    static readonly CultureInfo Ru = CreateRu();

    static CultureInfo CreateRu()
    {
        try { return CultureInfo.GetCultureInfo("ru-RU"); }
        catch { return CultureInfo.InvariantCulture; }
    }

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

    // Более тёмный оттенок акцента (для нижней части логотипа)
    public static ConsoleColor Dimmer(ConsoleColor color) => color switch
    {
        ConsoleColor.Yellow => ConsoleColor.DarkYellow,
        ConsoleColor.Cyan => ConsoleColor.DarkCyan,
        ConsoleColor.Green => ConsoleColor.DarkGreen,
        ConsoleColor.Red => ConsoleColor.DarkRed,
        ConsoleColor.Blue => ConsoleColor.DarkBlue,
        ConsoleColor.Magenta => ConsoleColor.DarkMagenta,
        ConsoleColor.White => ConsoleColor.Gray,
        ConsoleColor.Gray => ConsoleColor.DarkGray,
        _ => color
    };

    // Цвет текста на выделенной (залитой акцентом) строке: на тёмном акценте белый, на светлом чёрный
    static ConsoleColor HighlightForeground => (Accent is
        ConsoleColor.Black or ConsoleColor.DarkBlue or ConsoleColor.DarkGreen or ConsoleColor.DarkCyan or
        ConsoleColor.DarkRed or ConsoleColor.DarkMagenta or ConsoleColor.DarkGray or ConsoleColor.Blue)
        ? ConsoleColor.White : ConsoleColor.Black;

    static int ScreenWidth()
    {
        try { return Console.WindowWidth; }
        catch { return 100; }
    }

    // Ширина рамки: по окну, но не больше 100 символов
    public static int PanelWidth => Math.Clamp(ScreenWidth() - 2, 50, 100);

    // ---------- форматирование ----------

    public static string Size(long bytes)
    {
        if (bytes < 1024) return $"{bytes} Б";
        if (bytes < 1024 * 1024) return string.Format(Ru, "{0:N0} КБ", bytes / 1024.0);
        return string.Format(Ru, "{0:N1} МБ", bytes / 1024.0 / 1024.0);
    }

    public static string Number(long value) => value.ToString("N0", Ru);

    // 1 234 567 -> «1,2M», 12 345 -> «12,3K»
    public static string Compact(long value)
    {
        if (value >= 1_000_000) return string.Format(Ru, "{0:0.#}M", value / 1_000_000.0);
        if (value >= 1_000) return string.Format(Ru, "{0:0.#}K", value / 1_000.0);
        return value.ToString();
    }

    public static string Plural(int n, string one, string few, string many)
    {
        n = Math.Abs(n);
        int n10 = n % 10, n100 = n % 100;
        string word = n10 == 1 && n100 != 11 ? one
            : n10 is >= 2 and <= 4 && n100 is not (>= 12 and <= 14) ? few
            : many;
        return $"{n} {word}";
    }

    // Сколько времени прошло: «2 года 3 месяца», «5 дней»
    public static string Age(DateTimeOffset from)
    {
        var now = DateTimeOffset.UtcNow;
        int months = (now.Year - from.Year) * 12 + now.Month - from.Month;
        if (now.Day < from.Day) months--;
        if (months < 0) months = 0;

        int years = months / 12;
        int rest = months % 12;
        if (years == 0 && rest == 0)
        {
            int days = Math.Max(0, (int)(now - from).TotalDays);
            return days == 0 ? "меньше суток" : Plural(days, "день", "дня", "дней");
        }

        var parts = new List<string>();
        if (years > 0) parts.Add(Plural(years, "год", "года", "лет"));
        if (rest > 0) parts.Add(Plural(rest, "месяц", "месяца", "месяцев"));
        return string.Join(" ", parts);
    }

    public static string Ago(DateTimeOffset from)
    {
        string age = Age(from);
        return age == "меньше суток" ? "сегодня" : age + " назад";
    }

    // Перенос текста по словам на заданную ширину
    public static List<string> Wrap(string text, int width)
    {
        var lines = new List<string>();
        width = Math.Max(10, width);

        foreach (string paragraph in text.Replace("\r", "").Split('\n'))
        {
            if (paragraph.Trim() == "")
            {
                lines.Add("");
                continue;
            }

            var current = new StringBuilder();
            foreach (string rawWord in paragraph.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                string word = rawWord;
                if (word.Length > width)
                {
                    if (current.Length > 0) { lines.Add(current.ToString()); current.Clear(); }
                    while (word.Length > width) { lines.Add(word[..width]); word = word[width..]; }
                }
                if (current.Length > 0 && current.Length + 1 + word.Length > width)
                {
                    lines.Add(current.ToString());
                    current.Clear();
                }
                if (current.Length > 0) current.Append(' ');
                current.Append(word);
            }
            if (current.Length > 0) lines.Add(current.ToString());
        }
        return lines;
    }

    static string Fit(string text, int max)
    {
        text = text.Replace('\n', ' ').Replace('\r', ' ');
        if (max < 2) return "";
        return text.Length > max ? text[..(max - 1)] + "…" : text;
    }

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
    public static void Section(string text) => WriteLine("  " + text, Accent);

    // ---------- экраны ----------

    // Главный экран с большим логотипом. art — свои буквы (так установщик рисует INSTALLER).
    public static void Logo(string[]? art = null, string title = "M C   L A U N C H E R",
        string? version = null, string compactName = "FreeDom")
    {
        art ??= LogoLines;
        Console.Clear();
        Console.WriteLine();

        if (ScreenWidth() >= art[0].Length + 6)
        {
            for (int row = 0; row < art.Length; row++)
            {
                Console.Write("  ");
                // верхние строки ярче, нижние темнее, тень букв (рамочные символы) серая
                ConsoleColor fill = row < art.Length / 2 ? Accent : Dimmer(Accent);
                foreach (char c in art[row])
                {
                    Console.ForegroundColor = c == '█' ? fill : Dim;
                    Console.Write(c);
                }
                Console.WriteLine();
            }
        }
        else
        {
            WriteLine("  ▐▛███▜▌  " + compactName, Accent);
            WriteLine("  ▝▜█████▛▘", Dimmer(Accent));
        }

        Console.ResetColor();
        Console.Write("  ");
        Write(title, Accent);
        Write("   •   by FreeDom Studio   •   v" + (version ?? Version), Dim);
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
        Write(title.Length > width - 10 ? title[..(width - 11)] + "…" : title, ConsoleColor.White);
        int titleLength = Math.Min(title.Length, width - 10);
        Write(" " + new string('─', Math.Max(1, width - 8 - titleLength)) + "╮", Dim);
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

    // Вместо ввода пути открывает окно выбора файла. Вернёт "" если файл не выбран.
    // Если окна выбора файла нет (например, в голой консоли Linux), попросит ввести путь вручную.
    public static string PromptFile(string label, string dialogTitle, params (string Name, string Pattern)[] filters)
    {
        Console.CursorVisible = true;
        Console.Write("  ");
        Write(label, ConsoleColor.White);
        Console.WriteLine();
        Info("Открываю окно выбора файла…");

        try
        {
            string? path = FilePicker.Pick(dialogTitle, filters);
            if (path == null)
            {
                Info("Файл не выбран.");
                return "";
            }

            Write("  › ", Accent);
            Console.WriteLine(path);
            return path;
        }
        catch (NotSupportedException)
        {
            Info("Окно выбора файла недоступно, введи путь вручную.");
            return Prompt("Путь к файлу").Trim('"');
        }
    }

    // Выбор папки в окне вместо ввода пути. Вернёт "" если папка не выбрана.
    public static string PromptFolder(string label, string dialogTitle)
    {
        Console.CursorVisible = true;
        Console.Write("  ");
        Write(label, ConsoleColor.White);
        Console.WriteLine();
        Info("Открываю окно выбора папки…");

        try
        {
            string? path = FilePicker.PickFolder(dialogTitle);
            if (path == null)
            {
                Info("Папка не выбрана.");
                return "";
            }

            Write("  › ", Accent);
            Console.WriteLine(path);
            return path;
        }
        catch (NotSupportedException)
        {
            Info("Окно выбора папки недоступно, введи путь вручную.");
            return Prompt("Путь к папке").Trim('"');
        }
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

    // ---------- меню ----------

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
                string number = index < 9 ? (index + 1).ToString() : " ";
                string line = ("  " + (index == selected ? " ▸ " : "   ") + number + "  " + Fit(items[index], width - 8)).PadRight(width);
                Segment(line, ConsoleColor.Gray, index == selected);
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

    // Какая клавиша и на каком элементе закрыла RichMenu (когда она вернула -2).
    public static ConsoleKeyInfo LastKey { get; private set; }
    public static int LastIndex { get; private set; }

    // Меню из двухстрочных элементов: сверху название, ниже описание, справа размер и источник.
    // Если у элементов нет описаний, рисуется в одну строку.
    // Возвращает: индекс (Enter), -1 (Esc), -2 (сработала клавиша из exitKey, смотри LastKey и LastIndex).
    //   enterSelects=false — Enter ничего не делает (просто список)
    //   isChecked + toggle — флажки [x]: пробел переключает выбранный элемент прямо в меню
    //   exitKey — какие клавиши закрывают меню особым образом
    public static int RichMenu(IReadOnlyList<RichItem> items, int selected = 0,
        string hint = "↑↓ выбор   Enter — открыть   Esc — назад", bool enterSelects = true,
        Func<int, bool>? isChecked = null, Action<int>? toggle = null, Func<ConsoleKeyInfo, bool>? exitKey = null)
    {
        if (items.Count == 0) return -1;

        Console.CursorVisible = false;
        int top = Console.CursorTop;
        int width = PanelWidth - 4;
        bool twoLines = items.Any(i => i.Subtitle != "");
        int rowsPerItem = twoLines ? 2 : 1;
        int freeRows = Math.Max(4, Console.WindowHeight - top - 4);
        int visible = Math.Max(1, Math.Min(items.Count, freeRows / rowsPerItem));
        int offset = 0;
        selected = Math.Clamp(selected, 0, items.Count - 1);

        int checkWidth = isChecked != null ? 4 : 0;
        int prefix = 5 + checkWidth; // "  " + " ▸ " (+ "[x] ")
        int rightWidth = items.Max(i => i.Right.Length);
        int noteWidth = items.Max(i => i.RightNote.Length);
        int swatchWidth = items.Any(i => i.Swatch != null) ? 3 : 0;
        int tail = 2 + rightWidth + (noteWidth > 0 ? 2 + noteWidth : 0);
        int titleRoom = Math.Max(8, width - prefix - swatchWidth - tail - 1);
        int used = prefix + swatchWidth + titleRoom + tail;

        while (true)
        {
            if (selected < offset) offset = selected;
            if (selected >= offset + visible) offset = selected - visible + 1;

            Console.SetCursorPosition(0, top);
            for (int i = 0; i < visible; i++)
            {
                int index = offset + i;
                var item = items[index];
                bool active = index == selected;

                // строка 1: [флажок] название, справа размер и источник
                Segment("  " + (active ? " ▸ " : "   "), Accent, active);
                if (isChecked != null)
                {
                    bool on = isChecked(index);
                    Segment(on ? "[x] " : "[ ] ", on ? ConsoleColor.Green : Dim, active);
                }
                if (swatchWidth > 0)
                {
                    Console.BackgroundColor = item.Swatch ?? ConsoleColor.Black;
                    Console.Write("  ");
                    Console.ResetColor();
                    Segment(" ", ConsoleColor.Gray, active);
                }
                Segment(Fit(item.Title, titleRoom).PadRight(titleRoom), ConsoleColor.White, active);
                Segment("  " + item.Right.PadLeft(rightWidth), ConsoleColor.Gray, active);
                if (noteWidth > 0) Segment("  " + item.RightNote.PadRight(noteWidth), item.NoteColor, active);
                Segment(new string(' ', Math.Max(0, width - used)), ConsoleColor.Gray, active);
                Console.WriteLine();

                // строка 2: описание
                if (twoLines)
                {
                    int indent = prefix + 2;
                    Segment(new string(' ', indent), ConsoleColor.Gray, active);
                    Segment(Fit(item.Subtitle, width - indent).PadRight(Math.Max(0, width - indent)), ConsoleColor.DarkGray, active);
                    Console.WriteLine();
                }
            }

            Console.WriteLine();
            string more = items.Count > visible ? $"   ({selected + 1}/{items.Count})" : "";
            Write(Fit("  " + hint + more, width).PadRight(width), Dim);

            var key = Console.ReadKey(true);

            if (exitKey != null && exitKey(key))
            {
                LastKey = key;
                LastIndex = selected;
                Finish(top, visible * rowsPerItem);
                return -2;
            }

            if (key.Key == ConsoleKey.Spacebar && toggle != null)
            {
                toggle(selected);
                continue;
            }

            switch (key.Key)
            {
                case ConsoleKey.UpArrow: selected = (selected - 1 + items.Count) % items.Count; break;
                case ConsoleKey.DownArrow: selected = (selected + 1) % items.Count; break;
                case ConsoleKey.PageUp: selected = Math.Max(0, selected - visible); break;
                case ConsoleKey.PageDown: selected = Math.Min(items.Count - 1, selected + visible); break;
                case ConsoleKey.Home: selected = 0; break;
                case ConsoleKey.End: selected = items.Count - 1; break;
                case ConsoleKey.Escape:
                    Finish(top, visible * rowsPerItem);
                    return -1;
                case ConsoleKey.Enter:
                    if (enterSelects)
                    {
                        Finish(top, visible * rowsPerItem);
                        return selected;
                    }
                    break;
            }
        }
    }

    // Кусок строки: выбранная строка заливается акцентом
    static void Segment(string text, ConsoleColor color, bool active)
    {
        if (active)
        {
            Console.BackgroundColor = Accent;
            Console.ForegroundColor = HighlightForeground;
        }
        else
        {
            Console.ForegroundColor = color;
        }
        Console.Write(text);
        Console.ResetColor();
    }

    // Ставит курсор под меню, чтобы дальше можно было писать текст.
    static void Finish(int top, int rows)
    {
        Console.SetCursorPosition(0, top + rows + 2);
        Console.WriteLine();
        Console.CursorVisible = true;
    }

    // Просмотр длинного текста: стрелки, PgUp/PgDn, Home/End, Esc — выход.
    public static void Pager(string title, IReadOnlyList<string> lines)
    {
        Console.CursorVisible = false;
        int offset = 0;

        while (true)
        {
            Screen(title);
            int rows = Math.Max(5, Console.WindowHeight - Console.CursorTop - 2);
            int maxOffset = Math.Max(0, lines.Count - rows);
            offset = Math.Clamp(offset, 0, maxOffset);

            for (int i = 0; i < rows && offset + i < lines.Count; i++)
            {
                Console.WriteLine("  " + lines[offset + i]);
            }

            int last = Math.Min(lines.Count, offset + rows);
            string footer = $"  ↑↓ строка   PgUp/PgDn страница   Esc — назад      строки {Math.Min(offset + 1, lines.Count)}–{last} из {lines.Count}";
            Console.SetCursorPosition(0, Math.Max(0, Console.WindowHeight - 1));
            Write(Fit(footer, Math.Max(10, ScreenWidth() - 2)), Dim);

            var key = Console.ReadKey(true);
            if (key.Key == ConsoleKey.Escape || key.Key == ConsoleKey.Enter) break;
            if (key.Key == ConsoleKey.UpArrow) offset--;
            else if (key.Key == ConsoleKey.DownArrow) offset++;
            else if (key.Key == ConsoleKey.PageUp) offset -= rows - 1;
            else if (key.Key == ConsoleKey.PageDown || key.Key == ConsoleKey.Spacebar) offset += rows - 1;
            else if (key.Key == ConsoleKey.Home) offset = 0;
            else if (key.Key == ConsoleKey.End) offset = maxOffset;
        }

        Console.Clear();
        Console.CursorVisible = true;
    }
}

// Прогресс-бар в одной строке: «Библиотеки  [██████░░░░░░] 45%  12/39».
// Можно вызывать из нескольких потоков.
class ProgressBar
{
    const int BarWidth = 30;

    readonly string _label;
    readonly object _sync = new();
    int _lastPercent = -1;
    DateTime _lastDraw = DateTime.MinValue;

    public ProgressBar(string label, int labelWidth = 18)
    {
        _label = label.Length > labelWidth ? label[..(labelWidth - 1)] + "…" : label.PadRight(labelWidth);
    }

    public void Report(double fraction, string detail = "")
    {
        int percent = (int)Math.Clamp(fraction * 100, 0, 100);
        lock (_sync)
        {
            if (percent == _lastPercent) return;
            // не перерисовываем слишком часто, чтобы не мигало
            if (percent < 100 && (DateTime.UtcNow - _lastDraw).TotalMilliseconds < 40) return;
            _lastPercent = percent;
            _lastDraw = DateTime.UtcNow;
            Draw(percent, detail);
        }
    }

    // Дорисовывает 100% и переходит на новую строку.
    public void Done(string detail = "")
    {
        lock (_sync)
        {
            if (_lastPercent != 100) Draw(100, detail);
            _lastPercent = 100;
            Console.WriteLine();
        }
    }

    void Draw(int percent, string detail)
    {
        int filled = percent * BarWidth / 100;

        Console.Write("\r");
        Ui.Write("  " + _label + " ", ConsoleColor.Gray);
        Ui.Write("[", Ui.Dim);
        Ui.Write(new string('█', filled), Ui.Accent);
        Ui.Write(new string('░', BarWidth - filled), Ui.Dim);
        Ui.Write("] ", Ui.Dim);
        Ui.Write(percent.ToString().PadLeft(3) + "%", percent == 100 ? ConsoleColor.Green : ConsoleColor.White);
        if (detail != "") Ui.Write("  " + detail + "   ", Ui.Dim);
    }
}
