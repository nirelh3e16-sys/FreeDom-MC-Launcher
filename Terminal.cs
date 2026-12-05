using System.Runtime.InteropServices;

// Что умеет консоль: нужен ли запасной вариант для предпросмотра скина.
static class Terminal
{
    [DllImport("kernel32.dll")] static extern IntPtr GetStdHandle(int handle);
    [DllImport("kernel32.dll")] static extern bool GetConsoleMode(IntPtr handle, out uint mode);
    [DllImport("kernel32.dll")] static extern bool SetConsoleMode(IntPtr handle, uint mode);

    const int StdOutputHandle = -11;
    const uint EnableVirtualTerminalProcessing = 0x0004;

    static readonly Lazy<bool> TrueColor = new(Detect);

    // Поддерживает ли консоль 24-битные (HEX/RGB) цвета.
    public static bool SupportsTrueColor => TrueColor.Value;

    static bool Detect()
    {
        if (Console.IsOutputRedirected) return false;

        string? colorTerm = Environment.GetEnvironmentVariable("COLORTERM");
        bool declared = colorTerm != null &&
            (colorTerm.Contains("truecolor", StringComparison.OrdinalIgnoreCase) ||
             colorTerm.Contains("24bit", StringComparison.OrdinalIgnoreCase));

        if (!OperatingSystem.IsWindows()) return declared;

        // Windows Terminal всегда умеет; классическая консоль умеет с Windows 10 1703 (сборка 15063),
        // если включить обработку управляющих последовательностей.
        bool windowsTerminal = Environment.GetEnvironmentVariable("WT_SESSION") != null;
        bool vtEnabled = EnableVirtualTerminal();
        if (!vtEnabled) return false;

        return declared || windowsTerminal || Environment.OSVersion.Version.Build >= 15063;
    }

    static bool EnableVirtualTerminal()
    {
        try
        {
            IntPtr handle = GetStdHandle(StdOutputHandle);
            if (!GetConsoleMode(handle, out uint mode)) return false;
            return (mode & EnableVirtualTerminalProcessing) != 0 || SetConsoleMode(handle, mode | EnableVirtualTerminalProcessing);
        }
        catch
        {
            return false;
        }
    }
}
