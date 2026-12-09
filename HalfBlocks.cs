using System.Text;

// Пиксель для рисования цветными символами.
struct Px
{
    public byte R, G, B;
    public bool On;
}

// Рисование картинок цветными полублоками: один символ «▀» несёт два пикселя
// (верхний цветом текста, нижний цветом фона). Нужна консоль с 24-битным цветом.
static class HalfBlocks
{
    // Одна текстовая строка из пикселей строк row*2 и row*2+1.
    public static string Row(Px[,] canvas, int row, int width)
    {
        const string reset = "\u001b[0m";
        var sb = new StringBuilder();

        for (int x = 0; x < width; x++)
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
