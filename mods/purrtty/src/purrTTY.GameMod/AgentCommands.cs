using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Globalization;
using Brutal.ImGuiApi;
using Brutal.Numerics;
using purrTTY.Display.Diagnostics;
using purrTTY.Display.Ghostty;
using purrTTY.Display.Rendering;
using purrTTY.Core.Terminal;
using purrTTY.GameMod.InWorld;
using purrTTY.GameMod.InWorld.Settings;
using PurrTTY.Terminal.Sessions;
using TerminalKit.Brutal;
using TerminalKit.Model;
using TerminalKit.Text.Fonts;

namespace purrTTY.GameMod;

// [AgentCommand] is the harness's source-shared attribute (harness/sdk/AgentHooks.props): the mod references no
// harness. A harness that is present finds these by the attribute's name and calls them on the main thread (the
// thread that owns every terminal surface), passing the call's parameters as JSON text. Without a harness they are
// never called. Scenarios using them: tests/game/scenarios/ (docs/game-tests.md).

/// <summary>What an in-game test can ask of purrTTY: open terminals, type into them and read their screens.</summary>
internal static class AgentCommands
{
    [AgentCommand(
        "purrtty.state",
        Summary = "Whether purrTTY is running and visible, and every terminal window with its tabs: title, shell, whether the shell process runs, and which tab is active.")]
    internal static string State()
    {
        var controller = TerminalMenus.MenuController;
        var windows = new JsonArray();
        if (controller != null)
        {
            foreach (var window in controller.Windows)
            {
                windows.Add(Describe(window));
            }
        }

        var shells = ShellMenuCache.Current;
        return new JsonObject
        {
            ["ready"] = controller != null,
            ["visible"] = controller?.IsVisible ?? false,
            ["focused"] = controller?.FocusTarget?.Id,
            ["shellsDetected"] = shells != null,
            ["windowCount"] = windows.Count,
            ["windows"] = windows,
        }.ToJsonString();
    }

    [AgentCommand(
        "purrtty.open",
        Summary = "Opens a new terminal window running a shell, as the menu's New Window does, and shows the terminal. The session starts in the background: read purrtty.state or purrtty.screen a moment later.",
        Params = [
            "shell:string - 'default' (the operating system's shell, as Default Shell in the menu) or 'game' (the Game Console shell); default 'default'",
            "fill:number - optional fraction (0.2 to 1) of the game window's work area the new terminal window covers, centered; without it the window opens at its remembered or default size"])]
    internal static string Open(string parameters)
    {
        var controller = Controller();
        var shell = ReadString(parameters, "shell") ?? "default";
        var options = shell switch
        {
            "default" => ProcessLaunchOptions.CreateDefault(),
            "game" => controller.Configuration.CreateGameShellLaunchOptions(),
            _ => throw new ArgumentException($"shell must be 'default' or 'game', not '{shell}'"),
        };

        var window = controller.OpenWindow(options);
        if (ReadNumber(parameters, "fill") is { } fill)
        {
            // Scenarios measure click points as fractions of the grid, so they need the window at a known share
            // of the game window whatever the display size (a 4K screen at 1920x1080 dwarfs the 880x520 default).
            var viewport = ImGui.GetMainViewport();
            var fraction = (float)Math.Clamp(fill, 0.2, 1);
            var size = new float2(viewport.WorkSize.X * fraction, viewport.WorkSize.Y * fraction);
            var position = new float2(
                viewport.WorkPos.X + (viewport.WorkSize.X - size.X) / 2,
                viewport.WorkPos.Y + (viewport.WorkSize.Y - size.Y) / 2);
            window.RequestPlacement(position, size);
        }

        controller.IsVisible = true;
        return new JsonObject { ["window"] = window.Id, ["shell"] = shell }.ToJsonString();
    }

