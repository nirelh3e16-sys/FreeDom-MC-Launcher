using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

record LanguageInfo(string Code, string Name, bool BuiltIn);

// Языки лаунчера. Встроены русский (исходный) и английский; свои языки лежат в корневой папке, в папке lang.
// Формат файла: { "meta": { "code": "de", "name": "Deutsch" }, "strings": { "русская фраза": "перевод" } }
static class LangFiles
{
    static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    public static string Dir => Path.Combine(Paths.DataRoot, "lang");

    // Язык системы: русский, если система русская, иначе английский.
    public static string SystemLanguage()
        => CultureInfo.CurrentUICulture.TwoLetterISOLanguageName.Equals("ru", StringComparison.OrdinalIgnoreCase) ? "ru" : "en";

    // Встроенный язык: нужен до выбора корневой папки (мастер первого запуска).
    public static void UseBuiltIn(string code) => Lang.Use(code, code == "en" ? LangEn.Strings : null);

    // Создаёт папку lang с файлами встроенных языков. Уже существующие файлы не трогает.
    public static void EnsureFiles()
    {
        Directory.CreateDirectory(Dir);
        WriteIfMissing("ru", "Русский", new Dictionary<string, string>());
        WriteIfMissing("en", "English", LangEn.Strings);
    }

    static void WriteIfMissing(string code, string name, IReadOnlyDictionary<string, string> strings)
    {
        string path = Path.Combine(Dir, code + ".json");
        if (!File.Exists(path)) File.WriteAllText(path, Serialize(code, name, strings, null));
    }

    static string Serialize(string code, string name, IReadOnlyDictionary<string, string> strings, string? help)
    {
        var meta = new JsonObject { ["code"] = code, ["name"] = name };
        if (help != null) meta["help"] = help;

        var translations = new JsonObject();
        foreach (var (key, value) in strings) translations[key] = value;

        var root = new JsonObject { ["meta"] = meta, ["strings"] = translations };
        return root.ToJsonString(Options);
    }

    sealed class LanguageFile
    {
        public string Code = "";
        public string Name = "";
        public Dictionary<string, string> Strings = new();
    }

    static LanguageFile? Read(string path)
    {
        try
        {
            var root = JsonNode.Parse(File.ReadAllText(path),
                documentOptions: new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });

            string code = (string?)root?["meta"]?["code"] ?? Path.GetFileNameWithoutExtension(path);
            string name = (string?)root?["meta"]?["name"] ?? code;
            var file = new LanguageFile { Code = code, Name = name };

            if (root?["strings"] is JsonObject strings)
            {
                foreach (var (key, value) in strings)
                {
                    if ((string?)value is string text) file.Strings[key] = text;
                }
            }
            return file;
        }
        catch
        {
            return null;
        }
    }

    static IEnumerable<string> LanguageFilePaths()
    {
        if (!Directory.Exists(Dir)) return Enumerable.Empty<string>();
        return Directory.GetFiles(Dir, "*.json")
            .Where(p => !Path.GetFileNameWithoutExtension(p).Equals("template", StringComparison.OrdinalIgnoreCase));
    }

    // Все доступные языки: встроенные и найденные в папке lang.
    public static List<LanguageInfo> List()
    {
        var result = new List<LanguageInfo> { new("ru", "Русский", true), new("en", "English", true) };

        foreach (string path in LanguageFilePaths())
        {
            var file = Read(path);
            if (file == null || result.Any(l => l.Code == file.Code)) continue;
            result.Add(new LanguageInfo(file.Code, file.Name, false));
        }
        return result;
    }

    // Включает язык. Основа — английский словарь, поверх него файл языка (если он есть),
    // так что непереведённые фразы остаются английскими.
    public static void Apply(string code)
    {
        if (code == "ru")
        {
            Lang.Use("ru", null);
            return;
        }

        var strings = new Dictionary<string, string>(LangEn.Strings);
        foreach (string path in LanguageFilePaths())
        {
            var file = Read(path);
            if (file == null || file.Code != code) continue;

            foreach (var (key, value) in file.Strings) strings[key] = value;
            break;
        }
        Lang.Use(code, strings);
    }

    // Вызывается после выбора корневой папки: создаёт папку lang и включает язык из настроек.
    public static void Initialize(string? chosenOnFirstRun)
    {
        try { EnsureFiles(); }
        catch { }

        Lang.MissingLogPath = Path.Combine(Dir, "_missing.log");

        string code = chosenOnFirstRun ?? LauncherSettings.Current.Language;
        if (code == "") code = SystemLanguage();
        if (!List().Any(l => l.Code == code)) code = SystemLanguage(); // файл языка удалили

        Apply(code);

        if (LauncherSettings.Current.Language != code)
        {
            LauncherSettings.Current.Language = code;
            LauncherSettings.Save();
        }
    }

    // Шаблон для перевода: все фразы лаунчера. Ключ — исходная русская фраза, значение — английский перевод, который нужно заменить.
    public static string ExportTemplate()
    {
        Directory.CreateDirectory(Dir);
        string path = Path.Combine(Dir, "template.json");

        const string help = "Change code and name, translate the values in 'strings' (keys are the original Russian phrases and must stay as they are), " +
                            "save the file as <code>.json in this folder and pick the language in the launcher settings. " +
                            "Phrases you leave empty fall back to English.";
        File.WriteAllText(path, Serialize("xx", "Your language", LangEn.Strings, help));
        return path;
    }
}
