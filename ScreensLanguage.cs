// Выбор языка в настройках лаунчера (часть Screens).
static partial class Screens
{
    // Вернёт код выбранного языка или null, если пользователь вышел.
    static string? PickLanguage()
    {
        Ui.Screen("Настройки  ›  Язык");
        Ui.WriteLine("  Выбери язык лаунчера:", ConsoleColor.White);
        Console.WriteLine();

        var languages = LangFiles.List();
        int current = Math.Max(0, languages.FindIndex(l => l.Code == Lang.Code));

        var items = languages.Select(l => new RichItem(
            l.Name, "", l.Code, l.BuiltIn ? "(встроенный)" : "(файл)", ConsoleColor.Green, Literal: true)).ToList();

        int index = Ui.RichMenu(items, current, hint: "↑↓ выбор   Enter — выбрать   Esc — назад");
        return index < 0 ? null : languages[index].Code;
    }
}