    [AgentCommand(
        "purrtty.send",
        Summary = "Sends text to a terminal's active tab as typed input (to the shell, not to the screen). '\\n' in the JSON string ends a line; it is sent as Enter (CR).",
        Params =
        [
            "text:string! - what to type",
            "window:number - the window's id (purrtty.state); default the focused window, else the newest",
        ])]
    internal static string Send(string parameters)
    {
        var text = ReadString(parameters, "text") ?? throw new ArgumentException("text is required");
        var session = ActiveSession(parameters, out var window);
        session.SendInput(Encoding.UTF8.GetBytes(text.Replace("\r\n", "\r").Replace('\n', '\r')));
        return new JsonObject { ["window"] = window.Id, ["bytes"] = Encoding.UTF8.GetByteCount(text) }.ToJsonString();
    }

    [AgentCommand(
        "purrtty.screen",
        Summary = "The text of a terminal's active tab (screen and scrollback, read through libghostty-vt's formatter), and whether it contains a given string. Clears any selection in that tab.",
        Params =
        [
            "window:number - the window's id (purrtty.state); default the focused window, else the newest",
            "contains:string - reported as 'found'",
            "lines:number - how many trailing non-empty lines to return; default 20",
        ])]
    internal static string Screen(string parameters)
    {
        var session = ActiveSession(parameters, out var window);
        var surface = session.Surface;
        surface.SelectAll();
        var text = surface.GetSelectionText() ?? string.Empty;
        surface.ClearSelection();

        var lines = text.Split('\n').Select(l => l.TrimEnd('\r', ' ')).Where(l => l.Length > 0).ToArray();
        var keep = (int)(ReadNumber(parameters, "lines") ?? 20);
        var tail = new JsonArray(lines.Skip(Math.Max(0, lines.Length - keep)).Select(l => (JsonNode?)JsonValue.Create(l)).ToArray());

        var result = new JsonObject
        {
            ["window"] = window.Id,
            ["title"] = session.Title,
            ["running"] = session.ProcessManager.IsRunning,
            ["chars"] = text.Length,
            ["lines"] = tail,
        };
        if (ReadString(parameters, "contains") is { } needle)
        {
            result["contains"] = needle;
            result["found"] = text.Contains(needle, StringComparison.Ordinal);
        }

        return result.ToJsonString();
    }

    private static Dictionary<string, long>? s_renderMark;

    [AgentCommand(
        "purrtty.render",
        Summary = "The text renderer's state: font engine and native library, hb-gpu, glyph atlas and store sizes, GPU bytes, kitty image textures (count, bytes, uploads, evictions, staging and pooled memory, budget), the device's memory use (VMA, device-local heaps, whole game), the process's memory (working set, GC heap), and the ImGui bridge's error and missing-context counts (both must stay 0 while terminals draw).",
        Params =
        [
            "collect:boolean - run a full garbage collection first, so the memory figures compare across calls",
            "mark:boolean - remember this call's memory figures; later calls report their growth since then in 'sinceMark'",
        ])]
    internal static string Render(string parameters)
    {
        if (Read(parameters, "collect") is { ValueKind: JsonValueKind.True })
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
        }

        var engine = TerminalText.Engine;
        var gpu = TerminalGpu.Renderer;
        var result = new JsonObject
        {
            ["engine"] = engine != null,
            ["native"] = engine != null ? FontLibrary.NativeVersion : null,
            ["families"] = engine != null ? new JsonArray(engine.Library.FamilyNames.Select(n => (JsonNode?)JsonValue.Create(n)).ToArray()) : null,
            ["gpu"] = gpu != null,
            ["hbGpu"] = gpu?.HbGpuAvailable ?? false,
            ["gpuBytes"] = gpu?.Resources.GpuBytes ?? 0,
            ["pendingReleases"] = gpu?.PendingReleases ?? 0,
            ["bridgeErrors"] = ImGuiGridBridge.ErrorCount,
            ["bridgeLastError"] = ImGuiGridBridge.LastError?.ToString(),
            ["bridgeMissingContext"] = ImGuiGridBridge.MissingContextCount,
            ["workingSetBytes"] = Environment.WorkingSet,
            ["gcHeapBytes"] = GC.GetTotalMemory(false),
            ["gcCommittedBytes"] = GC.GetGCMemoryInfo().TotalCommittedBytes,
        };
        if (gpu != null)
        {
            gpu.GetDeviceMemory(out long deviceUsage, out long deviceBudget);
            result["imageCount"] = gpu.ImageCount;
            result["imageBytes"] = gpu.ImageBytes;
            result["imageUploads"] = gpu.ImageUploads;
            result["imageEvictions"] = gpu.ImageEvictions;
            result["imageStagingBytes"] = gpu.ImageStagingBytes;
            result["imagePoolBytes"] = gpu.ImagePoolBytes;
            result["imageBudgetBytes"] = gpu.ImageOptions.BudgetBytes;
            result["deviceMemoryBytes"] = deviceUsage;
            result["deviceBudgetBytes"] = deviceBudget;
        }

