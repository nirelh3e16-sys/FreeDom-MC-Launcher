static class Skins
{
    // Проект CustomSkinLoader на Modrinth
    const string CslProjectId = "idMHQ4n2";

    static string SkinPath(Profile profile)
        => Path.Combine(Paths.InstanceDir(profile.ProfileName), "CustomSkinLoader", "LocalSkin", "skins", profile.Username + ".png");

    public static async Task SetAsync(Profile profile, string sourcePath)
    {
        sourcePath = sourcePath.Trim().Trim('"');
        if (!File.Exists(sourcePath)) throw new Exception("Файл не найден.");
        CheckPng(sourcePath);

        string target = SkinPath(profile);
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        File.Copy(sourcePath, target, true);

        string modsDir = Path.Combine(Paths.InstanceDir(profile.ProfileName), "mods");
        bool installed = Directory.Exists(modsDir) &&
            Directory.EnumerateFiles(modsDir, "*.jar")
                .Any(f => Path.GetFileName(f).Contains("customskinloader", StringComparison.OrdinalIgnoreCase));

        if (!installed)
        {
            Console.WriteLine("Установка мода CustomSkinLoader...");
            await Modrinth.InstallProjectAsync(profile, CslProjectId, "mod");
        }
    }

    public static bool Remove(Profile profile)
    {
        string path = SkinPath(profile);
        if (!File.Exists(path)) return false;
        File.Delete(path);
        return true;
    }

    // Проверяем, что это PNG подходящего размера (64x64 или 64x32, а также HD-скины кратные 64).
    static void CheckPng(string path)
    {
        byte[] header = new byte[24];
        using (var stream = File.OpenRead(path))
        {
            if (stream.Read(header, 0, 24) < 24) throw new Exception("Файл слишком маленький для PNG.");
        }

        byte[] signature = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };
        if (!header.Take(8).SequenceEqual(signature)) throw new Exception("Это не PNG-файл.");

        int width = (header[16] << 24) | (header[17] << 16) | (header[18] << 8) | header[19];
        int height = (header[20] << 24) | (header[21] << 16) | (header[22] << 8) | header[23];

        if (width < 64 || width % 64 != 0 || (height != width && height * 2 != width))
        {
            throw new Exception($"Неподходящий размер {width}x{height}. Нужен скин 64x64 (или 64x32).");
        }
    }
}
