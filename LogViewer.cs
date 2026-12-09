using System.Text;
using System.Text.RegularExpressions;

// Режим «лаунчер как просмотрщик лога»: запускается в отдельном окне cmd командой `--log <файл>`.
static class LogViewer
{
    record Line(string Text, ConsoleColor Color);

    // Старые версии игры (до 1.13) пишут лог XML-событиями log4j; превращаем их в обычные строки.
    static readonly Regex EventStart = new(
        "<log4j:Event logger=\"([^\"]*)\" timestamp=\"(\\d+)\" level=\"([^\"]*)\" thread=\"([^\"]*)\"");

    const string MessageOpen = "<log4j:Message><![CDATA[";
    const string MessageClose = "]]></log4j:Message>";
    const string ThrowableOpen = "<log4j:Throwable><![CDATA[";
    const string ThrowableClose = "]]></log4j:Throwable>";

    static string _time = "", _level = "INFO", _thread = "";
    static bool _inMessage, _inThrowable;
    static readonly List<string> _pending = new();

    public static void Run(string path)
    {
        Console.OutputEncoding = Encoding.UTF8;
        Console.Title = "Minecraft log";

        Ui.WriteLine();
        Ui.Write("  FreeDom MC Launcher", Ui.Accent);
        Ui.WriteLine("  ›  лог игры", ConsoleColor.White);
        Ui.WriteLine("  " + path, Ui.Dim);
        Ui.WriteLine("  Закрой окно или нажми Ctrl+C, чтобы выйти.", Ui.Dim);
        Console.WriteLine();

        if (!File.Exists(path))
        {
            Ui.Error("Файл лога не найден.");
            return;
        }

        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(stream, new UTF8Encoding(false));

        // 1) Показываем последние 300 строк того, что уже записано
        var history = new Queue<Line>();
        string? raw;
        while ((raw = reader.ReadLine()) != null)
        {
            foreach (var line in Feed(raw))
            {
                history.Enqueue(line);
                if (history.Count > 300) history.Dequeue();
            }
        }
        foreach (var line in history) Print(line);

        // 2) Следим за новыми строками, пока игра не закроется
        bool closed = history.Any(l => l.Text.StartsWith("# игра закрыта"));
        while (true)
        {
            raw = reader.ReadLine();
            if (raw == null)
            {
                if (closed) break;
                Thread.Sleep(150);
                continue;
            }

            foreach (var line in Feed(raw))
            {
                Print(line);
                if (line.Text.StartsWith("# игра закрыта")) closed = true;
            }
        }

        Console.WriteLine();
        Ui.Pause("Игра закрыта. Нажми любую клавишу, чтобы закрыть окно…");
    }

    static void Print(Line line)
    {
        Console.ForegroundColor = line.Color;
        Console.WriteLine(line.Text.StartsWith("#") ? Lang.T(line.Text) : line.Text);
        Console.ResetColor();
    }

    static ConsoleColor LevelColor(string level) => level.ToUpperInvariant() switch
    {
        "WARN" => ConsoleColor.Yellow,
        "ERROR" or "FATAL" => ConsoleColor.Red,
        "DEBUG" or "TRACE" => ConsoleColor.DarkGray,
        _ => ConsoleColor.Gray
    };

    // Превращает одну сырую строку в 0..n красивых строк.
    static List<Line> Feed(string rawLine)
    {
        var result = new List<Line>();
        string raw = rawLine.TrimEnd();

        // Внутри многострочного блока CDATA (сообщение или стектрейс)
        if (_inMessage || _inThrowable)
        {
            string close = _inMessage ? MessageClose : ThrowableClose;
            if (raw.EndsWith(close))
            {
                _pending.Add(raw[..^close.Length]);
                Flush(result);
            }
            else
            {
                _pending.Add(raw);
            }
            return result;
        }

        string t = raw.Trim();

        var start = EventStart.Match(t);
        if (start.Success)
        {
            _thread = start.Groups[4].Value;
            _level = start.Groups[3].Value;
            _time = DateTimeOffset.FromUnixTimeMilliseconds(long.Parse(start.Groups[2].Value))
                .ToLocalTime().ToString("HH:mm:ss");
            return result;
        }

        if (t.StartsWith(MessageOpen) || t.StartsWith(ThrowableOpen))
        {
            _inMessage = t.StartsWith(MessageOpen);
            _inThrowable = !_inMessage;
            string open = _inMessage ? MessageOpen : ThrowableOpen;
            string close = _inMessage ? MessageClose : ThrowableClose;

            string rest = t[open.Length..];
            _pending.Clear();
            if (rest.EndsWith(close))
            {
                _pending.Add(rest[..^close.Length]);
                Flush(result);
            }
            else
            {
                _pending.Add(rest);
            }
            return result;
        }

        if (t == "</log4j:Event>" || t.StartsWith("</log4j:") || t.StartsWith("<log4j:")) return result;

        // Обычная строка (так пишут новые версии игры и сам лаунчер)
        if (t.StartsWith("#"))
        {
            string text = raw.Length > 140 ? raw[..120] + " …" : raw;
            result.Add(new Line(text, ConsoleColor.DarkGray));
        }
        else if (t.Contains("/ERROR]") || t.Contains("Exception"))
        {
            result.Add(new Line(raw, ConsoleColor.Red));
        }
        else if (t.Contains("/WARN]"))
        {
            result.Add(new Line(raw, ConsoleColor.Yellow));
        }
        else if (t.StartsWith("at ") || t.StartsWith("Caused by"))
        {
            result.Add(new Line("    " + t, ConsoleColor.DarkRed));
        }
        else
        {
            result.Add(new Line(raw, ConsoleColor.Gray));
        }
        return result;
    }

    // Собираем накопленное сообщение в строки вида [12:34:56] [Client thread/INFO]: текст
    static void Flush(List<Line> result)
    {
        if (_inMessage)
        {
            ConsoleColor color = LevelColor(_level);
            string prefix = $"[{_time}] [{_thread}/{_level}]: ";
            for (int i = 0; i < _pending.Count; i++)
            {
                result.Add(new Line(i == 0 ? prefix + _pending[i] : "    " + _pending[i], color));
            }
        }
        else
        {
            foreach (string line in _pending) result.Add(new Line("    " + line.Trim(), ConsoleColor.DarkRed));
        }

        _inMessage = false;
        _inThrowable = false;
        _pending.Clear();
    }
}
