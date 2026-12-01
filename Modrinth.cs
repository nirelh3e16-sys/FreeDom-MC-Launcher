using System.IO.Compression;
using System.Text.Json.Nodes;

record ModrinthHit(string Id, string Title, string Description, long Downloads);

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
                (long)h["downloads"]!))
            .ToList();
    }

    // Установка мода, ресурспака или шейдера (с обязательными зависимостями).
    public static async Task InstallProjectAsync(Profile profile, string projectId, string type, HashSet<string>? visited = null)
    {
        visited ??= new HashSet<string>();
        if (!visited.Add(projectId)) return;

        string url = $"/project/{Q(projectId)}/version?game_versions={Q(new JsonArray { profile.GameVersion }.ToJsonString())}";
        if (type == "mod")
        {
            var loaders = new JsonArray();
            foreach (string loader in LoadersFor(profile.Loader)) loaders.Add(loader);
            url += "&loaders=" + Q(loaders.ToJsonString());
        }

        var version = PickRelease((await GetJsonAsync(url)).AsArray());
        if (version == null)
        {
            Console.WriteLine($"  {projectId}: нет версии для Minecraft {profile.GameVersion}");
            return;
        }
        await InstallVersionAsync(profile, version, type, visited);
    }

    static async Task InstallVersionAsync(Profile profile, JsonNode version, string type, HashSet<string> visited)
    {
        visited.Add((string)version["project_id"]!);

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

        Console.WriteLine("  + " + name);
        await Downloader.EnsureFileAsync((string)file["url"]!, target, (string?)file["hashes"]?["sha1"]);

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

    // Установка сборки .mrpack: создаёт новый профиль и скачивает все её файлы.
    public static async Task<Profile> InstallModpackAsync(string projectId, string title, Func<string, bool> nameTaken)
    {
        var versions = (await GetJsonAsync($"/project/{Q(projectId)}/version")).AsArray();
        var version = PickRelease(versions) ?? throw new Exception("У сборки нет версий.");
        var file = PickFile(version);

        string packPath = Path.Combine(Paths.Root, "modpacks", Path.GetFileName((string)file["filename"]!));
        Console.WriteLine("Скачивание сборки...");
        await Downloader.EnsureFileAsync((string)file["url"]!, packPath, (string?)file["hashes"]?["sha1"]);

        using var zip = ZipFile.OpenRead(packPath);
        var indexEntry = zip.GetEntry("modrinth.index.json") ?? throw new Exception("В сборке нет modrinth.index.json.");
        JsonNode index;
        using (var reader = new StreamReader(indexEntry.Open()))
        {
            index = JsonNode.Parse(reader.ReadToEnd())!;
        }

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
        int done = 0;
        foreach (var f in files)
        {
            done++;
            Console.Write($"\rФайлы сборки: {done}/{files.Count}   ");
            if ((string?)f!["env"]?["client"] == "unsupported") continue;

            string rel = (string)f["path"]!;
            string target = Path.GetFullPath(Path.Combine(dir, rel));
            if (!target.StartsWith(dirPrefix)) throw new Exception("Небезопасный путь в сборке: " + rel);

            await Downloader.EnsureFileAsync((string)f["downloads"]![0]!, target, (string?)f["hashes"]?["sha1"]);
        }
        Console.WriteLine();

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
