using System.Globalization;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json.Nodes;

static class Downloader
{
    static readonly HttpClient Http = CreateClient();

    static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("FreeDomMCLauncher/0.4 (FreeDom Studio)");
        return client;
    }

    public static Task<string> GetStringAsync(string url) => Http.GetStringAsync(url);

    public static Task<byte[]> GetBytesAsync(string url) => Http.GetByteArrayAsync(url);

    static string Sha1(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(SHA1.HashData(stream)).ToLowerInvariant();
    }

    // Скачивает файл, только если его нет или он повреждён. progress получает долю 0..1.
    public static async Task EnsureFileAsync(string url, string path, string? sha1 = null, long size = -1, Action<double>? progress = null)
    {
        if (File.Exists(path))
        {
            bool valid = sha1 != null ? Sha1(path) == sha1
                : size >= 0 ? new FileInfo(path).Length == size
                : true;
            if (valid)
            {
                progress?.Invoke(1);
                return;
            }
        }

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string tmp = path + ".tmp";

        for (int attempt = 1; ; attempt++)
        {
            try
            {
                using (var response = await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead))
                {
                    response.EnsureSuccessStatusCode();
                    long? total = response.Content.Headers.ContentLength;

                    await using var source = await response.Content.ReadAsStreamAsync();
                    await using var file = File.Create(tmp);
                    var buffer = new byte[81920];
                    long received = 0;
                    int count;
                    while ((count = await source.ReadAsync(buffer)) > 0)
                    {
                        await file.WriteAsync(buffer.AsMemory(0, count));
                        received += count;
                        if (progress != null && total > 0) progress((double)received / total.Value);
                    }
                }
                if (sha1 != null && Sha1(tmp) != sha1)
                {
                    throw new IOException("Неверная контрольная сумма: " + url);
                }
                File.Move(tmp, path, true);
                progress?.Invoke(1);
                return;
            }
            catch when (attempt < 3)
            {
                await Task.Delay(500 * attempt);
            }
        }
    }
}

record InstallResult(JsonNode Version, List<string> Classpath, string NativesDir, string? LoggingArg, string ClientJar);

static class Installer
{
    const string ManifestUrl = "https://piston-meta.mojang.com/mc/game/version_manifest_v2.json";

    public static string OsName =>
        RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ? "windows" :
        RuntimeInformation.IsOSPlatform(OSPlatform.OSX) ? "osx" : "linux";

    static string OsArch => RuntimeInformation.OSArchitecture switch
    {
        Architecture.X86 => "x86",
        Architecture.Arm64 => "arm64",
        _ => "x64"
    };

    static async Task<JsonNode> GetManifestAsync()
        => JsonNode.Parse(await Downloader.GetStringAsync(ManifestUrl))!;

    public static async Task<string> GetLatestReleaseAsync()
    {
        var manifest = await GetManifestAsync();
        return (string)manifest["latest"]!["release"]!;
    }

    // Дата выхода версии игры по манифесту Mojang; null, если узнать не получилось.
    public static async Task<DateTimeOffset?> GetReleaseTimeAsync(string versionId)
    {
        try
        {
            var manifest = await GetManifestAsync();
            var entry = manifest["versions"]!.AsArray().FirstOrDefault(v => (string?)v!["id"] == versionId);
            string? time = (string?)entry?["releaseTime"];
            return DateTimeOffset.TryParse(time, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var date)
                ? date
                : null;
        }
        catch
        {
            return null;
        }
    }

    public static async Task<List<string>> ListVersionsAsync(bool includeSnapshots)
    {
        var manifest = await GetManifestAsync();
        return manifest["versions"]!.AsArray()
            .Where(v => includeSnapshots || (string?)v!["type"] == "release")
            .Select(v => (string)v!["id"]!)
            .ToList();
    }

    // Правила (rules) из JSON версии: подходит ли элемент для этой ОС.
    public static bool RulesAllow(JsonNode? rules)
    {
        if (rules is not JsonArray arr || arr.Count == 0) return true;

        bool allowed = false;
        foreach (var rule in arr)
        {
            bool match = rule!["features"] == null; // условия-«фичи» (демо, свои размеры окна) не применяем
            var os = rule["os"];
            if (os != null)
            {
                string? name = (string?)os["name"];
                string? arch = (string?)os["arch"];
                if (name != null && name != OsName) match = false;
                if (arch != null && arch != OsArch) match = false;
            }
            if (match) allowed = (string)rule["action"]! == "allow";
        }
        return allowed;
    }

