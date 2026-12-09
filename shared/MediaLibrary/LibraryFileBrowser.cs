using System;
using System.IO;
using System.Linq;
using Brutal.ImGuiApi;
using Brutal.Numerics;
using KSA;

namespace MeowSci.KsaAbstractions;

/// <summary>
/// Reusable ImGui filesystem browser for a shared media catalog. Picking a file always copies it
/// through the configured library before notifying the consumer of its catalog file name.
/// </summary>
/// <remarks>
/// Two looks: the plain ImGui window, or (with <see cref="ConsoleSignature"/> set) the game's console style
/// (<c>KSA.ConsoleStyle</c> shell with title strip, body and footer, <c>KSA.ConsoleWidgets</c> buttons), as the
/// game's own Settings and Kitten Roster windows are drawn. Either way the well-known folders and the drives are
/// two rows of buttons that wrap to the window's width. The console look allocates nothing a frame: labels are
/// made when the browser opens or a folder is listed.
/// </remarks>
public sealed class LibraryFileBrowser
{
    private readonly SharedFileLibrary _library;
    private readonly string _id;
    private readonly string _windowTitle;
    private readonly ImInputString _filter = new(128);
    private bool _open;
    private string _currentDir = "";
    private string? _selectedFile;
    private string? _error;
    private string[] _dirs = Array.Empty<string>();
    private string[] _files = Array.Empty<string>();
    private string[] _dirLabels = Array.Empty<string>();
    private string _listedDir = "";
    private string _shownFilter = "";
    private (string Label, string Path, string Id)[] _places = Array.Empty<(string, string, string)>();
    private (string Label, string Path, string Id)[] _drives = Array.Empty<(string, string, string)>();
    private string _emptyText = "";
    private string _selectHint = "";

    public LibraryFileBrowser(SharedFileLibrary library, string id, string windowTitle)
    {
        if (string.IsNullOrWhiteSpace(id))
            throw new ArgumentException("A stable ImGui id is required.", nameof(id));
        _library = library;
        _id = id;
        _windowTitle = windowTitle;
    }

    /// <summary>
    /// The short code shown at the left of the title strip (such as <c>MSC-INF</c>). Set, the browser is drawn in
    /// the game's console style; null (the default) keeps the plain ImGui window.
    /// </summary>
    public string? ConsoleSignature { get; init; }

    public bool Visible => _open;

    public void Open()
    {
        _error = null;
        try { _library.EnsureDir(); }
        catch (Exception ex) { _error = ex.Message; }
        _open = true;
        _selectedFile = null;
        if (string.IsNullOrEmpty(_currentDir) || !Directory.Exists(_currentDir))
            _currentDir = _library.DefaultBrowseDir();
        _listedDir = "";
        var console = ConsoleSignature != null;
        _places = _library.Places().Select(l => (console ? l.Label.ToUpperInvariant() : l.Label, l.Path, $"ql_{l.Label}")).ToArray();
        _drives = _library.Drives().Select(l => (l.Label, l.Path, $"drive_{l.Label}")).ToArray();
        _emptyText = $"No folders or {_library.FormatDescription} files here.";
        _selectHint = $"Select a {_library.FormatDescription} file";
    }

    /// <summary>Renders the browser and returns the imported catalog file name on success.</summary>
    public void Render(Action<string> onImported)
    {
        if (!_open)
            return;
        RefreshListing();
        if (ConsoleSignature != null)
            RenderConsole(onImported);
        else
            RenderPlain(onImported);
    }

    // ---- the console look ------------------------------------------------------------------------------------

    private void RenderConsole(Action<string> onImported)
    {
        var viewport = ImGui.GetMainViewport();
        var em = ImGui.GetFontSize();
        var workSize = viewport.WorkSize;
        ImGui.SetNextWindowSizeConstraints(new float2(MathF.Min(26f * em, workSize.X), MathF.Min(22f * em, workSize.Y)),
            workSize);
        ImGui.SetNextWindowPos(viewport.WorkPos + workSize * 0.5f, ImGuiCond.Appearing, new float2(0.5f, 0.5f));
        var initial = new float2(MathF.Min(40f * em, workSize.X), MathF.Min(34f * em, workSize.Y * 0.85f));
        if (!ConsoleStyle.BeginWindow($"media-browser-{_id}", _windowTitle, ConsoleSignature, ref _open, initial,
                ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse))
            return; // it has already ended the window
        try
        {
            ConsoleStyle.BeginBody($"media-browser-body-{_id}");
            ConsoleStyle.PushWidgetStyle();
            try
            {
                var navigated = ConsoleButtonRow(_places) ?? ConsoleButtonRow(_drives);
                if (navigated != null)
                    Navigate(navigated);
                ImGui.Dummy(new float2(0f, ConsoleStyle.ContentPaddingPx * 0.5f));

                var parent = Directory.GetParent(_currentDir)?.FullName;
                var buttonSize = new float2(0f, 0f);
                if (parent == null) ImGui.BeginDisabled();
                if (ConsoleWidgets.Button("UP", "media-browser-up", buttonSize) && parent != null)
                    Navigate(parent);
                if (parent == null) ImGui.EndDisabled();
                ImGui.SameLine();
                if (ConsoleWidgets.Button("REFRESH", "media-browser-refresh", buttonSize))
                    _listedDir = "";
                ImGui.SameLine();
                ImGui.AlignTextToFramePadding();
                ConsoleWidgets.ValueText(_currentDir);

                ImGui.SetNextItemWidth(-1f);
                ImGui.InputTextWithHint("##media_browser_filter", "filter..."u8, _filter);

                ImGui.BeginChild("##media_browser_list", new float2(0f, MathF.Max(4f * em, ImGui.GetContentRegionAvail().Y)),
                    ImGuiChildFlags.Borders);
                RenderEntries(FilterText(), onImported);
                ImGui.EndChild();
            }
            finally
            {
                ConsoleStyle.PopWidgetStyle();
                ConsoleStyle.EndBody();
            }
            RenderConsoleFooter(onImported);
        }
        finally
        {
            ConsoleStyle.EndWindow();
        }
    }

