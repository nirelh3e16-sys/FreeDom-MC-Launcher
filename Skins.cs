// Надевание скина на профиль: через мод CustomSkinLoader скин видишь только ты.
static class Skins
{
    // Проект CustomSkinLoader на Modrinth
    const string CslProjectId = "idMHQ4n2";

    static readonly byte[] PngSignature = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };

    static string SkinPath(Profile profile)
        => Path.Combine(Paths.InstanceDir(profile.ProfileName), "CustomSkinLoader", "LocalSkin", "skins", profile.Username + ".png");

    // Копирует PNG в папку скинов профиля (заменяя прошлый) и ставит мод, если его ещё нет.
    public static async Task SetAsync(Profile profile, string sourcePath)
    {
        sourcePath = sourcePath.Trim().Trim('"');
        if (!File.Exists(sourcePath)) throw new Exception("Файл не найден.");
        ValidatePng(File.ReadAllBytes(sourcePath));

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
    public static void ValidatePng(byte[] data)
    {
        if (data.Length > 4 * 1024 * 1024) throw new Exception("Файл слишком большой для скина.");
        if (data.Length < 24 || !data.AsSpan(0, 8).SequenceEqual(PngSignature)) throw new Exception("Это не PNG-файл.");

        int width = (data[16] << 24) | (data[17] << 16) | (data[18] << 8) | data[19];
        int height = (data[20] << 24) | (data[21] << 16) | (data[22] << 8) | data[23];

        if (width < 64 || width % 64 != 0 || (height != width && height * 2 != width))
        {
            throw new Exception($"Неподходящий размер {width}x{height}. Нужен скин 64x64 (или 64x32).");
        }
    }

    // classic или slim (тонкие руки). Если PNG не удалось прочитать, считаем классической.
    public static string DetectModel(byte[] data)
    {
        try
        {
            return SkinPreview.IsSlim(PngImage.Decode(data)) ? "slim" : "classic";
        }
        catch
        {
            return "classic";
        }
    }
}
