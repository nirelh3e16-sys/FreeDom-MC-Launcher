using System.Globalization;
using System.IO.Compression;
using System.Net;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

record ModrinthHit(string Id, string Title, string Description, long Downloads, string Type,
    string? IconUrl = null, int? Color = null);

record ProjectDetails(
    string Id,
    string Slug,
    string Title,
    string Description,
    string Body,
    string Author,
    DateTimeOffset Published,
    DateTimeOffset Updated,
    long Downloads,
    long Followers,
    string Type,
    List<string> Loaders,
    List<string> GameVersions,
    string License)
{
    public string PageUrl => $"https://modrinth.com/{Type}/{Slug}";
}

static class Modrinth
{
    const string Api = "https://api.modrinth.com/v2";

    static async Task<JsonNode> GetJsonAsync(string path)
        => JsonNode.Parse(await Downloader.GetStringAsync(Api + path))!;

    static string Q(string text) => Uri.EscapeDataString(text);

    // Какие загрузчики подходят профилю (Quilt умеет запускать моды Fabric).
    static string[] LoadersFor(string loader) => loader switch
    {
        "quilt" => new[] { "quilt", "fabric" },
        "" => Array.Empty<string>(),
        _ => new[] { loader }
    };

    static JsonNode? PickRelease(JsonArray versions)
        => versions.FirstOrDefault(v => (string?)v!["version_type"] == "release") ?? versions.FirstOrDefault();

    static JsonNode PickFile(JsonNode version)
    {
        var files = version["files"]!.AsArray();
        return files.FirstOrDefault(f => (bool?)f!["primary"] == true) ?? files[0]!;
    }

    // ---------- поиск и описание проекта ----------

    // type: mod, modpack, resourcepack, shader
    public static async Task<List<ModrinthHit>> SearchAsync(string type, string query, Profile? profile)
    {
        var facets = new JsonArray { new JsonArray { "project_type:" + type } };
        if (profile != null)
        {
            facets.Add(new JsonArray { "versions:" + profile.GameVersion });
            if (type == "mod")
            {
                var categories = new JsonArray();
                foreach (string loader in LoadersFor(profile.Loader)) categories.Add("categories:" + loader);
                facets.Add(categories);
            }
        }

        var result = await GetJsonAsync($"/search?query={Q(query)}&limit=10&facets={Q(facets.ToJsonString())}");
        return result["hits"]!.AsArray()
            .Select(h => new ModrinthHit(
                (string)h!["project_id"]!,
                (string)h["title"]!,
                (string)h["description"]!,
                (long)h["downloads"]!,
                type,
                (string?)h["icon_url"],
                (int?)h["color"]))
            .ToList();
    }

