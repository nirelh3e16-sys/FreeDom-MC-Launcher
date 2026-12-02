using System.Formats.Tar;
using System.IO.Compression;
using System.Runtime.InteropServices;

static class JavaManager
{
    // LTS-версии Java, которые выпускает Eclipse Temurin
    static readonly int[] LtsVersions = { 8, 11, 17, 21, 25 };

    static string RuntimeDir => Path.Combine(Paths.Root, "runtime");

    // Нужна версия не ниже required: берём ближайшую LTS (например, для Java 16 это 17).
    public static int PickMajor(int required) => LtsVersions.FirstOrDefault(v => v >= required, required);

    // Возвращает путь к java; при необходимости скачивает её.
    public static async Task<string> EnsureAsync(int? required)
    {
        int major = PickMajor(required ?? 17);
        string dir = Path.Combine(RuntimeDir, "java-" + major);

        string? exe = FindJava(dir);
        if (exe != null) return exe;

        string os = Installer.OsName switch { "windows" => "windows", "osx" => "mac", _ => "linux" };
        string arch = RuntimeInformation.OSArchitecture switch
        {
            Architecture.Arm64 => "aarch64",
            Architecture.X86 => "x32",
            _ => "x64"
        };
        bool isZip = os == "windows";

        Directory.CreateDirectory(RuntimeDir);
        string archive = Path.Combine(RuntimeDir, $"java-{major}" + (isZip ? ".zip" : ".tar.gz"));
        string url = $"https://api.adoptium.net/v3/binary/latest/{major}/ga/{os}/{arch}/jre/hotspot/normal/eclipse";

        Ui.Info($"Java {major} не найдена, скачиваю (Eclipse Temurin)…");
        try
        {
            var downloadBar = new ProgressBar($"Java {major}");
            await Downloader.EnsureFileAsync(url, archive, null, -1, f => downloadBar.Report(f));
            downloadBar.Done();
        }
        catch (HttpRequestException)
        {
            throw new Exception($"Не удалось скачать Java {major} для {os}/{arch}. " +
                                "Установи Java сам и укажи путь к ней: Настройки профиля, пункт «Java».");
        }

        // Распаковываем во временную папку, чтобы недокачанная Java не считалась установленной
        string part = dir + ".part";
        if (Directory.Exists(part)) Directory.Delete(part, true);
        Directory.CreateDirectory(part);

        try
        {
            if (isZip)
            {
                ExtractZip(archive, part);
            }
            else
            {
                Ui.Info("Распаковка Java…");
                await using var file = File.OpenRead(archive);
                await using var gzip = new GZipStream(file, CompressionMode.Decompress);
                await TarFile.ExtractToDirectoryAsync(gzip, part, true);
            }
        }
        catch
        {
            if (File.Exists(archive)) File.Delete(archive);
            if (Directory.Exists(part)) Directory.Delete(part, true);
            throw;
        }

        if (Directory.Exists(dir)) Directory.Delete(dir, true);
        Directory.Move(part, dir);
        File.Delete(archive);

        return FindJava(dir) ?? throw new Exception("В скачанном архиве не нашлось java.");
    }

    static void ExtractZip(string archive, string destination)
    {
        string root = Path.GetFullPath(destination) + Path.DirectorySeparatorChar;
        var bar = new ProgressBar("Распаковка Java");

        using var zip = ZipFile.OpenRead(archive);
        int total = zip.Entries.Count;
        int done = 0;

        foreach (var entry in zip.Entries)
        {
            string target = Path.GetFullPath(Path.Combine(destination, entry.FullName));
            if (!target.StartsWith(root, StringComparison.OrdinalIgnoreCase))
            {
                throw new Exception("Небезопасный путь в архиве: " + entry.FullName);
            }

            if (entry.FullName.EndsWith('/'))
            {
                Directory.CreateDirectory(target);
            }
            else
            {
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                entry.ExtractToFile(target, true);
            }

            done++;
            bar.Report(done / (double)total);
        }
        bar.Done();
    }

    static string? FindJava(string dir)
    {
        if (!Directory.Exists(dir)) return null;

        string name = Installer.OsName == "windows" ? "java.exe" : "java";
        return Directory.EnumerateFiles(dir, name, SearchOption.AllDirectories)
            .FirstOrDefault(f => Path.GetFileName(Path.GetDirectoryName(f)) == "bin");
    }
}