        // Growth since a marked call, so a scenario can bound it ("RAM and VRAM stay flat") with a plain max.
        string[] tracked = ["workingSetBytes", "gcHeapBytes", "gcCommittedBytes", "deviceMemoryBytes", "imageBytes", "imageStagingBytes", "imagePoolBytes"];
        if (s_renderMark != null)
        {
            var since = new JsonObject();
            foreach (var key in tracked)
            {
                if (result[key] is JsonValue now && s_renderMark.TryGetValue(key, out long then))
                {
                    since[key] = now.GetValue<long>() - then;
                }
            }

            result["sinceMark"] = since;
        }

        if (Read(parameters, "mark") is { ValueKind: JsonValueKind.True })
        {
            s_renderMark = [];
            foreach (var key in tracked)
            {
                if (result[key] is JsonValue v)
                {
                    s_renderMark[key] = v.GetValue<long>();
                }
            }
        }
        if (engine != null)
        {
            result["maskAtlas"] = $"{engine.MaskAtlas.Width}x{engine.MaskAtlas.Height} gen {engine.MaskAtlas.Generation}";
            result["colorAtlas"] = $"{engine.ColorAtlas.Width}x{engine.ColorAtlas.Height} gen {engine.ColorAtlas.Generation}";
            result["glyphStoreTexels"] = engine.GpuStore.CountTexels;
            result["worldGlyphs"] = engine.WorldGlyphs.Count;
        }