    /// <summary>A row of console buttons that wraps to the body's width; the path of the one clicked, else null.</summary>
    private static string? ConsoleButtonRow((string Label, string Path, string Id)[] links)
    {
        string? clicked = null;
        var right = ImGui.GetCursorScreenPos().X + ImGui.GetContentRegionAvail().X;
        for (var i = 0; i < links.Length; i++)
        {
            var (label, path, id) = links[i];
            if (i > 0)
            {
                // Next to the last button when it fits, else on a new line.
                var width = ConsoleWidgets.ButtonWidth(label);
                ImGui.SameLine();
                if (ImGui.GetCursorScreenPos().X + width > right)
                    ImGui.NewLine();
            }
            if (ConsoleWidgets.Button(label, id, new float2(0f, 0f)))
                clicked = path;
        }
        return clicked;
    }

    private void RenderConsoleFooter(Action<string> onImported)
    {
        ConsoleStyle.BeginFooter();
        if (!string.IsNullOrEmpty(_error))
            ConsoleStyle.FooterWarning(_error);
        else
            ConsoleStyle.FooterStatus(_selectedFile ?? _selectHint, pending: false);
        var spacing = ImGui.GetStyle().ItemSpacing.X;
        ConsoleStyle.FooterRightAlign(ConsoleWidgets.ButtonWidth("CANCEL") + spacing + ConsoleWidgets.ButtonWidth("IMPORT"));
        if (ConsoleWidgets.Button("CANCEL", "media-browser-cancel", new float2(0f, 0f)))
            _open = false;
        ImGui.SameLine();
        var canImport = _selectedFile != null;
        if (!canImport) ImGui.BeginDisabled();
        if (ConsoleWidgets.PrimaryButton("IMPORT", "media-browser-import", new float2(0f, 0f)))
            Pick(onImported);
        if (!canImport) ImGui.EndDisabled();
        ConsoleStyle.EndFooter();
    }

    // ---- the plain look ----------------------------------------------------------------------------------------

    private void RenderPlain(Action<string> onImported)
    {
        ImGui.SetNextWindowSize(new float2(620, 480), ImGuiCond.FirstUseEver);
        if (ImGui.Begin($"{_windowTitle}###media_browser_{_id}", ref _open))
        {
            var navigated = PlainButtonRow(_places) ?? PlainButtonRow(_drives);
            if (navigated != null)
                Navigate(navigated);
            ImGui.Spacing();
            RenderPathRow();

            ImGui.SetNextItemWidth(-1f);
            ImGui.InputTextWithHint($"##media_browser_filter_{_id}", "filter..."u8, _filter);

            var footerHeight = ImGui.GetFrameHeightWithSpacing() * 2f;
            ImGui.BeginChild($"##media_browser_list_{_id}", new float2(0, -footerHeight),
                ImGuiChildFlags.Borders);
            RenderEntries(FilterText(), onImported);
            ImGui.EndChild();

            RenderFooter(onImported);
        }
        ImGui.End();
    }

    /// <summary>A row of buttons that wraps to the window's width; the path of the one clicked, else null.</summary>
    private static string? PlainButtonRow((string Label, string Path, string Id)[] links)
    {
        string? clicked = null;
        var style = ImGui.GetStyle();
        var right = ImGui.GetCursorScreenPos().X + ImGui.GetContentRegionAvail().X;
        for (var i = 0; i < links.Length; i++)
        {
            var (label, path, id) = links[i];
            if (i > 0)
            {
                var width = ImGui.CalcTextSize(label).X + style.FramePadding.X * 2f + 12f;
                ImGui.SameLine(0, 6);
                if (ImGui.GetCursorScreenPos().X + width > right)
                    ImGui.NewLine();
            }
            ImGui.PushID(id);
            if (ImGui.Button($" {label} "))
                clicked = path;
            ImGui.PopID();
        }
        return clicked;
    }

