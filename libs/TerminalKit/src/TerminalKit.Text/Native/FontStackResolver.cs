using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace TerminalKit.Text.Native;

/// <summary>
/// Resolves the native <c>fontstack</c> library (natives/fontstack) beside this assembly. KSA loads
/// mods into their own <see cref="System.Runtime.Loader.AssemblyLoadContext"/>, whose default probing
/// does not reliably look in the mod folder, so the resolver is registered from a module initializer.
/// The mod ships all three platform builds flat beside the DLLs; they never collide by name.
/// </summary>
internal static class FontStackResolver
{
    private static int s_registered;

#pragma warning disable CA2255 // A library must register its native resolver before its first P/Invoke.
    [ModuleInitializer]
#pragma warning restore CA2255
    internal static void Register()
    {
        if (Interlocked.Exchange(ref s_registered, 1) != 0)
        {
            return;
        }

        NativeLibrary.SetDllImportResolver(typeof(FontStackResolver).Assembly, Resolve);
    }

    internal static string PlatformFileName()
    {
        if (OperatingSystem.IsWindows())
        {
            return "fontstack.dll";
        }

        return OperatingSystem.IsMacOS() ? "libfontstack.dylib" : "libfontstack.so";
    }

    private static nint Resolve(string libraryName, Assembly assembly, DllImportSearchPath? searchPath)
    {
        if (!string.Equals(libraryName, FontStack.Library, StringComparison.Ordinal))
        {
            return nint.Zero;
        }

        string? dir = Path.GetDirectoryName(assembly.Location);
        if (!string.IsNullOrEmpty(dir))
        {
            string candidate = Path.Combine(dir, PlatformFileName());
            if (File.Exists(candidate) && NativeLibrary.TryLoad(candidate, out nint handle))
            {
                return handle;
            }
        }

        return NativeLibrary.TryLoad(libraryName, assembly, searchPath, out nint fallback) ? fallback : nint.Zero;
    }
}