    // Загружает JSON версии. Если версия наследуется (Fabric, Forge...), склеивает её с родительской.
    public static async Task<JsonNode> GetVersionJsonAsync(string versionId)
    {
        string jsonPath = Path.Combine(Paths.Versions, versionId, versionId + ".json");

        if (!File.Exists(jsonPath))
        {
            var manifest = await GetManifestAsync();
            var entry = manifest["versions"]!.AsArray().FirstOrDefault(v => (string?)v!["id"] == versionId)
                ?? throw new Exception($"Версия {versionId} не найдена. Список версий смотри в разделе «Версии Minecraft».");
            await Downloader.EnsureFileAsync((string)entry["url"]!, jsonPath, (string?)entry["sha1"]);
        }

        var ver = JsonNode.Parse(File.ReadAllText(jsonPath))!;
        string? parentId = (string?)ver["inheritsFrom"];
        if (parentId == null)
        {
            ver["_jarId"] = versionId; // из какой версии берём client.jar
            return ver;
        }

        var parent = await GetVersionJsonAsync(parentId);
        return Merge(parent, ver);
    }

    static JsonNode Merge(JsonNode parent, JsonNode child)
    {
        var result = parent.DeepClone().AsObject();

        foreach (var (key, value) in child.AsObject())
        {
            if (key is "libraries" or "arguments" or "inheritsFrom") continue;
            result[key] = value?.DeepClone();
        }

        // Библиотеки: сначала дочерние, из родительских берём те, которых у ребёнка нет
        var childLibs = child["libraries"]?.AsArray() ?? new JsonArray();
        var childKeys = new HashSet<string>(childLibs.Select(l => LibKey(l!)));
        var libs = new JsonArray();
        foreach (var lib in childLibs) libs.Add(lib!.DeepClone());
        foreach (var lib in parent["libraries"]!.AsArray())
        {
            if (!childKeys.Contains(LibKey(lib!))) libs.Add(lib!.DeepClone());
        }
        result["libraries"] = libs;

        // Аргументы: родительские + дочерние
        if (parent["arguments"] != null || child["arguments"] != null)
        {
            var args = new JsonObject();
            foreach (string kind in new[] { "jvm", "game" })
            {
                var list = new JsonArray();
                foreach (var source in new[] { parent, child })
                {
                    foreach (var item in source["arguments"]?[kind]?.AsArray() ?? new JsonArray())
                    {
                        list.Add(item!.DeepClone());
                    }
                }
                args[kind] = list;
            }
            result["arguments"] = args;
        }

        return result;
    }

    static string LibKey(JsonNode lib)
    {
        string name = (string)lib["name"]!;
        int at = name.IndexOf('@');
        if (at >= 0) name = name[..at];
        string[] p = name.Split(':');
        return p.Length > 3 ? $"{p[0]}:{p[1]}:{p[3]}" : $"{p[0]}:{p[1]}";
    }

    // group:artifact:version[:classifier][@ext] -> путь в maven-репозитории
    static string MavenPath(string name)
    {
        string ext = "jar";
        int at = name.IndexOf('@');
        if (at >= 0)
        {
            ext = name[(at + 1)..];
            name = name[..at];
        }
        string[] p = name.Split(':');
        string file = $"{p[1]}-{p[2]}" + (p.Length > 3 ? "-" + p[3] : "") + "." + ext;
        return $"{p[0].Replace('.', '/')}/{p[1]}/{p[2]}/{file}";
    }

    public static async Task<InstallResult> InstallAsync(string versionId, JsonNode ver)
    {
        string jarId = (string)ver["_jarId"]!;

        var client = ver["downloads"]!["client"]!;
        string clientJar = Path.Combine(Paths.Versions, jarId, jarId + ".jar");
        var clientBar = new ProgressBar("Клиент игры");
        await Downloader.EnsureFileAsync((string)client["url"]!, clientJar, (string)client["sha1"]!, -1, f => clientBar.Report(f));
        clientBar.Done();

        string nativesDir = Path.Combine(Paths.Versions, versionId, "natives");
        var classpath = await InstallLibrariesAsync(ver, nativesDir);

        await InstallAssetsAsync(ver);

        string? loggingArg = null;
        var logging = ver["logging"]?["client"];
        if (logging != null)
        {
            var file = logging["file"]!;
            string logPath = Path.Combine(Paths.Assets, "log_configs", (string)file["id"]!);
            await Downloader.EnsureFileAsync((string)file["url"]!, logPath, (string)file["sha1"]!);
            loggingArg = ((string)logging["argument"]!).Replace("${path}", logPath);
        }

        return new InstallResult(ver, classpath, nativesDir, loggingArg, clientJar);
    }

