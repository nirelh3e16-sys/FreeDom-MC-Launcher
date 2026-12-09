using System.Text.RegularExpressions;

// Значки проектов Modrinth в виде картинки 8x8 пикселей (4 строки по 8 символов).
static class IconRenderer
{
    public const int Size = 8;

    // Уменьшает картинку до 8x8, усредняя цвета (с учётом прозрачности).
    public static string[] Render(PngImage image)
    {
        var canvas = new Px[Size, Size];
        for (int ty = 0; ty < Size; ty++)
        {
            for (int tx = 0; tx < Size; tx++)
            {
                int x0 = tx * image.Width / Size, x1 = Math.Max(x0 + 1, (tx + 1) * image.Width / Size);
                int y0 = ty * image.Height / Size, y1 = Math.Max(y0 + 1, (ty + 1) * image.Height / Size);

                long alphaSum = 0, r = 0, g = 0, b = 0;
                int count = 0;
                for (int y = y0; y < y1 && y < image.Height; y++)
                {
                    for (int x = x0; x < x1 && x < image.Width; x++)
                    {
                        var (pr, pg, pb, pa) = image.Pixel(x, y);
                        alphaSum += pa;
                        r += pr * pa;
                        g += pg * pa;
                        b += pb * pa;
                        count++;
                    }
                }

                if (count == 0 || alphaSum / count < 128 || alphaSum == 0) continue;
                canvas[tx, ty] = new Px { R = (byte)(r / alphaSum), G = (byte)(g / alphaSum), B = (byte)(b / alphaSum), On = true };
            }
        }
        return Rows(canvas);
    }

    // Запасной вариант: плитка цвета проекта (Modrinth считает его по значку).
    public static string[] Tile(int rgb)
    {
        var canvas = new Px[Size, Size];
        var color = new Px { R = (byte)(rgb >> 16), G = (byte)(rgb >> 8), B = (byte)rgb, On = true };
        for (int y = 1; y < Size - 1; y++)
        {
            for (int x = 1; x < Size - 1; x++) canvas[x, y] = color;
        }
        return Rows(canvas);
    }

    static string[] Rows(Px[,] canvas)
    {
        var rows = new string[Size / 2];
        for (int row = 0; row < rows.Length; row++) rows[row] = HalfBlocks.Row(canvas, row, Size);
        return rows;
    }
}

// Загрузка значков для результатов поиска (экспериментальная функция, выключена по умолчанию).
static class ProjectIcons
{
    // Докачивает значки тех проектов, которых ещё нет в cache. Ошибки не мешают поиску.
    public static async Task LoadAsync(IEnumerable<ModrinthHit> hits, Dictionary<string, string[]?> cache)
    {
        var pending = hits.Where(h => !cache.ContainsKey(h.Id)).ToList();
        using var limit = new SemaphoreSlim(5);

        var tasks = pending.Select(async hit =>
        {
            await limit.WaitAsync();
            try
            {
                var icon = await LoadOneAsync(hit);
                lock (cache) cache[hit.Id] = icon;
            }
            finally
            {
                limit.Release();
            }
        });
        await Task.WhenAll(tasks);
    }

    static async Task<string[]?> LoadOneAsync(ModrinthHit hit)
    {
        foreach (string url in Candidates(hit.IconUrl))
        {
            try
            {
                byte[] data = await Downloader.GetBytesAsync(url);
                return IconRenderer.Render(PngImage.Decode(data));
            }
            catch
            {
                // не PNG или недоступен: пробуем следующий вариант
            }
        }
        return hit.Color is int rgb ? IconRenderer.Tile(rgb) : null;
    }

    // Умеем читать только PNG. CDN часто отдаёт уменьшенный .webp (хэш_96.webp),
    // а исходный файл может лежать рядом как хэш.png.
    static IEnumerable<string> Candidates(string? iconUrl)
    {
        if (string.IsNullOrEmpty(iconUrl)) yield break;

        if (iconUrl.EndsWith(".png", StringComparison.OrdinalIgnoreCase)) yield return iconUrl;

        var match = Regex.Match(iconUrl, @"^(.*/[0-9a-f]{40})(_\d+)?\.(webp|jpe?g|gif|bmp)$", RegexOptions.IgnoreCase);
        if (match.Success) yield return match.Groups[1].Value + ".png";
    }
}
