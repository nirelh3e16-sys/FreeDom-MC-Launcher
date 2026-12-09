using System.Text;

// Подсказка для запроса: что, скорее всего, имел в виду пользователь, и результаты поиска по ней.
record SearchSuggestion(string Text, List<ModrinthHit> Hits);

// Умный поиск: если по запросу ничего не нашлось, предлагаем исправленный вариант.
// Лаунчер ничего не меняет сам, а спрашивает пользователя.
static class SmartSearch
{
    // Одни и те же клавиши в русской и английской раскладке
    const string RussianKeys = "йцукенгшщзхъфывапролджэячсмитьбю";
    const string EnglishKeys = "qwertyuiop[]asdfghjkl;'zxcvbnm,.";

    static readonly Dictionary<char, string> Translit = new()
    {
        ['а'] = "a", ['б'] = "b", ['в'] = "v", ['г'] = "g", ['д'] = "d", ['е'] = "e", ['ё'] = "e",
        ['ж'] = "zh", ['з'] = "z", ['и'] = "i", ['й'] = "y", ['к'] = "k", ['л'] = "l", ['м'] = "m",
        ['н'] = "n", ['о'] = "o", ['п'] = "p", ['р'] = "r", ['с'] = "s", ['т'] = "t", ['у'] = "u",
        ['ф'] = "f", ['х'] = "h", ['ц'] = "ts", ['ч'] = "ch", ['ш'] = "sh", ['щ'] = "sh", ['ъ'] = "",
        ['ы'] = "y", ['ь'] = "", ['э'] = "e", ['ю'] = "yu", ['я'] = "ya"
    };

    static bool IsCyrillic(char c) => char.ToLowerInvariant(c) is >= 'а' and <= 'я' or 'ё';

    // «ыщвшгь» -> «sodium» (текст набран в русской раскладке вместо английской)
    public static string? FixLayout(string text)
    {
        if (!text.Any(IsCyrillic)) return null;

        var sb = new StringBuilder();
        foreach (char c in text)
        {
            char lower = char.ToLowerInvariant(c);
            int index = RussianKeys.IndexOf(lower);
            if (index >= 0) sb.Append(EnglishKeys[index]);
            else if (lower == 'ё') sb.Append('`');
            else sb.Append(lower);
        }
        return sb.ToString().Trim();
    }

    // «содиум» -> «sodium»
    public static string? ToLatin(string text)
    {
        if (!text.Any(IsCyrillic)) return null;

        var sb = new StringBuilder();
        foreach (char c in text)
        {
            char lower = char.ToLowerInvariant(c);
            sb.Append(Translit.TryGetValue(lower, out string? latin) ? latin : lower.ToString());
        }
        return sb.ToString().Trim();
    }

    public static async Task<SearchSuggestion?> SuggestAsync(string type, string query, Profile? profile)
    {
        query = query.Trim();
        if (query == "") return null;

        // варианты запроса: исходный, с исправленной раскладкой, транслитерация
        var variants = new List<string> { query };
        foreach (string? variant in new[] { FixLayout(query), ToLatin(query) })
        {
            if (!string.IsNullOrWhiteSpace(variant) && !variants.Contains(variant, StringComparer.OrdinalIgnoreCase))
            {
                variants.Add(variant);
            }
        }

        // 1. исправленная раскладка или транслитерация находят проекты сразу
        foreach (string variant in variants.Skip(1))
        {
            var hits = await Modrinth.SearchAsync(type, variant, profile);
            if (hits.Count > 0) return new SearchSuggestion(variant, hits);
        }

        // 2. опечатки: ищем по началу слова и берём самое похожее название
        foreach (string variant in variants)
        {
            var suggestion = await FixTypoAsync(type, variant, profile);
            if (suggestion != null) return suggestion;
        }
        return null;
    }

    static async Task<SearchSuggestion?> FixTypoAsync(string type, string query, Profile? profile)
    {
        string q = query.ToLowerInvariant();
        if (q.Length < 4) return null;

        var prefixes = new[] { Math.Max(3, (q.Length + 1) / 2), Math.Max(3, q.Length - 2) }
            .Distinct()
            .Where(n => n < q.Length)
            .Select(n => q[..n])
            .Distinct()
            .ToList();

        // собираем кандидатов
        var pool = new Dictionary<string, ModrinthHit>();
        foreach (string prefix in prefixes)
        {
            foreach (var hit in await Modrinth.SearchAsync(type, prefix, profile)) pool[hit.Id] = hit;
        }

        int allowed = q.Length <= 4 ? 1 : q.Length <= 8 ? 2 : 3;
        ModrinthHit? best = null;
        int bestDistance = int.MaxValue;

        foreach (var hit in pool.Values.OrderByDescending(h => h.Downloads))
        {
            int distance = NameDistance(q, hit.Title);
            if (distance <= allowed && distance < bestDistance)
            {
                best = hit;
                bestDistance = distance;
            }
        }
        if (best == null) return null;

        var hits = await Modrinth.SearchAsync(type, best.Title, profile);
        return hits.Count > 0 ? new SearchSuggestion(best.Title, hits) : null;
    }

    // Насколько запрос похож на название: сравниваем с целым названием, без пробелов и с каждым словом.
    static int NameDistance(string query, string title)
    {
        string lower = title.ToLowerInvariant();
        var forms = new List<string> { lower, lower.Replace(" ", "") };
        forms.AddRange(lower.Split(new[] { ' ', '-', '_' }, StringSplitOptions.RemoveEmptyEntries).Where(w => w.Length >= 3));
        return forms.Min(f => Distance(query, f));
    }

    // Расстояние Дамерау: вставка, удаление, замена и перестановка соседних букв
    static int Distance(string a, string b)
    {
        var d = new int[a.Length + 1, b.Length + 1];
        for (int i = 0; i <= a.Length; i++) d[i, 0] = i;
        for (int j = 0; j <= b.Length; j++) d[0, j] = j;

        for (int i = 1; i <= a.Length; i++)
        {
            for (int j = 1; j <= b.Length; j++)
            {
                int cost = a[i - 1] == b[j - 1] ? 0 : 1;
                d[i, j] = Math.Min(Math.Min(d[i - 1, j] + 1, d[i, j - 1] + 1), d[i - 1, j - 1] + cost);

                if (i > 1 && j > 1 && a[i - 1] == b[j - 2] && a[i - 2] == b[j - 1])
                {
                    d[i, j] = Math.Min(d[i, j], d[i - 2, j - 2] + 1);
                }
            }
        }
        return d[a.Length, b.Length];
    }
}
