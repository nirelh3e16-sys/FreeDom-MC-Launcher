using System.Text;

// Предпросмотр скина цветными символами: вид спереди и сзади (нужна консоль с 24-битным цветом).
// Каждый символ «▀» несёт два пикселя: верхний цветом текста, нижний цветом фона.
static class SkinPreview
{
    struct Px
    {
        public byte R, G, B;
        public bool On;
    }

    // Тонкие руки (модель Alex): у них последний столбец текстуры руки прозрачный.
    public static bool IsSlim(PngImage image)
    {
        if (image.Height < image.Width) return false; // старый формат 64x32: только классическая модель

        int scale = Math.Max(1, image.Width / 64);
        for (int y = 20 * scale; y < 32 * scale; y++)
        {
            for (int x = 55 * scale; x < 56 * scale; x++)
            {
                if (image.Pixel(x, y).A > 0) return false;
            }
        }
        return true;
    }

    // Строки с цветом (ANSI) для вывода в консоль. Каждая строка 35 символов в ширину.
    public static List<string> Render(PngImage image, bool slim)
    {
        int scale = Math.Max(1, image.Width / 64);
        bool legacy = image.Height * 2 <= image.Width; // 64x32

        var front = Compose(image, slim, legacy, scale, back: false);
        var back = Compose(image, slim, legacy, scale, back: true);

        var lines = new List<string>();
        for (int row = 0; row < 16; row++) lines.Add(Row(front, row) + "    " + Row(back, row));
        return lines;
    }

    static Px[,] Compose(PngImage image, bool slim, bool legacy, int scale, bool back)
    {
        var canvas = new Px[16, 32];
        int armWidth = slim ? 3 : 4;

        // Копирует прямоугольник текстуры на холст; прозрачные пиксели не трогают то, что уже нарисовано.
        void Blit(int dx, int dy, int sx, int sy, int w, int h, bool mirror = false)
        {
            for (int j = 0; j < h; j++)
            {
                for (int i = 0; i < w; i++)
                {
                    int px = (sx + (mirror ? w - 1 - i : i)) * scale + scale / 2;
                    int py = (sy + j) * scale + scale / 2;
                    if (px >= image.Width || py >= image.Height) continue;

                    var (r, g, b, a) = image.Pixel(px, py);
                    if (a < 128) continue;
                    canvas[dx + i, dy + j] = new Px { R = r, G = g, B = b, On = true };
                }
            }
        }

        // основной слой
        Blit(4, 0, back ? 24 : 8, 8, 8, 8);                  // голова
        Blit(4, 8, back ? 32 : 20, 20, 8, 12);               // тело

        // правая рука персонажа: слева на виде спереди, справа на виде сзади
        int rightArmDx = back ? 12 : 4 - armWidth;
        int leftArmDx = back ? 4 - armWidth : 12;
        int rightArmX = back ? 44 + armWidth + 4 : 44;
        Blit(rightArmDx, 8, rightArmX, 20, armWidth, 12);
        if (legacy) Blit(leftArmDx, 8, rightArmX, 20, armWidth, 12, mirror: true);
        else Blit(leftArmDx, 8, back ? 32 + 8 + armWidth : 36, 52, armWidth, 12);

        int rightLegDx = back ? 8 : 4;
        int leftLegDx = back ? 4 : 8;
        int rightLegX = back ? 12 : 4;
        Blit(rightLegDx, 20, rightLegX, 20, 4, 12);
        if (legacy) Blit(leftLegDx, 20, rightLegX, 20, 4, 12, mirror: true);
        else Blit(leftLegDx, 20, back ? 28 : 20, 52, 4, 12);

        // второй слой: шляпа, куртка, рукава, штаны
        Blit(4, 0, back ? 56 : 40, 8, 8, 8);
        if (!legacy)
        {
            Blit(4, 8, back ? 32 : 20, 36, 8, 12);
            Blit(rightArmDx, 8, rightArmX, 36, armWidth, 12);
            Blit(leftArmDx, 8, back ? 48 + 8 + armWidth : 52, 52, armWidth, 12);
            Blit(rightLegDx, 20, rightLegX, 36, 4, 12);
            Blit(leftLegDx, 20, back ? 12 : 4, 52, 4, 12);
        }

        return canvas;
    }

    static string Row(Px[,] canvas, int row)
    {
        const string reset = "\u001b[0m";
        var sb = new StringBuilder();

        for (int x = 0; x < 16; x++)
        {
            var top = canvas[x, row * 2];
            var bottom = canvas[x, row * 2 + 1];

            if (!top.On && !bottom.On) sb.Append(reset).Append(' ');
            else if (top.On && bottom.On)
                sb.Append($"\u001b[38;2;{top.R};{top.G};{top.B}m\u001b[48;2;{bottom.R};{bottom.G};{bottom.B}m▀");
            else if (top.On)
                sb.Append($"{reset}\u001b[38;2;{top.R};{top.G};{top.B}m▀");
            else
                sb.Append($"{reset}\u001b[38;2;{bottom.R};{bottom.G};{bottom.B}m▄");
        }
        return sb.Append(reset).ToString();
    }
}
