using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

record RunningGame(Profile Profile, Process Process, string LogPath);

static class GameLauncher
{
    const string LauncherName = "FreeDomMCLauncher";
    const string LauncherVersion = "0.10.0";

    static readonly Dictionary<string, RunningGame> Running = new(StringComparer.OrdinalIgnoreCase);

    public static string? LastLaunched { get; private set; }

    // Последнее событие (например, «игра закрыта»); главное меню показывает его и сбрасывает.
    public static string? LastEvent { get; set; }

    public static IReadOnlyList<string> RunningNames
    {
        get { lock (Running) return Running.Values.Where(g => !g.Process.HasExited).Select(g => g.Profile.ProfileName).ToList(); }
    }

    public static string LogPathFor(Profile profile)
        => Path.Combine(Paths.InstanceDir(profile.ProfileName), "launcher.log");

    public static int RunningCount
    {
        get { lock (Running) return Running.Values.Count(g => !g.Process.HasExited); }
    }

    public static bool IsRunning(string name)
    {
        lock (Running) return Running.TryGetValue(name, out var game) && !game.Process.HasExited;
    }

    // Подготавливает игру и запускает её в фоне. Лаунчер остаётся доступен (например, для команды Log).
    public static async Task LaunchAsync(Profile profile)
    {
        if (IsRunning(profile.ProfileName))
        {
            Console.WriteLine("Эта сборка уже запущена. Лог: команда Log.");
            return;
        }

        Console.WriteLine($"Подготовка Minecraft {profile.GameVersion}" +
                          (profile.Loader != "" ? $" ({profile.Loader})" : "") + "...");

        var baseVersion = await Installer.GetVersionJsonAsync(profile.GameVersion);
        string java = await ResolveJavaAsync(profile, (int?)baseVersion["javaVersion"]?["majorVersion"]);

        string versionId = await LoaderInstaller.EnsureAsync(profile, java);
        var ver = await Installer.GetVersionJsonAsync(versionId);
        var install = await Installer.InstallAsync(versionId, ver);
        await PresetManager.SyncAsync(profile);

        string gameDir = Paths.InstanceDir(profile.ProfileName);
        Directory.CreateDirectory(gameDir);

        var args = BuildArgs(install, profile, versionId, gameDir);

        var psi = new ProcessStartInfo
        {
            FileName = java,
            WorkingDirectory = gameDir,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };
        foreach (string arg in args) psi.ArgumentList.Add(arg);

        // Весь вывод игры пишем в файл, его читает команда Log
        string logPath = LogPathFor(profile);
        var writer = new StreamWriter(
            new FileStream(logPath, FileMode.Create, FileAccess.Write, FileShare.ReadWrite),
            new UTF8Encoding(false)) { AutoFlush = true };
        writer.WriteLine("# FreeDom MC Launcher, сборка: " + profile.ProfileName);
        writer.WriteLine("# " + java + " " + string.Join(' ', args));

        var process = Process.Start(psi) ?? throw new Exception("Не удалось запустить Java.");
        var sync = new object();
        DataReceivedEventHandler onLine = (_, e) =>
        {
            if (e.Data != null) lock (sync) writer.WriteLine(e.Data);
        };
        process.OutputDataReceived += onLine;
        process.ErrorDataReceived += onLine;
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();

        lock (Running) Running[profile.ProfileName] = new RunningGame(profile, process, logPath);
        LastLaunched = profile.ProfileName;

        Console.WriteLine("Игра запущена. Лог можно открыть в главном меню («Лог игры»).");

        _ = Task.Run(async () =>
        {
            await process.WaitForExitAsync();
            process.WaitForExit(); // дождаться, пока дочитается весь вывод
            lock (sync)
            {
                writer.WriteLine($"# игра закрыта, код {process.ExitCode}");
                writer.Dispose();
            }
            LastEvent = $"Игра «{profile.ProfileName}» закрыта (код {process.ExitCode}).";
        });
    }

