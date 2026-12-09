using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;

// Системное окно «Открыть файл» вместо ручного ввода пути.
static class FilePicker
{
    // Возвращает путь к файлу или null, если пользователь отменил выбор.
    // Бросает NotSupportedException, если окна выбора файла нет (тогда путь нужно ввести вручную).
    public static string? Pick(string title, params (string Name, string Pattern)[] filters)
    {
        if (OperatingSystem.IsWindows()) return PickWindows(title, filters);
        if (OperatingSystem.IsMacOS()) return RunPicker("osascript", new[] { "-e", MacScript(title) });
        return PickLinux(title, filters);
    }

    // Выбор папки. Вернёт путь или null, если пользователь отменил выбор.
    // Бросает NotSupportedException, если окна выбора папки нет.
    public static string? PickFolder(string title)
    {
        if (OperatingSystem.IsWindows()) return PickFolderWindows(title);
        if (OperatingSystem.IsMacOS())
        {
            return RunPicker("osascript", new[] { "-e", $"POSIX path of (choose folder with prompt \"{title.Replace("\"", "'")}\")" });
        }

        var attempts = new (string Exe, string[] Args)[]
        {
            ("zenity", new[] { "--file-selection", "--directory", "--title=" + title }),
            ("kdialog", new[] { "--title", title, "--getexistingdirectory", Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) })
        };
        foreach (var (exe, args) in attempts)
        {
            try
            {
                return RunPicker(exe, args);
            }
            catch (System.ComponentModel.Win32Exception)
            {
                // такой программы нет, пробуем следующую
            }
        }
        throw new NotSupportedException("Нет программы для выбора папки (zenity или kdialog).");
    }

    // ---------- Windows: выбор папки (shell32 SHBrowseForFolder) ----------

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct BrowseInfo
    {
        public IntPtr hwndOwner;
        public IntPtr pidlRoot;
        public IntPtr pszDisplayName;
        [MarshalAs(UnmanagedType.LPWStr)] public string? lpszTitle;
        public uint ulFlags;
        public IntPtr lpfn;
        public IntPtr lParam;
        public int iImage;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    static extern IntPtr SHBrowseForFolder(ref BrowseInfo info);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    static extern bool SHGetPathFromIDList(IntPtr pidl, IntPtr path);

    const uint BifReturnOnlyFsDirs = 0x0001;
    const uint BifEditBox = 0x0010;
    const uint BifNewDialogStyle = 0x0040;

    [SupportedOSPlatform("windows")]
    static string? PickFolderWindows(string title)
    {
        string? result = null;
        var thread = new Thread(() => result = ShowFolderDialog(title));
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        return result;
    }

    static string? ShowFolderDialog(string title)
    {
        IntPtr nameBuffer = Marshal.AllocHGlobal(260 * 2);
        IntPtr pathBuffer = Marshal.AllocHGlobal(1024 * 2);
        try
        {
            var info = new BrowseInfo
            {
                hwndOwner = GetForegroundWindow(),
                pszDisplayName = nameBuffer,
                lpszTitle = title,
                ulFlags = BifReturnOnlyFsDirs | BifNewDialogStyle | BifEditBox
            };

            IntPtr pidl = SHBrowseForFolder(ref info);
            if (pidl == IntPtr.Zero) return null;

            try
            {
                return SHGetPathFromIDList(pidl, pathBuffer) ? Marshal.PtrToStringUni(pathBuffer) : null;
            }
            finally
            {
                Marshal.FreeCoTaskMem(pidl);
            }
        }
        finally
        {
            Marshal.FreeHGlobal(nameBuffer);
            Marshal.FreeHGlobal(pathBuffer);
        }
    }

    // ---------- Windows: comdlg32 GetOpenFileName ----------

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct OpenFileName
    {
        public int lStructSize;
        public IntPtr hwndOwner;
        public IntPtr hInstance;
        [MarshalAs(UnmanagedType.LPWStr)] public string? lpstrFilter;
        public IntPtr lpstrCustomFilter;
        public int nMaxCustFilter;
        public int nFilterIndex;
        public IntPtr lpstrFile;
        public int nMaxFile;
        public IntPtr lpstrFileTitle;
        public int nMaxFileTitle;
        [MarshalAs(UnmanagedType.LPWStr)] public string? lpstrInitialDir;
        [MarshalAs(UnmanagedType.LPWStr)] public string? lpstrTitle;
        public int Flags;
        public short nFileOffset;
        public short nFileExtension;
        [MarshalAs(UnmanagedType.LPWStr)] public string? lpstrDefExt;
        public IntPtr lCustData;
        public IntPtr lpfnHook;
        [MarshalAs(UnmanagedType.LPWStr)] public string? lpTemplateName;
        public IntPtr pvReserved;
        public int dwReserved;
        public int FlagsEx;
    }

    [DllImport("comdlg32.dll", CharSet = CharSet.Unicode, EntryPoint = "GetOpenFileNameW")]
    static extern bool GetOpenFileName(ref OpenFileName ofn);

    [DllImport("user32.dll")]
    static extern IntPtr GetForegroundWindow();

    const int OfnHideReadOnly = 0x00000004;
    const int OfnNoChangeDir = 0x00000008;   // не менять текущую папку лаунчера
    const int OfnPathMustExist = 0x00000800;
    const int OfnFileMustExist = 0x00001000;
    const int OfnExplorer = 0x00080000;

    [SupportedOSPlatform("windows")]
    static string? PickWindows(string title, (string Name, string Pattern)[] filters)
    {
        // Окно выбора файла надёжнее всего работает в STA-потоке
        string? result = null;
        var thread = new Thread(() => result = ShowWindowsDialog(title, filters));
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        return result;
    }

    static string? ShowWindowsDialog(string title, (string Name, string Pattern)[] filters)
    {
        const int bufferChars = 4096;

        // Фильтр в формате «Название\0*.ext\0Название2\0*.*\0» (в конце двойной ноль добавит маршалер)
        var filter = new StringBuilder();
        foreach (var f in filters) filter.Append(f.Name).Append('\0').Append(f.Pattern).Append('\0');
        filter.Append(Lang.T("Все файлы")).Append('\0').Append("*.*").Append('\0');

        IntPtr buffer = Marshal.AllocHGlobal(bufferChars * 2);
        try
        {
            Marshal.WriteInt16(buffer, 0, 0);

            var ofn = new OpenFileName
            {
                lStructSize = Marshal.SizeOf<OpenFileName>(),
                hwndOwner = GetForegroundWindow(),
                lpstrFilter = filter.ToString(),
                nFilterIndex = 1,
                lpstrFile = buffer,
                nMaxFile = bufferChars,
                lpstrTitle = title,
                Flags = OfnExplorer | OfnFileMustExist | OfnPathMustExist | OfnNoChangeDir | OfnHideReadOnly
            };

            return GetOpenFileName(ref ofn) ? Marshal.PtrToStringUni(buffer) : null;
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    // ---------- Linux и macOS: внешние программы ----------

    static string? PickLinux(string title, (string Name, string Pattern)[] filters)
    {
        (string Name, string Pattern) first = filters.Length > 0 ? filters[0] : ("Все файлы", "*");
        string spaced = first.Pattern.Replace(';', ' ');

        var attempts = new (string Exe, string[] Args)[]
        {
            ("zenity", new[] { "--file-selection", "--title=" + title, "--file-filter=" + first.Name + " | " + spaced }),
            ("kdialog", new[] { "--title", title, "--getopenfilename", Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), spaced + "|" + first.Name })
        };

        foreach (var (exe, args) in attempts)
        {
            try
            {
                return RunPicker(exe, args);
            }
            catch (System.ComponentModel.Win32Exception)
            {
                // такой программы нет, пробуем следующую
            }
        }
        throw new NotSupportedException("Нет программы для выбора файла (zenity или kdialog).");
    }

    static string MacScript(string title)
        => $"POSIX path of (choose file with prompt \"{title.Replace("\"", "'")}\")";

    static string? RunPicker(string exe, string[] args)
    {
        var psi = new ProcessStartInfo(exe) { RedirectStandardOutput = true, UseShellExecute = false };
        foreach (string arg in args) psi.ArgumentList.Add(arg);

        try
        {
            using var process = Process.Start(psi)!;
            string output = process.StandardOutput.ReadToEnd().Trim();
            process.WaitForExit();
            return process.ExitCode == 0 && output != "" ? output : null;
        }
        catch (System.ComponentModel.Win32Exception) when (OperatingSystem.IsMacOS())
        {
            throw new NotSupportedException("Нет программы osascript.");
        }
    }
}
