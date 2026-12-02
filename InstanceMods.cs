using System.IO.Compression;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

record ModEntry(string FileName, string Title, string Description, long SizeBytes, bool FromModrinth);

// Запись о проекте, установленном с Modrinth (хранится в папке сборки).
class InstalledRecord
{
    public string ProjectId { get; set; } = "";
    public string Slug { get; set; } = "";
    public string Title { get; set; } = "";
    public string Description { get; set; } = "";
    public string Type { get; set; } = "mod";
}

static class InstanceMods
{
    static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    static string MetaPath(Profile profile)
        => Path.Combine(Paths.InstanceDir(profile.ProfileName), "modrinth_projects.json");

    static Dictionary<string, InstalledRecord> LoadMeta(Profile profile)
    {
        try
        {
            string path = MetaPath(profile);
            if (File.Exists(path))
            {
                return JsonSerializer.Deserialize<Dictionary<string, InstalledRecord>>(File.ReadAllText(path), Options)
                       ?? new Dictionary<string, InstalledRecord>();
            }
        }
        catch
        {
            // повреждённый файл не должен мешать показывать моды
        }
        return new Dictionary<string, InstalledRecord>();
    }

    // key — путь внутри сборки, например "mods/sodium.jar"
    public static void Remember(Profile profile, string key, InstalledRecord record)
    {
        var meta = LoadMeta(profile);
        meta[key] = record;

        Directory.CreateDirectory(Path.GetDirectoryName(MetaPath(profile))!);
        File.WriteAllText(MetaPath(profile), JsonSerializer.Serialize(meta, Options));
    }

    // Установлен ли проект с Modrinth (запись есть и файл на месте).
    public static bool IsInstalled(Profile profile, string projectId)
    {
        string root = Paths.InstanceDir(profile.ProfileName);
        foreach (var (key, record) in LoadMeta(profile))
        {
            if (record.ProjectId != projectId) continue;
            if (File.Exists(Path.Combine(root, key.Replace('/', Path.DirectorySeparatorChar)))) return true;
        }
        return false;
    }

    // Все моды сборки: из Modrinth (по записям) и положенные вручную (описание берём из самого .jar).
    public static List<ModEntry> List(Profile profile)
    {
        string dir = Path.Combine(Paths.InstanceDir(profile.ProfileName), "mods");
        if (!Directory.Exists(dir)) return new List<ModEntry>();

        var meta = LoadMeta(profile);
        var result = new List<ModEntry>();

        foreach (string path in Directory.GetFiles(dir, "*.jar"))
        {
            string file = Path.GetFileName(path);
            long size = new FileInfo(path).Length;

            if (meta.TryGetValue("mods/" + file, out var record) && record.Title != "")
            {
                result.Add(new ModEntry(file, record.Title, record.Description, size, true));
            }
            else
            {
                var (name, description) = ReadJarInfo(path);
                result.Add(new ModEntry(file, string.IsNullOrWhiteSpace(name) ? Path.GetFileNameWithoutExtension(file) : name, description ?? "", size, false));
            }
        }

        return result.OrderBy(m => m.Title, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    static string Clean(string? text)
        => text == null ? "" : Regex.Replace(text, @"\s+", " ").Trim();

    // Название и описание из метаданных мода (Fabric, Quilt, Forge, NeoForge).
    static (string? Name, string? Description) ReadJarInfo(string jarPath)
    {
        try
        {
            using var zip = ZipFile.OpenRead(jarPath);
            var json = new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip };

            var fabric = zip.GetEntry("fabric.mod.json");
            if (fabric != null)
            {
                var node = JsonNode.Parse(ReadEntry(fabric), null, json);
                return (Clean((string?)node?["name"]), Clean((string?)node?["description"]));
            }

            var quilt = zip.GetEntry("quilt.mod.json");
            if (quilt != null)
            {
                var metadata = JsonNode.Parse(ReadEntry(quilt), null, json)?["quilt_loader"]?["metadata"];
                return (Clean((string?)metadata?["name"]), Clean((string?)metadata?["description"]));
            }

            foreach (string tomlName in new[] { "META-INF/neoforge.mods.toml", "META-INF/mods.toml" })
            {
                var toml = zip.GetEntry(tomlName);
                if (toml == null) continue;

                string text = ReadEntry(toml);
                var name = Regex.Match(text, "displayName\\s*=\\s*[\"']([^\"']*)[\"']");
                var description = Regex.Match(text, "description\\s*=\\s*('''|\"\"\"|\"|')(.*?)\\1", RegexOptions.Singleline);
                return (name.Success ? Clean(name.Groups[1].Value) : null,
                        description.Success ? Clean(description.Groups[2].Value) : null);
            }
        }
        catch
        {
            // не получилось прочитать jar — покажем просто имя файла
        }
        return (null, null);
    }

    static string ReadEntry(ZipArchiveEntry entry)
    {
        using var reader = new StreamReader(entry.Open());
        return reader.ReadToEnd();
    }
}