    // Открывает новое окно консоли, в котором идёт лог игры.
    public static void OpenLogWindow(string logPath)
    {
        try
        {
            if (OperatingSystem.IsWindows())
            {
                // Новое окно cmd, в котором сам лаунчер работает как просмотрщик лога (--log)
                string exe = Environment.ProcessPath ?? "";
                string host = Path.GetFileNameWithoutExtension(exe).Equals("dotnet", StringComparison.OrdinalIgnoreCase)
                    ? $"\"{System.Reflection.Assembly.GetEntryAssembly()!.Location}\" "
                    : "";
                Process.Start(new ProcessStartInfo("cmd.exe")
                {
                    UseShellExecute = true,
                    Arguments = $"/k \"\"{exe}\" {host}--log \"{logPath}\"\""
                });
                return;
            }

            if (OperatingSystem.IsMacOS())
            {
                var mac = new ProcessStartInfo("osascript") { UseShellExecute = false };
                mac.ArgumentList.Add("-e");
                mac.ArgumentList.Add($"tell application \"Terminal\" to do script \"tail -n 300 -f '{logPath}'\"");
                Process.Start(mac);
                return;
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine("Не удалось открыть окно лога: " + ex.Message);
            Console.WriteLine("Файл лога: " + logPath);
            return;
        }

        // Linux: пробуем популярные терминалы
        var terminals = new (string Exe, string[] Args)[]
        {
            ("x-terminal-emulator", new[] { "-e", "tail", "-n", "300", "-f", logPath }),
            ("gnome-terminal", new[] { "--", "tail", "-n", "300", "-f", logPath }),
            ("konsole", new[] { "-e", "tail", "-n", "300", "-f", logPath }),
            ("xfce4-terminal", new[] { "-e", $"tail -n 300 -f '{logPath}'" }),
            ("xterm", new[] { "-e", "tail", "-n", "300", "-f", logPath })
        };
        foreach (var (exe, termArgs) in terminals)
        {
            try
            {
                var psi = new ProcessStartInfo(exe) { UseShellExecute = false };
                foreach (string a in termArgs) psi.ArgumentList.Add(a);
                Process.Start(psi);
                return;
            }
            catch
            {
                // этого терминала нет, пробуем следующий
            }
        }
        Console.WriteLine("Не нашёл терминал. Открой файл лога вручную: " + logPath);
    }

    static async Task<string> ResolveJavaAsync(Profile profile, int? required)
    {
        string java = profile.JavaPath;
        if (java == "" || java.Equals("auto", StringComparison.OrdinalIgnoreCase))
        {
            return await JavaManager.EnsureAsync(required);
        }

        CheckJava(java, required);
        return java;
    }

    static List<string> BuildArgs(InstallResult install, Profile profile, string versionId, string gameDir)
    {
        var ver = install.Version;
        string classpath = string.Join(Path.PathSeparator, install.Classpath.Append(install.ClientJar));

        var vars = new Dictionary<string, string>
        {
            ["auth_player_name"] = profile.Username,
            ["version_name"] = versionId,
            ["game_directory"] = gameDir,
            ["assets_root"] = Paths.Assets,
            ["game_assets"] = Paths.Assets,
            ["assets_index_name"] = (string)ver["assetIndex"]!["id"]!,
            ["auth_uuid"] = OfflineUuid(profile.Username),
            ["auth_access_token"] = "0",
            ["auth_session"] = "0",
            ["clientid"] = "",
            ["auth_xuid"] = "",
            ["user_type"] = "legacy",
            ["user_properties"] = "{}",
            ["version_type"] = (string)ver["type"]!,
            ["natives_directory"] = install.NativesDir,
            ["launcher_name"] = LauncherName,
            ["launcher_version"] = LauncherVersion,
            ["classpath"] = classpath,
            ["library_directory"] = Paths.Libraries,            // нужно Forge/NeoForge
            ["classpath_separator"] = Path.PathSeparator.ToString()
        };

        string Substitute(string text)
        {
            foreach (var pair in vars) text = text.Replace("${" + pair.Key + "}", pair.Value);
            return text;
        }

        var jvm = new List<string>();
        var game = new List<string>();

        if (ver["arguments"] is JsonNode arguments)
        {
            Collect(arguments["jvm"], jvm);
            Collect(arguments["game"], game);
        }
        else
        {
            // Старый формат (до 1.13)
            jvm.Add("-Djava.library.path=${natives_directory}");
            jvm.Add("-cp");
            jvm.Add("${classpath}");
            game.AddRange(((string)ver["minecraftArguments"]!).Split(' ', StringSplitOptions.RemoveEmptyEntries));
        }

        int maxMemory = profile.MemoryMb;
        int minMemory = Math.Min(profile.MinMemoryMb > 0 ? profile.MinMemoryMb : 512, maxMemory);

        var result = new List<string> { $"-Xmx{maxMemory}M", $"-Xms{minMemory}M" };
        result.AddRange(jvm.Select(Substitute));
        result.AddRange(SplitArgs(profile.JvmArgs)); // свои флаги идут после стандартных и могут их переопределять
        if (install.LoggingArg != null) result.Add(install.LoggingArg);
        result.Add((string)ver["mainClass"]!);
        result.AddRange(game.Select(Substitute));
        return result;
    }

    // Делит строку флагов по пробелам, учитывая кавычки.
    static IEnumerable<string> SplitArgs(string text)
    {
        foreach (Match match in Regex.Matches(text, "\"([^\"]*)\"|[^\\s\"]+"))
        {
            yield return match.Groups[1].Success ? match.Groups[1].Value : match.Value;
        }
    }

    static void Collect(JsonNode? array, List<string> into)
    {
        if (array is not JsonArray items) return;

        foreach (var item in items)
        {
            if (item is JsonValue)
            {
                into.Add((string)item!);
            }
            else if (item is JsonObject obj && Installer.RulesAllow(obj["rules"]))
            {
                var value = obj["value"];
                if (value is JsonArray list)
                {
                    foreach (var entry in list) into.Add((string)entry!);
                }
                else if (value != null)
                {
                    into.Add((string?)value ?? "");
                }
            }
        }
    }

    // Офлайн-UUID так же считает и сама игра для не авторизованных игроков.
    static string OfflineUuid(string name)
    {
        byte[] hash = MD5.HashData(Encoding.UTF8.GetBytes("OfflinePlayer:" + name));
        hash[6] = (byte)((hash[6] & 0x0f) | 0x30);
        hash[8] = (byte)((hash[8] & 0x3f) | 0x80);
        string hex = Convert.ToHexString(hash).ToLowerInvariant();
        return $"{hex[..8]}-{hex[8..12]}-{hex[12..16]}-{hex[16..20]}-{hex[20..]}";
    }

    static void CheckJava(string javaPath, int? required)
    {
        int? found = DetectJavaMajor(javaPath);
        string need = required != null ? $"Java {required}+" : "Java";
        const string hint = " Можно включить автоскачивание: команда Settings, пункт «Java», значение auto.";

        if (found == null)
        {
            throw new Exception($"Java не найдена ({javaPath}). Нужна {need}." + hint);
        }
        if (required != null && found < required)
        {
            throw new Exception($"Нужна {need}, а найдена Java {found}." + hint);
        }
    }

    static int? DetectJavaMajor(string javaPath)
    {
        try
        {
            var psi = new ProcessStartInfo(javaPath, "-version") { RedirectStandardError = true, UseShellExecute = false };
            using var process = Process.Start(psi)!;
            string output = process.StandardError.ReadToEnd();
            process.WaitForExit();

            var match = Regex.Match(output, "version \"(\\d+)(?:\\.(\\d+))?");
            if (!match.Success) return null;

            int major = int.Parse(match.Groups[1].Value);
            if (major == 1 && match.Groups[2].Success) major = int.Parse(match.Groups[2].Value); // 1.8 -> 8
            return major;
        }
        catch
        {
            return null;
        }
    }
}
