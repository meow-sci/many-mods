using System.Runtime.InteropServices;

namespace purrTTY.Core.Terminal.Process;

/// <summary>
///     Native Windows ConPTY API declarations and types.
///     P/Invoke declarations for ConPTY, process creation, and handle management.
/// </summary>
internal static class ConPtyNative
{
    internal const uint EXTENDED_STARTUPINFO_PRESENT = 0x00080000;
    internal const uint CREATE_UNICODE_ENVIRONMENT = 0x00000400;
    internal const int STARTF_USESTDHANDLES = 0x00000100;
    internal static readonly IntPtr PROC_THREAD_ATTRIBUTE_PSEUDOCONSOLE = 0x00020016;

    /// <summary>The bundled ConPTY (Microsoft.Windows.Console.ConPTY): conpty.dll, which starts OpenConsole.exe from its own folder.</summary>
    internal const string BundledConPtyDll = "conpty.dll";
    internal const string BundledConsoleHost = "OpenConsole.exe";

    /// <summary>Set to <c>inbox</c> to use the system's ConPTY (kernel32 + conhost.exe) even when the bundled one is present.</summary>
    internal const string ConPtyOverrideVariable = "PURRTTY_CONPTY";

    private static readonly Lazy<PseudoConsoleApi> s_api = new(LoadApi, LazyThreadSafetyMode.ExecutionAndPublication);

    /// <summary>
    ///     Which ConPTY creates the pseudoconsoles, for logs: the bundled conpty.dll (with its path) or the system's.
    /// </summary>
    internal static string Backend => s_api.Value.Description;

    /// <summary>
    ///     Creates a pseudoconsole with the bundled ConPTY when the mod ships it, otherwise with the system's.
    /// </summary>
    /// <remarks>
    ///     The system's console host (conhost.exe in Windows 11 24H2 and earlier) runs every byte the shell writes
    ///     through its own VT parser and re-renders the screen: it answers DA1 itself (without sixel), drops APC
    ///     sequences (kitty graphics, and the kitty query a=q) and DCS sequences (sixel), so programs such as
    ///     kittybrowser find no graphics and draw nothing. The ConPTY that Windows Terminal ships (1.22 and later,
    ///     also published as the Microsoft.Windows.Console.ConPTY package) passes those sequences and the queries
    ///     through to the terminal unchanged.
    /// </remarks>
    internal static int CreatePseudoConsole(COORD size, IntPtr hInput, IntPtr hOutput, uint dwFlags, out IntPtr phPC)
        => s_api.Value.Create(size, hInput, hOutput, dwFlags, out phPC);

    internal static int ResizePseudoConsole(IntPtr hPC, COORD size) => s_api.Value.Resize(hPC, size);

    /// <summary>Closes a pseudoconsole; it must come from the same ConPTY as <see cref="CreatePseudoConsole"/>, which a process-wide choice guarantees.</summary>
    internal static void ClosePseudoConsole(IntPtr hPC) => s_api.Value.Close(hPC);

    [DllImport("kernel32.dll", EntryPoint = "CreatePseudoConsole", SetLastError = true)]
    private static extern int InboxCreatePseudoConsole(COORD size, IntPtr hInput, IntPtr hOutput, uint dwFlags,
        out IntPtr phPC);

    [DllImport("kernel32.dll", EntryPoint = "ResizePseudoConsole", SetLastError = true)]
    private static extern int InboxResizePseudoConsole(IntPtr hPC, COORD size);

    [DllImport("kernel32.dll", EntryPoint = "ClosePseudoConsole", SetLastError = true)]
    private static extern void InboxClosePseudoConsole(IntPtr hPC);

    private static PseudoConsoleApi LoadApi()
    {
        var inbox = new PseudoConsoleApi(
            "the system's ConPTY (kernel32, conhost.exe)",
            InboxCreatePseudoConsole,
            InboxResizePseudoConsole,
            InboxClosePseudoConsole);

        if (string.Equals(Environment.GetEnvironmentVariable(ConPtyOverrideVariable), "inbox", StringComparison.OrdinalIgnoreCase))
        {
            return inbox with { Description = inbox.Description + $", chosen by {ConPtyOverrideVariable}=inbox" };
        }

        string? folder = Path.GetDirectoryName(typeof(ConPtyNative).Assembly.Location);
        if (string.IsNullOrEmpty(folder))
        {
            return inbox;
        }

        string dll = Path.Combine(folder, BundledConPtyDll);
        if (!File.Exists(dll) || !File.Exists(Path.Combine(folder, BundledConsoleHost)))
        {
            return inbox with { Description = inbox.Description + $"; no {BundledConPtyDll} and {BundledConsoleHost} in {folder}" };
        }

        try
        {
            return LoadBundled(dll);
        }
        catch (Exception ex) when (ex is DllNotFoundException or BadImageFormatException or EntryPointNotFoundException)
        {
            return inbox with { Description = inbox.Description + $"; {dll} could not be loaded: {ex.Message}" };
        }
    }

