using System.Diagnostics;
using System.IO.Compression;
using System.Text.Json.Nodes;

static class LoaderInstaller
{
    const string FabricApi = "https://meta.fabricmc.net/v2";
    const string QuiltApi = "https://meta.quiltmc.org/v3";

    public static async Task<string> ResolveLatestAsync(string loader, string mcVersion)
    {
        return loader switch
        {
            "fabric" => await LatestFromMetaAsync(FabricApi, mcVersion, true),
            "quilt" => await LatestFromMetaAsync(QuiltApi, mcVersion, false),
            "forge" => await LatestForgeAsync(mcVersion),
            "neoforge" => await LatestNeoForgeAsync(mcVersion),
            _ => throw new Exception("Неизвестный загрузчик: " + loader)
        };
    }

    static async Task<string> LatestFromMetaAsync(string api, string mc, bool hasStableFlag)
    {
        var list = JsonNode.Parse(await Downloader.GetStringAsync($"{api}/versions/loader/{mc}"))!.AsArray();
        if (list.Count == 0) throw new Exception($"Для Minecraft {mc} нет такого загрузчика.");

        var pick = hasStableFlag
            ? list.FirstOrDefault(v => (bool?)v!["loader"]!["stable"] == true)
            : list.FirstOrDefault(v => !((string)v!["loader"]!["version"]!).Contains('-'));
        pick ??= list[0];
        return (string)pick!["loader"]!["version"]!;
    }

    static async Task<string> LatestForgeAsync(string mc)
    {
        var json = JsonNode.Parse(await Downloader.GetStringAsync(
            "https://files.minecraftforge.net/net/minecraftforge/forge/promotions_slim.json"))!;
        var promos = json["promos"]!.AsObject();
        string? version = (string?)promos[mc + "-recommended"] ?? (string?)promos[mc + "-latest"];
        return version ?? throw new Exception($"Для Minecraft {mc} нет Forge.");
    }

    static async Task<string> LatestNeoForgeAsync(string mc)
    {
        // Minecraft 1.21.1 -> NeoForge 21.1.x, Minecraft 1.21 -> 21.0.x
        string[] parts = mc.Split('.');
        if (parts.Length < 2 || parts[0] != "1") throw new Exception($"Не знаю, как найти NeoForge для {mc}.");
        string prefix = parts[1] + "." + (parts.Length > 2 ? parts[2] : "0") + ".";

        var json = JsonNode.Parse(await Downloader.GetStringAsync(
            "https://maven.neoforged.net/api/maven/versions/releases/net/neoforged/neoforge"))!;
        var versions = json["versions"]!.AsArray().Select(v => (string)v!).Where(v => v.StartsWith(prefix)).ToList();

        string? pick = versions.LastOrDefault(v => !v.Contains('-')) ?? versions.LastOrDefault();
        return pick ?? throw new Exception($"Для Minecraft {mc} нет NeoForge.");
    }

    // Гарантирует, что загрузчик установлен. Возвращает id версии, с которой нужно запускать игру.
    public static async Task<string> EnsureAsync(Profile profile, string javaPath)
    {
        if (profile.Loader == "") return profile.GameVersion;

        string mc = profile.GameVersion;
        string lv = profile.LoaderVersion != "" ? profile.LoaderVersion : await ResolveLatestAsync(profile.Loader, mc);

        switch (profile.Loader)
        {
            case "fabric":
                return await EnsureMetaProfileAsync(FabricApi, $"fabric-loader-{lv}-{mc}", mc, lv);
            case "quilt":
                return await EnsureMetaProfileAsync(QuiltApi, $"quilt-loader-{lv}-{mc}", mc, lv);
            case "forge":
                return await EnsureInstallerAsync(profile, javaPath,
                    $"https://maven.minecraftforge.net/net/minecraftforge/forge/{mc}-{lv}/forge-{mc}-{lv}-installer.jar",
                    $"forge-{mc}-{lv}-installer.jar",
                    new[] { "--installClient", "--install-client" });
            case "neoforge":
                return await EnsureInstallerAsync(profile, javaPath,
                    $"https://maven.neoforged.net/releases/net/neoforged/neoforge/{lv}/neoforge-{lv}-installer.jar",
                    $"neoforge-{lv}-installer.jar",
                    new[] { "--install-client", "--installClient" });
            default:
                throw new Exception("Неизвестный загрузчик: " + profile.Loader);
        }
    }

    // Fabric и Quilt отдают готовый JSON профиля, ничего запускать не нужно.
    static async Task<string> EnsureMetaProfileAsync(string api, string expectedId, string mc, string lv)
    {
        string expectedPath = Path.Combine(Paths.Versions, expectedId, expectedId + ".json");
        if (File.Exists(expectedPath)) return expectedId;

        Console.WriteLine("Скачивание загрузчика...");
        string json = await Downloader.GetStringAsync($"{api}/versions/loader/{mc}/{lv}/profile/json");
        string id = (string)JsonNode.Parse(json)!["id"]!;

        string path = Path.Combine(Paths.Versions, id, id + ".json");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await File.WriteAllTextAsync(path, json);
        return id;
    }

    // Forge и NeoForge ставятся официальным установщиком (.jar), который сам патчит игру.
    static async Task<string> EnsureInstallerAsync(Profile profile, string javaPath, string url, string fileName, string[] installArgs)
    {
        string installer = Path.Combine(Paths.Root, "installers", fileName);
        if (File.Exists(installer))
        {
            await Downloader.EnsureFileAsync(url, installer);
        }
        else
        {
            var bar = new ProgressBar("Установщик");
            await Downloader.EnsureFileAsync(url, installer, null, -1, f => bar.Report(f));
            bar.Done();
        }

        string id;
        using (var zip = ZipFile.OpenRead(installer))
        {
            var entry = zip.GetEntry("version.json")
                ?? throw new Exception("Этот установщик (старый Forge до 1.13) пока не поддерживается.");
            using var reader = new StreamReader(entry.Open());
            id = (string)JsonNode.Parse(reader.ReadToEnd())!["id"]!;
        }

        string versionJson = Path.Combine(Paths.Versions, id, id + ".json");
        if (File.Exists(versionJson)) return id;

        // Установщику нужны ванильный клиент и файл launcher_profiles.json
        var vanilla = await Installer.GetVersionJsonAsync(profile.GameVersion);
        await Installer.InstallAsync(profile.GameVersion, vanilla);

        string launcherProfiles = Path.Combine(Paths.Root, "launcher_profiles.json");
        if (!File.Exists(launcherProfiles)) File.WriteAllText(launcherProfiles, "{\"profiles\":{}}");

        foreach (string installArg in installArgs)
        {
            Console.WriteLine("Запуск установщика (это может занять несколько минут)...");
            var psi = new ProcessStartInfo
            {
                FileName = javaPath,
                WorkingDirectory = Paths.Root,
                UseShellExecute = false
            };
            psi.ArgumentList.Add("-jar");
            psi.ArgumentList.Add(installer);
            psi.ArgumentList.Add(installArg);
            psi.ArgumentList.Add(Paths.Root);

            using var process = Process.Start(psi) ?? throw new Exception("Не удалось запустить Java.");
            await process.WaitForExitAsync();
            if (process.ExitCode == 0 && File.Exists(versionJson)) return id;
        }

        throw new Exception("Установщик загрузчика завершился с ошибкой. Смотри сообщения выше.");
    }
}
