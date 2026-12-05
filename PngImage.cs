using System.IO.Compression;
using System.Text;

// Минимальный декодер PNG (без внешних библиотек), нужен для предпросмотра скинов.
// Поддерживает все обычные виды PNG, кроме чересстрочных (Adam7).
class PngImage
{
    public int Width { get; }
    public int Height { get; }
    readonly byte[] _rgba;

    PngImage(int width, int height, byte[] rgba)
    {
        Width = width;
        Height = height;
        _rgba = rgba;
    }

    public (byte R, byte G, byte B, byte A) Pixel(int x, int y)
    {
        int i = (y * Width + x) * 4;
        return (_rgba[i], _rgba[i + 1], _rgba[i + 2], _rgba[i + 3]);
    }

    static readonly byte[] Signature = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };

    static int ReadInt(byte[] data, int pos)
        => (data[pos] << 24) | (data[pos + 1] << 16) | (data[pos + 2] << 8) | data[pos + 3];

    public static PngImage Decode(byte[] data)
    {
        if (data.Length < 33 || !data.AsSpan(0, 8).SequenceEqual(Signature))
        {
            throw new InvalidDataException("Это не PNG-файл.");
        }

        int width = 0, height = 0, bitDepth = 0, colorType = 0, interlace = 0;
        byte[]? palette = null;
        byte[]? transparency = null;
        using var compressed = new MemoryStream();

        int pos = 8;
        while (pos + 8 <= data.Length)
        {
            int length = ReadInt(data, pos);
            string type = Encoding.ASCII.GetString(data, pos + 4, 4);
            int body = pos + 8;
            if (length < 0 || body + length > data.Length) throw new InvalidDataException("PNG повреждён.");

            if (type == "IHDR")
            {
                width = ReadInt(data, body);
                height = ReadInt(data, body + 4);
                bitDepth = data[body + 8];
                colorType = data[body + 9];
                interlace = data[body + 12];
            }
            else if (type == "PLTE") palette = data[body..(body + length)];
            else if (type == "tRNS") transparency = data[body..(body + length)];
            else if (type == "IDAT") compressed.Write(data, body, length);
            else if (type == "IEND") break;

            pos = body + length + 4;
        }

        if (width <= 0 || height <= 0 || width > 16384 || height > 16384) throw new InvalidDataException("Неверный размер PNG.");
        if (interlace != 0) throw new NotSupportedException("PNG с чересстрочной развёрткой не поддерживается.");

        int channels = colorType switch { 0 => 1, 2 => 3, 3 => 1, 4 => 2, 6 => 4, _ => throw new NotSupportedException("Неизвестный тип PNG.") };
        int bitsPerPixel = channels * bitDepth;
        int rowBytes = (width * bitsPerPixel + 7) / 8;

        // распаковка и снятие фильтров строк
        compressed.Position = 0;
        using var zlib = new ZLibStream(compressed, CompressionMode.Decompress);
        using var raw = new MemoryStream();
        zlib.CopyTo(raw);
        byte[] scan = raw.ToArray();
        if (scan.Length < height * (rowBytes + 1)) throw new InvalidDataException("PNG повреждён: не хватает данных.");

        var pixels = new byte[height * rowBytes];
        int step = Math.Max(1, bitsPerPixel / 8);
        for (int y = 0; y < height; y++)
        {
            int filter = scan[y * (rowBytes + 1)];
            int source = y * (rowBytes + 1) + 1;
            int row = y * rowBytes;

            for (int x = 0; x < rowBytes; x++)
            {
                int current = scan[source + x];
                int a = x >= step ? pixels[row + x - step] : 0;
                int b = y > 0 ? pixels[row - rowBytes + x] : 0;
                int c = x >= step && y > 0 ? pixels[row - rowBytes + x - step] : 0;

                int value = filter switch
                {
                    0 => current,
                    1 => current + a,
                    2 => current + b,
                    3 => current + (a + b) / 2,
                    4 => current + Paeth(a, b, c),
                    _ => throw new InvalidDataException("PNG повреждён: неизвестный фильтр.")
                };
                pixels[row + x] = (byte)value;
            }
        }

        // перевод в RGBA
        var rgba = new byte[width * height * 4];
        int mask = (1 << Math.Min(bitDepth, 8)) - 1;
        for (int y = 0; y < height; y++)
        {
            int rowStart = y * rowBytes;
            for (int x = 0; x < width; x++)
            {
                int r, g, b, a = 255;
                switch (colorType)
                {
                    case 6:
                        r = Sample(pixels, rowStart, bitDepth, channels, x, 0);
                        g = Sample(pixels, rowStart, bitDepth, channels, x, 1);
                        b = Sample(pixels, rowStart, bitDepth, channels, x, 2);
                        a = Sample(pixels, rowStart, bitDepth, channels, x, 3);
                        break;
                    case 2:
                        r = Sample(pixels, rowStart, bitDepth, channels, x, 0);
                        g = Sample(pixels, rowStart, bitDepth, channels, x, 1);
                        b = Sample(pixels, rowStart, bitDepth, channels, x, 2);
                        break;
                    case 4:
                        r = g = b = Sample(pixels, rowStart, bitDepth, channels, x, 0);
                        a = Sample(pixels, rowStart, bitDepth, channels, x, 1);
                        break;
                    case 0:
                        r = g = b = Sample(pixels, rowStart, bitDepth, channels, x, 0);
                        if (bitDepth < 8) r = g = b = r * 255 / mask;
                        break;
                    default: // 3, индексированный
                        int index = Sample(pixels, rowStart, bitDepth, channels, x, 0);
                        if (palette == null || index * 3 + 2 >= palette.Length) throw new InvalidDataException("PNG повреждён: нет палитры.");
                        r = palette[index * 3];
                        g = palette[index * 3 + 1];
                        b = palette[index * 3 + 2];
                        if (transparency != null && index < transparency.Length) a = transparency[index];
                        break;
                }

                int i = (y * width + x) * 4;
                rgba[i] = (byte)r;
                rgba[i + 1] = (byte)g;
                rgba[i + 2] = (byte)b;
                rgba[i + 3] = (byte)a;
            }
        }

        return new PngImage(width, height, rgba);
    }

    static int Sample(byte[] pixels, int rowStart, int bitDepth, int channels, int x, int channel)
    {
        if (bitDepth == 8) return pixels[rowStart + x * channels + channel];
        if (bitDepth == 16) return pixels[rowStart + (x * channels + channel) * 2]; // старший байт

        // 1, 2 или 4 бита: значения упакованы в байты (только серый и индексированный)
        int perByte = 8 / bitDepth;
        int index = x * channels + channel;
        int packed = pixels[rowStart + index / perByte];
        int shift = 8 - bitDepth * (index % perByte + 1);
        return (packed >> shift) & ((1 << bitDepth) - 1);
    }

    static int Paeth(int a, int b, int c)
    {
        int p = a + b - c;
        int pa = Math.Abs(p - a), pb = Math.Abs(p - b), pc = Math.Abs(p - c);
        return pa <= pb && pa <= pc ? a : pb <= pc ? b : c;
    }
}