    private static unsafe PseudoConsoleApi LoadBundled(string dll)
    {
        // Loaded by full path, so conpty.dll looks for OpenConsole.exe in its own folder (the mod's).
        IntPtr library = NativeLibrary.Load(dll);
        var create = (delegate* unmanaged[Stdcall]<COORD, IntPtr, IntPtr, uint, IntPtr*, int>)NativeLibrary.GetExport(library, "ConptyCreatePseudoConsole");
        var resize = (delegate* unmanaged[Stdcall]<IntPtr, COORD, int>)NativeLibrary.GetExport(library, "ConptyResizePseudoConsole");
        var close = (delegate* unmanaged[Stdcall]<IntPtr, void>)NativeLibrary.GetExport(library, "ConptyClosePseudoConsole");

        return new PseudoConsoleApi(
            $"the bundled ConPTY ({dll})",
            (COORD size, IntPtr hInput, IntPtr hOutput, uint flags, out IntPtr handle) =>
            {
                IntPtr created;
                int result = create(size, hInput, hOutput, flags, &created);
                handle = created;
                return result;
            },
            (handle, size) => resize(handle, size),
            handle => close(handle));
    }

    private delegate int CreateFunction(COORD size, IntPtr hInput, IntPtr hOutput, uint dwFlags, out IntPtr phPC);

    private sealed record PseudoConsoleApi(
        string Description,
        CreateFunction Create,
        Func<IntPtr, COORD, int> Resize,
        Action<IntPtr> Close);

    [DllImport("kernel32.dll", SetLastError = true)]
    internal static extern bool CreatePipe(out IntPtr hReadPipe, out IntPtr hWritePipe, IntPtr lpPipeAttributes,
        uint nSize);

    [DllImport("kernel32.dll", SetLastError = true)]
    internal static extern bool CloseHandle(IntPtr hObject);

    [DllImport("kernel32.dll", SetLastError = true)]
    internal static extern bool GetExitCodeProcess(IntPtr hProcess, out uint lpExitCode);

    [DllImport("kernel32.dll", SetLastError = true)]
    internal static extern bool InitializeProcThreadAttributeList(IntPtr lpAttributeList, int dwAttributeCount,
        int dwFlags, ref IntPtr lpSize);

    [DllImport("kernel32.dll", SetLastError = true)]
    internal static extern bool UpdateProcThreadAttribute(IntPtr lpAttributeList, uint dwFlags, IntPtr Attribute,
        IntPtr lpValue, IntPtr cbSize, IntPtr lpPreviousValue, IntPtr lpReturnSize);

    [DllImport("kernel32.dll", SetLastError = true)]
    internal static extern bool DeleteProcThreadAttributeList(IntPtr lpAttributeList);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    internal static extern bool CreateProcessW(
        string? lpApplicationName,
        string lpCommandLine,
        IntPtr lpProcessAttributes,
        IntPtr lpThreadAttributes,
        bool bInheritHandles,
        uint dwCreationFlags,
        IntPtr lpEnvironment,
        string? lpCurrentDirectory,
        ref STARTUPINFOEX lpStartupInfo,
        out PROCESS_INFORMATION lpProcessInformation);

    [DllImport("kernel32.dll", SetLastError = true)]
    internal static extern bool ReadFile(IntPtr hFile, byte[] lpBuffer, uint nNumberOfBytesToRead,
        out uint lpNumberOfBytesRead, IntPtr lpOverlapped);

    [DllImport("kernel32.dll", SetLastError = true)]
    internal static extern bool WriteFile(IntPtr hFile, byte[] lpBuffer, uint nNumberOfBytesToWrite,
        out uint lpNumberOfBytesWritten, IntPtr lpOverlapped);

    [StructLayout(LayoutKind.Sequential)]
    internal struct COORD
    {
        public short X;
        public short Y;

        public COORD(short x, short y)
        {
            X = x;
            Y = y;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct STARTUPINFOEX
    {
        public STARTUPINFO StartupInfo;
        public IntPtr lpAttributeList;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    internal struct STARTUPINFO
    {
        public int cb;
        public string lpReserved;
        public string lpDesktop;
        public string lpTitle;
        public int dwX;
        public int dwY;
        public int dwXSize;
        public int dwYSize;
        public int dwXCountChars;
        public int dwYCountChars;
        public int dwFillAttribute;
        public int dwFlags;
        public short wShowWindow;
        public short cbReserved2;
        public IntPtr lpReserved2;
        public IntPtr hStdInput;
        public IntPtr hStdOutput;
        public IntPtr hStdError;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct PROCESS_INFORMATION
    {
        public IntPtr hProcess;
        public IntPtr hThread;
        public int dwProcessId;
        public int dwThreadId;
    }
}
