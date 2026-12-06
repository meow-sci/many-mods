using System.Collections.Concurrent;
using System.Text;
using TerminalKit.Text.Native;

namespace TerminalKit.Text.Fonts;

/// <summary>
/// Finds installed system fonts for codepoints that no bundled font covers (CJK, rare scripts, symbols),
/// without ever blocking the render thread.
/// <para>
/// The render thread calls <see cref="TryGetResult(int, bool, out string?, out int)"/>: a known answer
/// comes straight from a concurrent dictionary (no allocation); an unknown codepoint is queued once and
/// the call returns false. A background thread with its own FreeType context indexes the platform's font
/// folders on first use, then answers queued codepoints in batches (one pass over the faces per batch)
/// and bumps <see cref="ResultVersion"/>, which renderers watch to re-resolve cells that were waiting.
/// </para>
/// <para>
/// Faces are searched in priority order: the platform's curated list (monospace and broad-coverage
/// fonts first, then CJK, symbols and emoji), then every other installed face alphabetically. Curated
/// faces stay open on the worker; the long tail is opened and closed per batch, so memory stays small.
/// </para>
/// </summary>
public sealed unsafe class SystemFontFallback : IDisposable
{
    /// <summary>Key bit asking for a colour face first (emoji presentation).</summary>
    private const int ColorBit = 1 << 30;

    private readonly ConcurrentDictionary<int, Result> _results = new();
    private readonly ConcurrentDictionary<int, byte> _pending = new();
    private readonly ConcurrentQueue<int> _queue = new();
    private readonly AutoResetEvent _wake = new(false);
    private readonly IReadOnlyList<string> _directories;
    private readonly IReadOnlyList<string> _priority;
    private readonly object _startLock = new();
    private Thread? _worker;
    private volatile bool _disposed;
    private int _resultVersion;

    /// <summary>Uses the current platform's font folders and curated priority list.</summary>
    public SystemFontFallback()
        : this(DefaultDirectories(), DefaultPriority())
    {
    }

    /// <summary>Searches <paramref name="directories"/> (recursively); <paramref name="priority"/> lists
    /// file names (without extension, case-insensitive, prefix match) to search first, in order.</summary>
    public SystemFontFallback(IReadOnlyList<string> directories, IReadOnlyList<string> priority)
    {
        _directories = directories;
        _priority = priority;
    }

    /// <summary>Incremented each time new answers land; compare to a saved value to know when to retry.</summary>
    public int ResultVersion => Volatile.Read(ref _resultVersion);

    /// <summary>Number of faces indexed so far (0 until the worker has scanned the font folders).</summary>
    public int IndexedFaceCount { get; private set; }

    /// <summary>
    /// The system face for <paramref name="codepoint"/>: true with <paramref name="path"/> null when no
    /// installed font has it, false while the answer is still being looked up (queued on first call).
    /// </summary>
    public bool TryGetResult(int codepoint, out string? path, out int index) =>
        TryGetResult(codepoint, preferColor: false, out path, out index);

    /// <summary>As <see cref="TryGetResult(int, out string?, out int)"/>, optionally preferring colour faces.</summary>
    public bool TryGetResult(int codepoint, bool preferColor, out string? path, out int index)
    {
        int key = codepoint | (preferColor ? ColorBit : 0);
        if (_results.TryGetValue(key, out var result))
        {
            path = result.Path;
            index = result.Index;
            return true;
        }

        path = null;
        index = 0;
        if (!_disposed && _pending.TryAdd(key, 0))
        {
            _queue.Enqueue(key);
            EnsureWorker();
            _wake.Set();
        }

        return false;
    }

    /// <summary>Blocks until every queued lookup has an answer (tests and tools only).</summary>
    public bool WaitIdle(TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (!_pending.IsEmpty)
        {
            if (DateTime.UtcNow > deadline)
            {
                return false;
            }

            Thread.Sleep(5);
        }

        return true;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _wake.Set();
        // A worker still indexing after the timeout will wait on _wake later: disposing it then would
        // throw on that thread and end the process, so leave it to the finalizer in that case.
        if (_worker == null || _worker.Join(TimeSpan.FromSeconds(2)))
        {
            _wake.Dispose();
        }
    }

    private void EnsureWorker()
    {
        if (_worker != null)
        {
            return;
        }

        lock (_startLock)
        {
            if (_worker != null)
            {
                return;
            }

            _worker = new Thread(Run)
            {
                Name = "TerminalKit system font fallback",
                IsBackground = true,
                Priority = ThreadPriority.BelowNormal,
            };
            _worker.Start();
        }
    }