    static DateTimeOffset ParseDate(string? text)
        => DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var date)
            ? date
            : DateTimeOffset.UtcNow;

    static List<string> StringList(JsonNode? node)
        => node is JsonArray array ? array.Select(x => (string)x!).ToList() : new List<string>();

    // Подробности проекта: автор, даты, загрузки, полное описание.
    public static async Task<ProjectDetails> GetDetailsAsync(string projectId)
    {
        var project = await GetJsonAsync("/project/" + Q(projectId));

        string author = "";
        try
        {
            var members = (await GetJsonAsync($"/project/{Q(projectId)}/members")).AsArray();
            var owner = members.FirstOrDefault(m => (string?)m!["role"] == "Owner") ?? members.FirstOrDefault();
            author = (string?)owner?["user"]?["username"] ?? "";
        }
        catch
        {
            // автор не критичен: просто не покажем
        }

        return new ProjectDetails(
            projectId,
            (string?)project["slug"] ?? projectId,
            (string?)project["title"] ?? projectId,
            (string?)project["description"] ?? "",
            (string?)project["body"] ?? "",
            author,
            ParseDate((string?)project["published"]),
            ParseDate((string?)project["updated"]),
            (long?)project["downloads"] ?? 0,
            (long?)project["followers"] ?? 0,
            (string?)project["project_type"] ?? "mod",
            StringList(project["loaders"]),
            StringList(project["game_versions"]),
            (string?)project["license"]?["name"] ?? (string?)project["license"]?["id"] ?? "");
    }

    // Превращает markdown-описание в обычные строки: без картинок, html и разметки.
    public static List<string> BodyToLines(string markdown, int width)
    {
        string text = markdown.Replace("\r\n", "\n").Replace("\r", "\n");
        text = Regex.Replace(text, @"!\[[^\]]*\]\([^)]*\)", "");                       // картинки
        text = Regex.Replace(text, @"<img[^>]*>", "", RegexOptions.IgnoreCase);
        text = Regex.Replace(text, @"<br\s*/?>", "\n", RegexOptions.IgnoreCase);
        text = Regex.Replace(text, @"</?(p|div|h[1-6]|li|ul|ol|table|tr)[^>]*>", "\n", RegexOptions.IgnoreCase);
        text = Regex.Replace(text, @"<[^>]+>", "");                                    // остальные html-теги
        text = WebUtility.HtmlDecode(text);
        text = Regex.Replace(text, @"\[([^\]]*)\]\([^)]*\)", "$1");                    // ссылки -> текст
        text = Regex.Replace(text, @"^\s{0,3}#{1,6}\s*", "", RegexOptions.Multiline);  // заголовки
        text = Regex.Replace(text, @"^\s*[-*+]\s+", "• ", RegexOptions.Multiline);     // списки
        text = text.Replace("**", "").Replace("__", "").Replace("`", "");

        var result = new List<string>();
        foreach (string line in Ui.Wrap(text.Trim(), width))
        {
            if (line == "" && (result.Count == 0 || result[^1] == "")) continue; // без подряд идущих пустых строк
            result.Add(line);
        }
        return result;
    }

    // ---------- установка модов, ресурспаков, шейдеров ----------

    // Последняя подходящая версия проекта для версии игры и загрузчика профиля (null, если такой нет).
    static async Task<JsonNode?> FindCompatibleVersionAsync(Profile profile, string projectId, string type)
    {
        string url = $"/project/{Q(projectId)}/version?game_versions={Q(new JsonArray { profile.GameVersion }.ToJsonString())}";
        if (type == "mod")
        {
            var loaders = new JsonArray();
            foreach (string loader in LoadersFor(profile.Loader)) loaders.Add(loader);
            url += "&loaders=" + Q(loaders.ToJsonString());
        }

        return PickRelease((await GetJsonAsync(url)).AsArray());
    }

    // Установка мода, ресурспака или шейдера (с обязательными зависимостями).
    public static async Task InstallProjectAsync(Profile profile, string projectId, string type, HashSet<string>? visited = null)
    {
        visited ??= new HashSet<string>();
        if (!visited.Add(projectId)) return;

        var version = await FindCompatibleVersionAsync(profile, projectId, type);
        if (version == null)
        {
            Ui.Warn($"{projectId}: нет версии для Minecraft {profile.GameVersion}");
            return;
        }
        await InstallVersionAsync(profile, version, type, visited);
    }

    // Для пресетов: true — установлено, false — проект не поддерживает версию игры или загрузчик профиля.
    public static async Task<bool> TryInstallProjectAsync(Profile profile, string projectId, string type)
    {
        var version = await FindCompatibleVersionAsync(profile, projectId, type);
        if (version == null) return false;

        await InstallVersionAsync(profile, version, type, new HashSet<string> { projectId });
        return true;
    }

    static async Task InstallVersionAsync(Profile profile, JsonNode version, string type, HashSet<string> visited)
    {
        string projectId = (string)version["project_id"]!;
        visited.Add(projectId);

        string folder = type switch
        {
            "mod" => "mods",
            "resourcepack" => "resourcepacks",
            "shader" => "shaderpacks",
            _ => throw new Exception("Этот тип проектов не поддерживается: " + type)
        };

        var file = PickFile(version);
        string name = Path.GetFileName((string)file["filename"]!);
        string target = Path.Combine(Paths.InstanceDir(profile.ProfileName), folder, name);

        var bar = new ProgressBar(name, 32);
        await Downloader.EnsureFileAsync((string)file["url"]!, target, (string?)file["hashes"]?["sha1"], -1, f => bar.Report(f));
        bar.Done();

        await RememberAsync(profile, folder, name, projectId, type);

        if (type != "mod") return;

        foreach (var dep in version["dependencies"]?.AsArray() ?? new JsonArray())
        {
            if ((string?)dep!["dependency_type"] != "required") continue;

            string? depProject = (string?)dep["project_id"];
            string? depVersion = (string?)dep["version_id"];
            if (depProject != null && visited.Contains(depProject)) continue;

            if (depVersion != null)
            {
                await InstallVersionAsync(profile, await GetJsonAsync("/version/" + depVersion), type, visited);
            }
            else if (depProject != null)
            {
                await InstallProjectAsync(profile, depProject, type, visited);
            }
        }
    }

    // Запоминаем, что файл поставлен с Modrinth (название и описание нужны для списка модов).
    static async Task RememberAsync(Profile profile, string folder, string fileName, string projectId, string type)
    {
        try
        {
            var project = await GetJsonAsync("/project/" + Q(projectId));
            InstanceMods.Remember(profile, folder + "/" + fileName, new InstalledRecord
            {
                ProjectId = projectId,
                Slug = (string?)project["slug"] ?? "",
                Title = (string?)project["title"] ?? fileName,
                Description = (string?)project["description"] ?? "",
                Type = type
            });
        }
        catch
        {
            // если запись не получилась, мод всё равно установлен
        }
    }

    // ---------- сборки .mrpack ----------

    // Установка сборки с Modrinth: скачивает .mrpack и создаёт профиль.
    public static async Task<Profile> InstallModpackAsync(string projectId, string title, Func<string, bool> nameTaken)
    {
        var versions = (await GetJsonAsync($"/project/{Q(projectId)}/version")).AsArray();
        var version = PickRelease(versions) ?? throw new Exception("У сборки нет версий.");
        var file = PickFile(version);

        string packPath = Path.Combine(Paths.Root, "modpacks", Path.GetFileName((string)file["filename"]!));
        var bar = new ProgressBar("Сборка");
        await Downloader.EnsureFileAsync((string)file["url"]!, packPath, (string?)file["hashes"]?["sha1"], -1, f => bar.Report(f));
        bar.Done();

        return await ImportModpackFileAsync(packPath, title, nameTaken);
    }

    // Название сборки из файла .mrpack (чтобы предложить его как название профиля).
    public static string ReadModpackName(string packPath)
    {
        using var zip = OpenPack(packPath, out JsonNode index);
        return (string?)index["name"] ?? Path.GetFileNameWithoutExtension(packPath);
    }

    static ZipArchive OpenPack(string packPath, out JsonNode index)
    {
        if (!File.Exists(packPath)) throw new Exception("Файл не найден: " + packPath);

        ZipArchive zip;
        try
        {
            zip = ZipFile.OpenRead(packPath);
        }
        catch (InvalidDataException)
        {
            throw new Exception("Файл не похож на сборку .mrpack (это не zip-архив).");
        }

        var entry = zip.GetEntry("modrinth.index.json");
        if (entry == null)
        {
            zip.Dispose();
            throw new Exception("Это не сборка Modrinth: в архиве нет modrinth.index.json. Сборки CurseForge пока не поддерживаются.");
        }

        using (var reader = new StreamReader(entry.Open()))
        {
            index = JsonNode.Parse(reader.ReadToEnd())!;
        }
        return zip;
    }

    // Создаёт профиль из файла .mrpack: скачивает файлы сборки и распаковывает overrides.
    public static async Task<Profile> ImportModpackFileAsync(string packPath, string? title, Func<string, bool> nameTaken)
    {
        using var zip = OpenPack(packPath, out JsonNode index);
        title ??= (string?)index["name"] ?? Path.GetFileNameWithoutExtension(packPath);

        var deps = index["dependencies"]!.AsObject();
        string mc = (string)deps["minecraft"]!;
        string loader = "";
        string loaderVersion = "";
        foreach (var (key, loaderName) in new[] { ("fabric-loader", "fabric"), ("quilt-loader", "quilt"), ("forge", "forge"), ("neoforge", "neoforge") })
        {
            if (deps[key] != null)
            {
                loader = loaderName;
                loaderVersion = (string)deps[key]!;
            }
        }

        string name = title;
        for (int n = 2; nameTaken(name); n++) name = $"{title} ({n})";

        var profile = new Profile
        {
            ProfileName = name,
            ProfileDescription = "Сборка Modrinth: " + title,
            GameVersion = mc,
            Loader = loader,
            LoaderVersion = loaderVersion
        };

        string dir = Path.GetFullPath(Paths.InstanceDir(name));
        Directory.CreateDirectory(dir);
        string dirPrefix = dir + Path.DirectorySeparatorChar;

        var files = index["files"]!.AsArray();
        var bar = new ProgressBar("Файлы сборки");
        int done = 0;
        foreach (var f in files)
        {
            bar.Report(done / (double)Math.Max(1, files.Count), $"{done + 1}/{files.Count}");
            done++;
            if ((string?)f!["env"]?["client"] == "unsupported") continue;

            string rel = (string)f["path"]!;
            string target = Path.GetFullPath(Path.Combine(dir, rel));
            if (!target.StartsWith(dirPrefix)) throw new Exception("Небезопасный путь в сборке: " + rel);

            await Downloader.EnsureFileAsync((string)f["downloads"]![0]!, target, (string?)f["hashes"]?["sha1"]);
        }
        bar.Done($"{files.Count}/{files.Count}");

        ExtractOverrides(zip, "overrides/", dir);
        ExtractOverrides(zip, "client-overrides/", dir);
        return profile;
    }

    static void ExtractOverrides(ZipArchive zip, string prefix, string dir)
    {
        string dirPrefix = dir + Path.DirectorySeparatorChar;
        foreach (var entry in zip.Entries)
        {
            if (!entry.FullName.StartsWith(prefix) || entry.FullName.EndsWith('/')) continue;

            string target = Path.GetFullPath(Path.Combine(dir, entry.FullName[prefix.Length..]));
            if (!target.StartsWith(dirPrefix)) continue;

            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            entry.ExtractToFile(target, true);
        }
    }
}