        return result.ToJsonString();
    }

    [AgentCommand(
        "purrtty.profiler",
        Summary = "purrTTY's rows in the game's own profiler (View > Profiler): whether they are registered, whether the main thread and the GPU are being recorded (only while that window is open), and for every row what the profiler holds, in ms: the last complete frame, the average over the frames it keeps (about 300) and that average for the whole frame of the same source. Open the window with reflect.call KSA.ProfilerUi ToggleWindow.")]
    internal static string Profiler()
    {
        KSA.CpuProfiler cpu = KSA.Profiler.MainThread;
        KSA.GpuProfiler gpu = KSA.Profiler.Gpu;
        var cpuRows = new JsonObject();
        foreach (CpuRow row in Enum.GetValues<CpuRow>())
        {
            cpuRows[Camel(row.ToString())] = ProfilerRow(cpu, GameProfiler.NameOf(row), GameProfiler.TagOf(row));
        }

        var gpuRows = new JsonObject();
        foreach (GpuRow row in Enum.GetValues<GpuRow>())
        {
            gpuRows[Camel(row.ToString())] = ProfilerRow(gpu, GameProfiler.NameOf(row), GameProfiler.TagOf(row));
        }

        return new JsonObject
        {
            ["registered"] = GameProfiler.Registered,
            ["error"] = GameProfiler.Error,
            ["recordingMainThread"] = cpu.IsActive,
            ["recordingGpu"] = gpu.IsActive && gpu.IsSupported,
            ["cpu"] = cpuRows,
            ["gpu"] = gpuRows,
        }.ToJsonString();

        static string Camel(string name) => char.ToLowerInvariant(name[0]) + name[1..];
    }

    private static JsonObject ProfilerRow(KSA.IProfilerSource source, string name, KSA.ProfilerTag? tag)
    {
        var (last, average, frameAverage, frames) = GameProfiler.Read(source, tag);
        return new JsonObject
        {
            ["name"] = name,
            ["last"] = Math.Round(last, 4),
            ["average"] = Math.Round(average, 4),
            ["frameAverage"] = Math.Round(frameAverage, 3),
            ["frames"] = frames,
        };
    }

    [AgentCommand(
        "purrtty.column",
        Summary = "Finds a column header (e.g. 'MEM%') on a terminal's screen and reads the numbers under it, as a table app like htop draws them: the header's cell, where to point to click it (window units, for ui.pointer), the values, and whether they are sorted largest first.",
        Params =
        [
            "header:string! - the header text to find (the first row that contains it)",
            "window:number - the window's id (purrtty.state); default the focused window, else the newest",
        ])]
    internal static string Column(string parameters)
    {
        var header = ReadString(parameters, "header") ?? throw new ArgumentException("header is required");
        var session = ActiveSession(parameters, out var window);
        var frame = session.Surface.BuildFrame();
        int headerRow = -1;
        int headerCol = -1;
        var lines = new string[frame.Rows];
        for (int r = 0; r < frame.Rows; r++)
        {
            lines[r] = RowText(frame, r);
            if (headerRow < 0 && lines[r].IndexOf(header, StringComparison.Ordinal) is var at and >= 0)
            {
                headerRow = r;
                headerCol = at;
            }
        }

        var result = new JsonObject { ["window"] = window.Id, ["header"] = header, ["found"] = headerRow >= 0 };
        if (headerRow < 0)
        {
            return result.ToJsonString();
        }

        // Numbers right-aligned under the header: the token of each following row that overlaps the header's cells.
        var values = new JsonArray();
        double previous = double.MaxValue;
        bool sorted = true;
        int count = 0;
        for (int r = headerRow + 1; r < frame.Rows; r++)
        {
            string line = lines[r];
            int start = headerCol;
            int end = Math.Min(line.Length, headerCol + header.Length);
            if (start >= line.Length)
            {
                break;
            }

            while (start > 0 && line[start - 1] != ' ')
            {
                start--;
            }

            while (end < line.Length && line[end] != ' ')
            {
                end++;
            }

            if (!double.TryParse(line[start..end].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double value))
            {
                break;
            }

            values.Add(value);
            sorted &= value <= previous;
            previous = value;
            count++;
        }

        var cell = window.CellSize;
        var origin = window.GridOrigin;
        result["row"] = headerRow;
        result["col"] = headerCol;
        result["x"] = Math.Round(origin.X + (headerCol + header.Length / 2f) * cell.X, 1);
        result["y"] = Math.Round(origin.Y + (headerRow + 0.5f) * cell.Y, 1);
        result["values"] = values;
        result["count"] = count;
        result["sortedDescending"] = count >= 2 && sorted;
        return result.ToJsonString();
    }

    [AgentCommand(
        "purrtty.point",
        Summary = "Where to point (window units, for ui.pointer) to reach a fraction of a terminal window's grid, for programs that draw their own UI as images (kittybrowser), plus the grid size and how many kitty images the frame places.",
        Params =
        [
            "fx:number - across the grid, 0 = left edge, 1 = right edge; default 0.5",
            "fy:number - down the grid, 0 = top edge, 1 = bottom edge; default 0.5",
            "window:number - the window's id (purrtty.state); default the focused window, else the newest",
        ])]
    internal static string Point(string parameters)
    {
        var session = ActiveSession(parameters, out var window);
        double fx = Math.Clamp(ReadNumber(parameters, "fx") ?? 0.5, 0, 1);
        double fy = Math.Clamp(ReadNumber(parameters, "fy") ?? 0.5, 0, 1);
        int cols = session.Surface.Cols;
        int rows = session.Surface.Rows;
        var cell = window.CellSize;
        var origin = window.GridOrigin;
        var frame = session.Surface.BuildFrame();
        return new JsonObject
        {
            ["window"] = window.Id,
            ["x"] = Math.Round(origin.X + fx * cols * cell.X, 1),
            ["y"] = Math.Round(origin.Y + fy * rows * cell.Y, 1),
            ["cols"] = cols,
            ["rows"] = rows,
            ["placements"] = frame.ImagePlacements.Length,
        }.ToJsonString();
    }

    [AgentCommand(
        "purrtty.focus",
        Summary = "Gives a terminal window keyboard and mouse focus (as clicking it does), from the next frame.",
        Params = ["window:number - the window's id (purrtty.state); default the newest"])]
    internal static string Focus(string parameters)
    {
        ActiveSession(parameters, out var window);
        window.RequestFocus();
        return new JsonObject { ["window"] = window.Id }.ToJsonString();
    }

    [AgentCommand(
        "purrtty.dialogs",
        Summary = "Opens or closes purrTTY's dialogs (console-style windows) and reports each one: visible, drawn last frame, open tab, and the centre of each control drawn last frame (ui.pointer coordinates), for clicking them with ui.pointer.",
        Params =
        [
            "open:string - theme, layouts, inworld, screen, hotkey or config (the configure window of the in-world terminal named by 'name')",
            "name:string - for open=config, the in-world terminal's name",
            "tab:number - the tab to open on, from 0",
            "close:string - a dialog's key from this command's result, 'hotkey', or 'all'",
        ])]
    internal static string Dialogs(string parameters)
    {
        var mod = TerminalMod.Current ?? throw new InvalidOperationException("purrTTY is not running");
        int? tab = ReadNumber(parameters, "tab") is { } t ? (int)t : null;
        if (ReadString(parameters, "close") is { } close)
        {
            foreach (var dialog in UI.ConsoleDialog.All())
            {
                if (close == "all" || dialog.Key == close)
                {
                    dialog.Close();
                }
            }

            if (close is "all" or "hotkey")
            {
                mod.SetHotkeyModal(false);
            }
        }

        switch (ReadString(parameters, "open"))
        {
            case null:
                break;
            case "theme":
                TerminalMenus.OpenThemeDialog?.Invoke();
                break;
            case "layouts":
                TerminalMenus.OpenLayoutManager?.Invoke();
                break;
            case "inworld":
                (InWorldTerminalManager.Instance ?? throw new InvalidOperationException("the in-world terminal manager is not running"))
                    .OpenManager(tab ?? 0);
                break;
            case "screen":
                TerminalMenus.OpenScreenTerminalCreator?.Invoke();
                break;
            case "hotkey":
                mod.SetHotkeyModal(true);
                break;
            case "config":
                var name = ReadString(parameters, "name") ?? throw new ArgumentException("open=config needs 'name'");
                if (!(InWorldTerminalManager.Instance?.OpenConfig(name, tab) ?? false))
                {
                    throw new ArgumentException($"no in-world terminal is named '{name}'");
                }

                break;
            case var other:
                throw new ArgumentException($"open must be theme, layouts, inworld, screen, hotkey or config, not '{other}'");
        }

        if (tab is { } open && ReadString(parameters, "open") is "theme" or "layouts" or "screen")
        {
            foreach (var dialog in UI.ConsoleDialog.All())
            {
                if (dialog.Key == ReadString(parameters, "open"))
                {
                    dialog.Tab = open;
                }
            }
        }

        var dialogs = new JsonObject();
        foreach (var dialog in UI.ConsoleDialog.All())
        {
            dialogs[dialog.Key] = new JsonObject
            {
                ["visible"] = dialog.Visible,
                ["drawn"] = dialog.Drawn,
                ["tab"] = dialog.Tabs.Count > 0 ? dialog.Tabs[Math.Clamp(dialog.Tab, 0, dialog.Tabs.Count - 1)] : null,
                ["context"] = dialog.ContextTag,
                ["items"] = Points(dialog.Points),
            };
        }

        return new JsonObject
        {
            ["dialogs"] = dialogs,
            ["hotkey"] = new JsonObject
            {
                ["visible"] = mod.HotkeyModalVisible,
                ["capturing"] = mod.HotkeyCapturing,
                ["items"] = Points(mod.HotkeyPoints),
            },
        }.ToJsonString();

        static JsonObject Points(IReadOnlyDictionary<string, float2> points)
        {
            var items = new JsonObject();
            foreach (var (key, point) in points.OrderBy(kv => kv.Key, StringComparer.Ordinal))
            {
                items[key] = new JsonObject { ["x"] = MathF.Round(point.X), ["y"] = MathF.Round(point.Y) };
            }

            return items;
        }
    }

    [AgentCommand(
        "purrtty.world",
        Summary = "Creates an in-world terminal as a camera billboard (in front of the camera, always on top unless depth is asked for), replacing one of the same name, or removes them all. Returns its name; purrtty.worldScreen reads it.",
        Params =
        [
            "name:string - default 'Harness'; an in-world terminal of this name is replaced",
            "shell:string - 'default' (the OS shell) or 'game' (the Game Console); default 'game'",
            "distance:number - metres in front of the camera; default 5",
            "width:number - metres; default 3",
            "height:number - metres; default 2",
            "yaw:number - degrees the panel is turned about its vertical axis (to look at it at an angle); default 0",
            "cols:number - default 100",
            "rows:number - default 30",
            "depth:boolean - depth-test against the scene instead of drawing on top; default false",
            "brightness:number - display brightness; 1 shows the theme colours as the 2D window does, lower dims; default 1",
            "remove:boolean - remove every in-world terminal instead",
        ])]
    internal static string World(string parameters)
    {
        var manager = InWorldTerminalManager.Instance ?? throw new InvalidOperationException("the in-world terminal manager is not running");
        if (Read(parameters, "remove") is { ValueKind: JsonValueKind.True })
        {
            int removed = 0;
            foreach (var instance in manager.Instances.ToArray())
            {
                manager.Remove(instance);
                removed++;
            }

            return new JsonObject { ["removed"] = removed }.ToJsonString();
        }

        var controller = Controller();
        var shell = ReadString(parameters, "shell") ?? "game";
        var name = ReadString(parameters, "name") ?? "Harness";
        foreach (var existing in manager.Instances.ToArray())
        {
            if (existing.Name == name)
            {
                manager.Remove(existing);
            }
        }

        var record = new InWorldTerminalRecord
        {
            Name = name,
            Mode = InWorldTerminalRecord.ModeBillboard,
            Launch = shell switch
            {
                "default" => ProcessLaunchOptions.CreateDefault(),
                "game" => controller.Configuration.CreateGameShellLaunchOptions(),
                _ => throw new ArgumentException($"shell must be 'default' or 'game', not '{shell}'"),
            },
            BillboardDistance = (float)(ReadNumber(parameters, "distance") ?? 5),
            BillboardWidthMeters = (float)(ReadNumber(parameters, "width") ?? 3),
            BillboardHeightMeters = (float)(ReadNumber(parameters, "height") ?? 2),
            BillboardRotationY = (float)(ReadNumber(parameters, "yaw") ?? 0),
            Cols = (int)(ReadNumber(parameters, "cols") ?? 100),
            Rows = (int)(ReadNumber(parameters, "rows") ?? 30),
            BillboardAlwaysOnTop = Read(parameters, "depth") is not { ValueKind: JsonValueKind.True },
            Brightness = (float)(ReadNumber(parameters, "brightness") ?? InWorldTerminalRecord.DefaultBrightness),
        };
        var created = manager.Create(record) ?? throw new InvalidOperationException("the in-world terminal could not be created (see the log)");
        return new JsonObject { ["name"] = created.Name, ["count"] = manager.Instances.Count }.ToJsonString();
    }

    [AgentCommand(
        "purrtty.worldScreen",
        Summary = "The text of an in-world terminal's screen (by name, default the newest), whether it contains a string, and its grid in pixels; optionally types text into it first.",
        Params =
        [
            "name:string - the in-world terminal's name; default the newest",
            "send:string - text to type first ('\\n' is Enter)",
            "contains:string - reported as 'found'",
        ])]
    internal static string WorldScreen(string parameters)
    {
        var manager = InWorldTerminalManager.Instance ?? throw new InvalidOperationException("the in-world terminal manager is not running");
        var name = ReadString(parameters, "name");
        var instance = (name == null ? manager.Instances.LastOrDefault() : manager.Instances.FirstOrDefault(i => i.Name == name))
                       ?? throw new ArgumentException("no such in-world terminal");
        var result = new JsonObject
        {
            ["name"] = instance.Name,
            ["gridWidth"] = instance.Content.GridPixelWidth,
            ["gridHeight"] = instance.Content.GridPixelHeight,
            ["failed"] = instance.IsFailed,
        };
        if (instance.Content.ActiveSession is not { } session)
        {
            result["started"] = false;
            return result.ToJsonString();
        }

        if (ReadString(parameters, "send") is { } send)
        {
            session.SendInput(Encoding.UTF8.GetBytes(send.Replace("\r\n", "\r").Replace('\n', '\r')));
        }

        var frame = session.Surface.BuildFrame();
        var text = new StringBuilder();
        for (int r = 0; r < frame.Rows; r++)
        {
            text.Append(RowText(frame, r).TrimEnd()).Append('\n');
        }

        result["started"] = true;
        result["running"] = session.ProcessManager.IsRunning;
        result["text"] = text.ToString().TrimEnd();
        if (ReadString(parameters, "contains") is { } needle)
        {
            result["found"] = text.ToString().Contains(needle, StringComparison.Ordinal);
        }

        return result.ToJsonString();
    }

    // One screen row as text, one char per cell (wide cells keep their spacer as a space so columns line up).
    private static string RowText(TerminalFrame frame, int r)
    {
        var cells = frame.RowData[r].Cells;
        var sb = new StringBuilder(frame.Cols);
        for (int c = 0; c < frame.Cols && c < cells.Length; c++)
        {
            string? g = cells[c].Grapheme;
            sb.Append(string.IsNullOrEmpty(g) ? " " : g.Length == 1 ? g : g[..1]);
        }

        return sb.ToString();
    }

    private static JsonObject Describe(TerminalWindow window)
    {
        var active = window.Sessions.ActiveSession;
        var tabs = new JsonArray();
        foreach (var session in window.Sessions.Sessions)
        {
            var options = session.LaunchOptions;
            tabs.Add(new JsonObject
            {
                ["title"] = session.Title,
                ["shell"] = options?.ShellType.ToString(),
                ["customShellId"] = options?.CustomShellId,
                ["state"] = session.State.ToString(),
                ["running"] = session.ProcessManager.IsRunning,
                ["processId"] = session.ProcessManager.ProcessId,
                ["active"] = ReferenceEquals(session, active),
            });
        }

        return new JsonObject
        {
            ["id"] = window.Id,
            ["name"] = window.Name,
            ["open"] = window.IsOpen,
            ["focused"] = window.HasFocus,
            ["gridX"] = window.GridOrigin.X,
            ["gridY"] = window.GridOrigin.Y,
            ["cellWidth"] = window.CellSize.X,
            ["cellHeight"] = window.CellSize.Y,
            ["gridQuads"] = window.GridStats.Quads,
            ["tabs"] = tabs,
        };
    }

    internal static TerminalSession ActiveSessionFor(string parameters, out TerminalWindow window) => ActiveSession(parameters, out window);

    internal static string? ReadStringParam(string parameters, string name) => ReadString(parameters, name);

    internal static double? ReadNumberParam(string parameters, string name) => ReadNumber(parameters, name);

    private static TerminalSession ActiveSession(string parameters, out TerminalWindow window)
    {
        var controller = Controller();
        var id = ReadNumber(parameters, "window");
        window = id is { } wanted
            ? controller.Windows.FirstOrDefault(w => w.Id == (int)wanted)
              ?? throw new ArgumentException($"no terminal window has id {wanted}")
            : controller.FocusTarget ?? controller.Windows.LastOrDefault()
              ?? throw new InvalidOperationException("no terminal window is open (purrtty.open opens one)");
        return window.Sessions.ActiveSession
               ?? throw new InvalidOperationException($"window {window.Id} has no session yet; its shell is still starting");
    }

    private static GhosttyTerminalController Controller() =>
        TerminalMenus.MenuController
        ?? throw new InvalidOperationException("purrTTY is not running: its initialization failed or it has been unloaded");

    private static string? ReadString(string parameters, string name) =>
        Read(parameters, name) is { ValueKind: JsonValueKind.String } v ? v.GetString() : null;

    private static double? ReadNumber(string parameters, string name) =>
        Read(parameters, name) is { ValueKind: JsonValueKind.Number } v ? v.GetDouble() : null;

    private static JsonElement? Read(string parameters, string name)
    {
        if (string.IsNullOrWhiteSpace(parameters))
        {
            return null;
        }

        using var doc = JsonDocument.Parse(parameters);
        return doc.RootElement.ValueKind == JsonValueKind.Object && doc.RootElement.TryGetProperty(name, out var v)
            ? v.Clone()
            : null;
    }
}
