using System.Security.Cryptography;
using System.Text.Encodings.Web;
using System.Text.Json;

// Карточка скина в гардеробе (хранится в Skins\skins.json).
class SkinCard
{
    public string Id { get; set; } = "";             // имя файла без .png
    public string Name { get; set; } = "";
    public string Source { get; set; } = "Файл";     // «Каталог» (найден по нику) или «Файл» (загружен PNG)
    public string Model { get; set; } = "classic";   // classic или slim
    public string Origin { get; set; } = "";         // ник игрока или имя исходного файла
    public string Uuid { get; set; } = "";           // только для скинов из каталога
    public string Hash { get; set; } = "";
    public DateTimeOffset Added { get; set; } = DateTimeOffset.Now;
}

// Гардероб: все скины лежат в корневой папке, в папке Skins.
static class Wardrobe
{
    public const string SourceCatalog = "Каталог";
    public const string SourceFile = "Файл";

    static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    static string IndexPath => Path.Combine(Paths.SkinsDir, "skins.json");

    public static string FilePath(SkinCard card) => Path.Combine(Paths.SkinsDir, card.Id + ".png");

    static string HashOf(byte[] data) => Convert.ToHexString(SHA1.HashData(data)).ToLowerInvariant();

    static void Save(List<SkinCard> cards)
    {
        Directory.CreateDirectory(Paths.SkinsDir);
        File.WriteAllText(IndexPath, JsonSerializer.Serialize(cards, Options));
    }

    // Все скины. Карточки без файла пропускаются; PNG, которые просто положили в папку, получают карточку сами.
    public static List<SkinCard> Load()
    {
        var cards = new List<SkinCard>();
        try
        {
            if (File.Exists(IndexPath))
            {
                cards = JsonSerializer.Deserialize<List<SkinCard>>(File.ReadAllText(IndexPath), Options) ?? new List<SkinCard>();
            }
        }
        catch (JsonException)
        {
            cards = new List<SkinCard>();
        }

        bool changed = cards.RemoveAll(c => !File.Exists(FilePath(c))) > 0;

        if (Directory.Exists(Paths.SkinsDir))
        {
            foreach (string file in Directory.GetFiles(Paths.SkinsDir, "*.png"))
            {
                string id = Path.GetFileNameWithoutExtension(file);
                if (cards.Any(c => c.Id == id)) continue;

                byte[] data = File.ReadAllBytes(file);
                cards.Add(new SkinCard
                {
                    Id = id,
                    Name = id,
                    Source = SourceFile,
                    Model = Skins.DetectModel(data),
                    Origin = Path.GetFileName(file),
                    Hash = HashOf(data)
                });
                changed = true;
            }
        }

        if (changed) Save(cards);
        return cards.OrderByDescending(c => c.Added).ToList();
    }

    public static SkinCard? Find(string id) => Load().FirstOrDefault(c => c.Id == id);

    // Добавляет скин в гардероб. Такой же PNG второй раз не добавляется; скин из каталога того же игрока обновляется.
    public static SkinCard Add(byte[] png, string name, string source, string model, string origin, string uuid)
    {
        var cards = Load();
        string hash = HashOf(png);

        var same = cards.FirstOrDefault(c => c.Hash == hash);
        if (same != null) return same;

        Directory.CreateDirectory(Paths.SkinsDir);

        var sameAccount = source == SourceCatalog && uuid != ""
            ? cards.FirstOrDefault(c => c.Source == SourceCatalog && c.Uuid == uuid)
            : null;
        if (sameAccount != null)
        {
            File.WriteAllBytes(FilePath(sameAccount), png);
            sameAccount.Name = name;
            sameAccount.Model = model;
            sameAccount.Hash = hash;
            sameAccount.Added = DateTimeOffset.Now;
            Save(cards);
            return sameAccount;
        }

        var card = new SkinCard
        {
            Id = Guid.NewGuid().ToString("N")[..8],
            Name = name,
            Source = source,
            Model = model,
            Origin = origin,
            Uuid = uuid,
            Hash = hash
        };
        File.WriteAllBytes(FilePath(card), png);
        cards.Add(card);
        Save(cards);
        return card;
    }

    public static void Delete(SkinCard card)
    {
        var cards = Load();
        cards.RemoveAll(c => c.Id == card.Id);
        try
        {
            if (File.Exists(FilePath(card))) File.Delete(FilePath(card));
        }
        catch
        {
            // файл мог быть занят: карточка всё равно убрана
        }
        Save(cards);
    }
}