    private void Run()
    {
        nint ctx = FontStack.fs_ctx_create();
        if (ctx == 0)
        {
            DrainUnanswerable();
            return;
        }

        var candidates = new List<Candidate>();
        try
        {
            Index(ctx, candidates);
            IndexedFaceCount = candidates.Count;

            var batch = new List<int>();
            while (!_disposed)
            {
                batch.Clear();
                while (_queue.TryDequeue(out int key))
                {
                    batch.Add(key);
                }

                if (batch.Count == 0)
                {
                    _wake.WaitOne();
                    continue;
                }

                Answer(ctx, candidates, batch);
            }
        }
        finally
        {
            foreach (var c in candidates)
            {
                if (c.Handle != 0)
                {
                    FontStack.fs_face_close(c.Handle);
                }
            }

            FontStack.fs_ctx_destroy(ctx);
        }
    }

    private void DrainUnanswerable()
    {
        while (_queue.TryDequeue(out int key))
        {
            Publish(key, new Result(null, 0));
        }

        Interlocked.Increment(ref _resultVersion);
    }

    /// <summary>One pass over the faces in priority order, answering every key in the batch.</summary>
    private void Answer(nint ctx, List<Candidate> candidates, List<int> batch)
    {
        int open = batch.Count;
        var answered = new bool[batch.Count];
        var colorFallback = new int[batch.Count]; // first non-colour match for colour requests (+1)

        for (int c = 0; c < candidates.Count && open > 0 && !_disposed; c++)
        {
            var cand = candidates[c];
            nint face = cand.Handle;
            bool transient = false;
            if (face == 0)
            {
                face = OpenFace(ctx, cand.Path, cand.Index);
                if (face == 0)
                {
                    continue;
                }

                transient = true;
            }

            FsFaceInfo info;
            FontStack.fs_face_info_get(face, &info);
            bool isColor = (info.Flags & FsFaceFlags.AnyColor) != 0;

            for (int i = 0; i < batch.Count; i++)
            {
                if (answered[i])
                {
                    continue;
                }

                int key = batch[i];
                int cp = key & ~ColorBit;
                if (FontStack.fs_face_glyph(face, (uint)cp) == 0)
                {
                    continue;
                }

                bool wantColor = (key & ColorBit) != 0;
                if (wantColor && !isColor)
                {
                    if (colorFallback[i] == 0)
                    {
                        colorFallback[i] = c + 1;
                    }

                    continue;
                }

                answered[i] = true;
                open--;
                Publish(key, new Result(cand.Path, cand.Index));
            }

            if (transient)
            {
                FontStack.fs_face_close(face);
            }
        }

        for (int i = 0; i < batch.Count; i++)
        {
            if (answered[i])
            {
                continue;
            }

            int fb = colorFallback[i];
            Publish(batch[i], fb > 0 ? new Result(candidates[fb - 1].Path, candidates[fb - 1].Index) : new Result(null, 0));
        }

        Interlocked.Increment(ref _resultVersion);
    }

    private void Publish(int key, Result result)
    {
        _results[key] = result;
        _pending.TryRemove(key, out _);
    }

    /// <summary>Lists every face in the font folders, curated ones first (kept open), the rest by name.</summary>
    private void Index(nint ctx, List<Candidate> candidates)
    {
        var files = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string dir in _directories)
        {
            if (!Directory.Exists(dir))
            {
                continue;
            }

            try
            {
                foreach (string file in Directory.EnumerateFiles(dir, "*", new EnumerationOptions
                {
                    RecurseSubdirectories = true,
                    IgnoreInaccessible = true,
                    MaxRecursionDepth = 6,
                }))
                {
                    if (IsFontFile(file) && seen.Add(Path.GetFileName(file)) && !IsExcluded(file))
                    {
                        files.Add(file);
                    }
                }
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }

        files.Sort((a, b) =>
        {
            int ra = Rank(a);
            int rb = Rank(b);
            return ra != rb ? ra.CompareTo(rb) : string.Compare(Path.GetFileName(a), Path.GetFileName(b), StringComparison.OrdinalIgnoreCase);
        });

        foreach (string file in files)
        {
            if (_disposed)
            {
                return;
            }

            bool curated = Rank(file) < int.MaxValue;
            int count = FaceCount(ctx, file);
            for (int i = 0; i < count; i++)
            {
                nint handle = curated ? OpenFace(ctx, file, i) : 0;
                if (curated && handle == 0)
                {
                    continue;
                }

                candidates.Add(new Candidate(file, i, handle));
            }
        }
    }

