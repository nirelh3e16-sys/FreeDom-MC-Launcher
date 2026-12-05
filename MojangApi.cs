using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

record MojangSkin(string Name, string Uuid, bool Slim, byte[] Png);

// Поиск скина по нику лицензионного аккаунта или по UUID через публичное API Mojang.
static class MojangApi
{
    static readonly HttpClient Http = CreateClient();

    static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("FreeDomMCLauncher/0.11");
        return client;
    }

    // UUID без дефисов в нижнем регистре или null, если это не UUID.
    public static string? NormalizeUuid(string text)
    {
        string plain = text.Trim().Replace("-", "");
        return Regex.IsMatch(plain, "^[0-9a-fA-F]{32}$") ? plain.ToLowerInvariant() : null;
    }

    public static string DashedUuid(string plain)
        => plain.Length == 32
            ? $"{plain[..8]}-{plain[8..12]}-{plain[12..16]}-{plain[16..20]}-{plain[20..]}"
            : plain;

    static void CheckLimits(HttpResponseMessage response)
    {
        if (response.StatusCode == HttpStatusCode.TooManyRequests)
        {
            throw new Exception("Mojang временно ограничил число запросов. Подожди минуту и повтори.");
        }
        response.EnsureSuccessStatusCode();
    }

    public static async Task<MojangSkin> FindSkinAsync(string query)
    {
        query = query.Trim();
        if (query == "") throw new Exception("Введи ник или UUID.");

        // 1. ник -> UUID
        string? uuid = NormalizeUuid(query);
        string name = "";
        if (uuid == null)
        {
            if (!Regex.IsMatch(query, "^[A-Za-z0-9_]{1,16}$"))
            {
                throw new Exception("Ник Minecraft состоит из латинских букв, цифр и «_» (до 16 символов). Либо введи UUID.");
            }

            using var lookup = await Http.GetAsync("https://api.mojang.com/users/profiles/minecraft/" + Uri.EscapeDataString(query));
            if (lookup.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.NoContent)
            {
                throw new Exception($"Игрок «{query}» не найден. Проверь ник: поиск работает только для лицензионных аккаунтов.");
            }
            CheckLimits(lookup);

            var found = JsonNode.Parse(await lookup.Content.ReadAsStringAsync())!;
            uuid = (string)found["id"]!;
            name = (string?)found["name"] ?? query;
        }

        // 2. UUID -> профиль с текстурами
        using var profileResponse = await Http.GetAsync($"https://sessionserver.mojang.com/session/minecraft/profile/{uuid}");
        if (profileResponse.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.NoContent)
        {
            throw new Exception("Аккаунт с таким UUID не найден.");
        }
        CheckLimits(profileResponse);

        var profile = JsonNode.Parse(await profileResponse.Content.ReadAsStringAsync())!;
        name = (string?)profile["name"] ?? name;

        var property = profile["properties"]?.AsArray().FirstOrDefault(p => (string?)p!["name"] == "textures");
        if (property == null) throw new Exception($"У игрока {name} нет данных о скине.");

        // значение — JSON в base64, внутри ссылка на PNG
        string json = Encoding.UTF8.GetString(Convert.FromBase64String((string)property["value"]!));
        var skin = JsonNode.Parse(json)?["textures"]?["SKIN"];
        if (skin == null) throw new Exception($"У игрока {name} нет собственного скина: у него стандартный.");

        string url = ((string)skin["url"]!).Replace("http://", "https://");
        bool slim = (string?)skin["metadata"]?["model"] == "slim";

        byte[] png = await Http.GetByteArrayAsync(url);
        return new MojangSkin(name, uuid, slim, png);
    }
}