    static async Task<List<string>> InstallLibrariesAsync(JsonNode ver, string nativesDir)
    {
        var classpath = new List<string>();
        var libs = ver["libraries"]!.AsArray();
        int done = 0;
        var bar = new ProgressBar("Библиотеки");

        foreach (var lib in libs)
        {
            done++;
            bar.Report((done - 1) / (double)libs.Count, $"{done}/{libs.Count}");
            if (!RulesAllow(lib!["rules"])) continue;

            string name = (string)lib["name"]!;
            var downloads = lib["downloads"];

            // Старый формат: нативные библиотеки лежат в classifiers
            var natives = lib["natives"];
            if (natives != null)
            {
                string? classifier = (string?)natives[OsName];
                var nativeArtifact = classifier == null ? null
                    : downloads?["classifiers"]?[classifier.Replace("${arch}", Environment.Is64BitOperatingSystem ? "64" : "32")];
                if (nativeArtifact != null)
                {
                    string nativePath = Path.Combine(Paths.Libraries, (string)nativeArtifact["path"]!);
                    await Downloader.EnsureFileAsync((string)nativeArtifact["url"]!, nativePath, (string)nativeArtifact["sha1"]!);
                    ExtractNatives(nativePath, nativesDir);
                }
            }

            string relPath;
            string url;
            string? sha1;
            var artifact = downloads?["artifact"];
            if (artifact != null)
            {
                relPath = (string?)artifact["path"] ?? MavenPath(name);
                url = (string?)artifact["url"] ?? "";
                sha1 = (string?)artifact["sha1"];
            }
            else if (downloads == null)
            {
                // Формат Fabric/Quilt: только имя и адрес maven-репозитория
                string baseUrl = ((string?)lib["url"] ?? "https://libraries.minecraft.net/").TrimEnd('/') + "/";
                relPath = MavenPath(name);
                url = baseUrl + relPath;
                sha1 = (string?)lib["sha1"];
            }
            else
            {
                continue;
            }

            string path = Path.Combine(Paths.Libraries, relPath);
            if (url != "")
            {
                await Downloader.EnsureFileAsync(url, path, sha1);
            }
            else if (!File.Exists(path))
            {
                continue; // файл должен был создать установщик Forge
            }

            if (!classpath.Contains(path)) classpath.Add(path);

            // Новый формат: natives — обычные библиотеки с именем ...:natives-windows
            if (name.Contains(":natives-")) ExtractNatives(path, nativesDir);
        }

        bar.Done($"{libs.Count}/{libs.Count}");
        return classpath;
    }

    static void ExtractNatives(string jarPath, string nativesDir)
    {
        Directory.CreateDirectory(nativesDir);
        using var zip = ZipFile.OpenRead(jarPath);
        foreach (var entry in zip.Entries)
        {
            if (entry.FullName.EndsWith('/') || entry.FullName.StartsWith("META-INF")) continue;
            string ext = Path.GetExtension(entry.Name).ToLowerInvariant();
            if (ext is not (".dll" or ".so" or ".dylib" or ".jnilib")) continue;

            string target = Path.Combine(nativesDir, entry.Name);
            if (!File.Exists(target)) entry.ExtractToFile(target);
        }
    }

    static async Task InstallAssetsAsync(JsonNode ver)
    {
        var index = ver["assetIndex"]!;
        string id = (string)index["id"]!;
        string indexPath = Path.Combine(Paths.Assets, "indexes", id + ".json");
        await Downloader.EnsureFileAsync((string)index["url"]!, indexPath, (string)index["sha1"]!);

        var objects = JsonNode.Parse(File.ReadAllText(indexPath))!["objects"]!.AsObject();
        int total = objects.Count;
        int done = 0;
        using var limit = new SemaphoreSlim(16);
        var bar = new ProgressBar("Ресурсы");

        var tasks = objects.Select(async item =>
        {
            string hash = (string)item.Value!["hash"]!;
            long size = (long)item.Value!["size"]!;
            string sub = hash[..2];
            string path = Path.Combine(Paths.Assets, "objects", sub, hash);

            await limit.WaitAsync();
            try
            {
                await Downloader.EnsureFileAsync($"https://resources.download.minecraft.net/{sub}/{hash}", path, null, size);
            }
            finally
            {
                limit.Release();
            }

            int count = Interlocked.Increment(ref done);
            bar.Report(count / (double)total, $"{count}/{total}");
        }).ToArray();

        await Task.WhenAll(tasks);
        bar.Done($"{total}/{total}");
    }
}