    private void RenderPathRow()
    {
        var parent = Directory.GetParent(_currentDir)?.FullName;
        if (parent == null) ImGui.BeginDisabled();
        if (ImGui.Button($" Up ##media_browser_up_{_id}") && parent != null)
            Navigate(parent);
        if (parent == null) ImGui.EndDisabled();
        ImGui.SameLine(0, 8);
        if (ImGui.Button($"Refresh##media_refresh_{_id}")) _listedDir = "";
        ImGui.TextDisabled(_currentDir);
    }

    private void RenderFooter(Action<string> onImported)
    {
        var canImport = _selectedFile != null;
        if (!canImport) ImGui.BeginDisabled();
        if (ImGui.Button($" Import ##media_browser_import_{_id}"))
            Pick(onImported);
        if (!canImport) ImGui.EndDisabled();
        ImGui.SameLine(0, 8);
        if (ImGui.Button($" Cancel ##media_browser_cancel_{_id}"))
            _open = false;
        ImGui.SameLine(0, 12);
        ImGui.AlignTextToFramePadding();
        if (!string.IsNullOrEmpty(_error))
            ImGui.TextColored(new float4(1f, 0.3f, 0.3f, 1f), _error);
        else
            ImGui.TextDisabled(_selectedFile ?? _selectHint);
    }

    // ---- shared ------------------------------------------------------------------------------------------------

    /// <summary>The filter's text, trimmed; a new string only when it changes.</summary>
    private string FilterText()
    {
        var text = _filter.ToString().AsSpan().Trim();
        if (!text.SequenceEqual(_shownFilter))
            _shownFilter = text.ToString();
        return _shownFilter;
    }

    private void RenderEntries(string filterText, Action<string> onImported)
    {
        for (var i = 0; i < _dirs.Length; i++)
        {
            if (!Matches(_dirs[i], filterText)) continue;
            ImGui.PushID(i);
            var opened = ImGui.Selectable(_dirLabels[i], false, ImGuiSelectableFlags.AllowDoubleClick)
                         && ImGui.IsMouseDoubleClicked(ImGuiMouseButton.Left);
            ImGui.PopID();
            if (opened)
            {
                Navigate(Path.Combine(_currentDir, _dirs[i]));
                return;
            }
        }

        for (var i = 0; i < _files.Length; i++)
        {
            var file = _files[i];
            if (!Matches(file, filterText)) continue;
            var selected = _selectedFile == file;
            ImGui.PushID(_dirs.Length + i);
            var clicked = ImGui.Selectable(file, selected, ImGuiSelectableFlags.AllowDoubleClick);
            ImGui.PopID();
            if (clicked)
            {
                _selectedFile = file;
                if (ImGui.IsMouseDoubleClicked(ImGuiMouseButton.Left))
                {
                    Pick(onImported);
                    return;
                }
            }
        }

        if (_dirs.Length == 0 && _files.Length == 0)
            ImGui.TextDisabled(_emptyText);
    }

    private void Pick(Action<string> onImported)
    {
        if (_selectedFile == null)
            return;
        var importedName = _library.Import(Path.Combine(_currentDir, _selectedFile), out _error);
        if (importedName == null)
            return;
        onImported(importedName);
        _open = false;
    }

    private void Navigate(string dir)
    {
        _currentDir = dir;
        _selectedFile = null;
        _error = null;
        _filter.Clear();
        _listedDir = "";
    }

    private void RefreshListing()
    {
        if (_listedDir == _currentDir)
            return;
        _listedDir = _currentDir;
        _dirs = Array.Empty<string>();
        _files = Array.Empty<string>();
        _dirLabels = Array.Empty<string>();
        try
        {
            _dirs = Directory.EnumerateDirectories(_currentDir)
                .Select(Path.GetFileName)
                .OfType<string>()
                .Where(name => !name.StartsWith('.'))
                .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
                .ToArray();
            _files = Directory.EnumerateFiles(_currentDir)
                .Where(_library.Supports)
                .Select(Path.GetFileName)
                .OfType<string>()
                .Where(name => !name.StartsWith('.'))
                .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
                .ToArray();
            _dirLabels = _dirs.Select(name => $"[dir]  {name}").ToArray();
            _error = null;
        }
        catch (Exception ex)
        {
            _error = ex is UnauthorizedAccessException ? "Access denied." : ex.Message;
        }
    }

    private static bool Matches(string name, string filterText)
        => filterText.Length == 0 || name.Contains(filterText, StringComparison.OrdinalIgnoreCase);
}
