using System.Text.Json.Nodes;

static class Cleanup
{
    // Общие папки, которые лаунчер скачивает для всех сборок
    static readonly string[] SharedFolders = { "versions", "libraries", "assets", "runtime", "installers", "modpacks" };

    public static long SizeMb(string dir)
    {
        try
        {
            if (!Directory.Exists(dir)) return 0;
            long bytes = Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories).Sum(f => new FileInfo(f).Length);
            return bytes / 1024 / 1024;
        }
        catch
        {
            return 0;
        }
    }

    // Удаляем только внутри папки лаунчера, чтобы случайно не стереть чужое.
    static void DeleteInside(string dir, string root)
    {
        string full = Path.GetFullPath(dir);
        string prefix = Path.GetFullPath(root) + Path.DirectorySeparatorChar;
        if (!full.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            throw new Exception("Отказ: путь вне папки лаунчера: " + dir);
        }
        if (Directory.Exists(full)) Directory.Delete(full, true);
    }

    public static void DeleteInstance(Profile profile)
        => DeleteInside(Paths.InstanceDir(profile.ProfileName), Paths.Instances);

    // Версия игры и загрузчики, построенные на ней (versions/<id>).
    public static long VersionFilesSizeMb(string mcVersion)
        => FindVersionDirs(mcVersion).Sum(SizeMb);

    public static void DeleteVersionFiles(string mcVersion)
    {
        foreach (string dir in FindVersionDirs(mcVersion)) DeleteInside(dir, Paths.Versions);
    }

    static List<string> FindVersionDirs(string mcVersion)
    {
        var result = new List<string>();
        if (!Directory.Exists(Paths.Versions)) return result;

        foreach (string dir in Directory.GetDirectories(Paths.Versions))
        {
            string id = Path.GetFileName(dir);
            bool match = id == mcVersion;

            string json = Path.Combine(dir, id + ".json");
            if (!match && File.Exists(json))
            {
                try
                {
                    match = (string?)JsonNode.Parse(File.ReadAllText(json))?["inheritsFrom"] == mcVersion;
                }
                catch
                {
                    // повреждённый json просто пропускаем
                }
            }
            if (match) result.Add(dir);
        }
        return result;
    }

    // Библиотеки, ресурсы, скачанная Java и установщики.
    public static long SharedFilesSizeMb()
        => SharedFolders.Sum(name => SizeMb(Path.Combine(Paths.Root, name)));

    public static void DeleteSharedFiles()
    {
        foreach (string name in SharedFolders) DeleteInside(Path.Combine(Paths.Root, name), Paths.Root);

        string launcherProfiles = Path.Combine(Paths.Root, "launcher_profiles.json");
        if (File.Exists(launcherProfiles)) File.Delete(launcherProfiles);
    }
}
