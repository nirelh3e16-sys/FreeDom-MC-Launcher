using System.Collections.Concurrent;
using System.Text.RegularExpressions;

// Перевод интерфейса. Исходный язык — русский: в коде лежат русские фразы, а язык — это словарь
// «русская фраза (или её часть) → перевод». Перевод применяется при выводе текста, до выравнивания.
// Пользовательские данные (названия профилей, ники, описания проектов) переводом не затрагиваются.
static class Lang
{
    static Dictionary<string, string> _table = new();
    static Regex? _matcher;
    static readonly ConcurrentDictionary<string, string> Cache = new();

    // Код текущего языка: ru, en или код своего языка из папки lang
    public static string Code { get; private set; } = "ru";

    // Куда записывать фразы без перевода (включается переменной среды FREEDOM_LANG_DEBUG=1)
    public static string? MissingLogPath { get; set; }

    static readonly bool Debug = Environment.GetEnvironmentVariable("FREEDOM_LANG_DEBUG") == "1";
    static readonly object LogLock = new();

    // Включает язык. Для русского (исходного) словарь не нужен.
    public static void Use(string code, IReadOnlyDictionary<string, string>? strings)
    {
        Code = code;
        Cache.Clear();
        _table = new Dictionary<string, string>();
        _matcher = null;

        if (code == "ru" || strings == null) return;

        foreach (var (key, value) in strings)
        {
            if (key != "" && value != "") _table[key] = value; // пустой перевод = не переведено
        }
        if (_table.Count == 0) return;

        // длинные фразы проверяются раньше коротких
        var pieces = _table.Keys.OrderByDescending(k => k.Length).Select(Piece);
        _matcher = new Regex(string.Join("|", pieces), RegexOptions.CultureInvariant);
    }

    // Фраза, начинающаяся или заканчивающаяся буквой, не должна находиться внутри чужого слова.
    static string Piece(string key)
    {
        string head = char.IsLetter(key[0]) ? @"(?<!\p{L})" : "";
        string tail = char.IsLetter(key[^1]) ? @"(?!\p{L})" : "";
        return head + Regex.Escape(key) + tail;
    }

    static bool HasCyrillic(string text)
    {
        foreach (char c in text)
        {
            if (c is >= 'А' and <= 'я' or 'ё' or 'Ё') return true;
        }
        return false;
    }

    // Переводит текст. Известные русские фразы заменяются на перевод, всё остальное остаётся как есть.
    public static string T(string text)
    {
        if (_matcher == null || text.Length == 0 || !HasCyrillic(text)) return text;
        return Cache.GetOrAdd(text, Translate);
    }

    static string Translate(string text)
    {
        if (_table.TryGetValue(text, out string? exact)) return exact;

        string result = _matcher!.Replace(text, m => _table[m.Value]);
        if (Debug && HasCyrillic(result)) LogMissing(text);
        return result;
    }

    static void LogMissing(string text)
    {
        if (MissingLogPath == null) return;
        try
        {
            lock (LogLock) File.AppendAllText(MissingLogPath, text.Replace("\n", "\\n") + Environment.NewLine);
        }
        catch
        {
            // журнал не критичен
        }
    }
}