    private int Rank(string file)
    {
        string name = Path.GetFileNameWithoutExtension(file);
        for (int i = 0; i < _priority.Count; i++)
        {
            if (name.StartsWith(_priority[i], StringComparison.OrdinalIgnoreCase))
            {
                return i;
            }
        }

        return int.MaxValue;
    }

    private static bool IsFontFile(string file)
    {
        string ext = Path.GetExtension(file);
        return ext.Equals(".ttf", StringComparison.OrdinalIgnoreCase)
            || ext.Equals(".otf", StringComparison.OrdinalIgnoreCase)
            || ext.Equals(".ttc", StringComparison.OrdinalIgnoreCase)
            || ext.Equals(".otc", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Fonts that claim every codepoint with placeholder glyphs, so must never win.</summary>
    private static bool IsExcluded(string file)
    {
        string name = Path.GetFileNameWithoutExtension(file);
        return name.StartsWith("LastResort", StringComparison.OrdinalIgnoreCase);
    }

    private static int FaceCount(nint ctx, string path)
    {
        byte[] utf8 = Utf8Z(path);
        fixed (byte* p = utf8)
        {
            return Math.Max(0, FontStack.fs_file_face_count(ctx, p));
        }
    }

    private static nint OpenFace(nint ctx, string path, int index)
    {
        byte[] utf8 = Utf8Z(path);
        fixed (byte* p = utf8)
        {
            return FontStack.fs_face_open_file(ctx, p, index);
        }
    }

    private static byte[] Utf8Z(string s)
    {
        byte[] buffer = new byte[Encoding.UTF8.GetByteCount(s) + 1];
        Encoding.UTF8.GetBytes(s, 0, s.Length, buffer, 0);
        return buffer;
    }

    /// <summary>The platform's system and per-user font folders.</summary>
    public static IReadOnlyList<string> DefaultDirectories()
    {
        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (OperatingSystem.IsMacOS())
        {
            return new[]
            {
                "/System/Library/Fonts",
                "/Library/Fonts",
                Path.Combine(home, "Library/Fonts"),
            };
        }

        if (OperatingSystem.IsWindows())
        {
            string windir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            return new[]
            {
                Path.Combine(windir, "Fonts"),
                Path.Combine(local, "Microsoft", "Windows", "Fonts"),
            };
        }

        string? xdg = Environment.GetEnvironmentVariable("XDG_DATA_HOME");
        var dirs = new List<string>
        {
            string.IsNullOrEmpty(xdg) ? Path.Combine(home, ".local/share/fonts") : Path.Combine(xdg, "fonts"),
            Path.Combine(home, ".fonts"),
            "/usr/local/share/fonts",
            "/usr/share/fonts",
        };
        return dirs;
    }

    /// <summary>
    /// File-name prefixes searched first, in order: monospace and broad-coverage fonts, then CJK, then
    /// symbols and emoji. Anything not listed is searched afterwards, alphabetically.
    /// </summary>
    public static IReadOnlyList<string> DefaultPriority()
    {
        if (OperatingSystem.IsMacOS())
        {
            return new[]
            {
                "SFNSMono", "Menlo", "Monaco", "Courier",
                "Apple Symbols", "STIXTwoMath", "Symbol",
                "PingFang", "Hiragino Sans GB", "ヒラギノ角ゴシック", "AppleSDGothicNeo", "STHeiti",
                "Apple Color Emoji", "Arial Unicode", "Geneva", "Helvetica",
            };
        }

        if (OperatingSystem.IsWindows())
        {
            return new[]
            {
                "CascadiaMono", "consola", "cour", "lucon",
                "seguisym", "cambria", "segoeui",
                "msyh", "YuGothR", "meiryo", "malgun", "simsun", "msjh",
                "seguiemj", "arialuni",
            };
        }

        return new[]
        {
            "NotoSansMono", "DejaVuSansMono", "LiberationMono",
            "NotoSansSymbols", "NotoSansSymbols2", "NotoSansMath", "DejaVuSans",
            "NotoSansCJK", "NotoSansMonoCJK", "WenQuanYi", "wqy",
            "NotoColorEmoji", "NotoSans-", "Symbola", "unifont",
        };
    }

    private readonly record struct Result(string? Path, int Index);

    private readonly record struct Candidate(string Path, int Index, nint Handle);
}
