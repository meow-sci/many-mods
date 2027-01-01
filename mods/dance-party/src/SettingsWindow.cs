using System.Diagnostics;
using Brutal.ImGuiApi;
using Brutal.Numerics;
using KSA;
using MeowSci.DancePartyLib;
using MeowSci.KsaAbstractions;
using MeowSci.Ui;
using static MeowSci.Ui.ConsoleUi;

namespace MeowSci.DanceParty;

internal sealed class SettingsWindow(Party party)
{
    private static readonly string[] TabsList = ["Wheel", "Audio library"];
    private static readonly string[] Kinds = ["Empty", "Dance", "Audio", "Folder"];
    private static readonly string[] Repeats = ["No repeat", "Repeat N", "Loop"];
    private static readonly string[] Dances = Routine.BuiltIns.Select(r => r.Name).ToArray();
    private readonly ConsoleFilterCombo _audio = new("dp-audio", "Find audio...");
    private readonly AudioOptions _preview = new();
    private readonly ImInputString _label = new(256), _folder = new(128);
    private readonly ImInputString _line1 = new(128), _line2 = new(128);
    private readonly Stack<(Ring Ring, int Slot)> _path = new();
    private readonly LibraryFileBrowser _browser = new(party.Library, "dance-party", "IMPORT AUDIO")
        { ConsoleSignature = "MSC-DP" };
    private Ring _ring = party.Data.Root;
    private int _slot, _tab;
    private string _file = "";
    private bool _visible, _openedWithoutHud;
    internal void ShowLibrary(bool browser)
    {
        Open();
        _tab = 1;
        if (browser) _browser.Open();
    }

    public bool Visible => _visible;
    public bool Browsing => _browser.Visible;
    private Assignment Selected => _ring.Buttons[_slot];

    public void Open()
    {
        _openedWithoutHud = !Program.DrawUI;
        _visible = true;
        Scan();
        Select(_slot);
    }

    public void Close()
    {
        if (!_visible) return;
        _visible = false;
        if (party.Preview) party.StopAudio();
        party.Flush();
    }

    private void Scan()
    {
        party.Scan();
        PickFile(party.Files.Contains(_file) ? _file : party.Files.FirstOrDefault() ?? "");
    }

    private void PickFile(string file)
    {
        if (party.Preview && file != _file) party.StopAudio();
        _file = file;
        _label.SetValue(party.Data.Labels.GetValueOrDefault(file, "").AsSpan());
    }

    internal void Edit(IEnumerable<Assignment> folders, int slot)
    {
        Open();
        _tab = 0;
        _path.Clear();
        _ring = party.Data.Root;
        foreach (var folder in folders)
        {
            _path.Push((_ring, _ring.Buttons.IndexOf(folder)));
            _ring = folder.Children();
        }
        Select(slot);
    }

    private void Select(int index)
    {
        if (party.Preview && index != _slot) party.StopAudio();
        _slot = Math.Clamp(index, 0, _ring.Count - 1);
        _folder.SetValue(Selected.FolderName.AsSpan());
        _line1.SetValue(Selected.LabelLine1.AsSpan());
        _line2.SetValue(Selected.LabelLine2.AsSpan());
    }

    public void Render()
    {
        if (!_visible && !Browsing) return;
        // Only show the editor over a hidden HUD when explicitly opened there
        // (wheel hub or empty slot). F2 still hides an ordinary settings window.
        if (Program.DrawUI) _openedWithoutHud = false;
        else if (!_openedWithoutHud) return;
        if (_visible) DrawWindow();
        _browser.Render(file =>
        {
            party.Scan();
            PickFile(file);
            _visible = true;
            _tab = 1;
        });
    }

    private void DrawWindow()
    {
        bool open = true;
        PlaceFirstUse(.5f, .5f, new float2(.5f));
        if (ConsoleStyle.BeginWindow("dance-party", "DANCE PARTY", "MSC-DP", ref open, InitialSize(48, 32),
                ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse))
        {
            try
            {
                ConsoleStyle.BeginBody("dance-party-body");
                ConsoleStyle.PushWidgetStyle();
                try
                {
                    Tabs("dp-tabs", TabsList, ref _tab);
                    Gap();
                    if (_tab == 0) DrawWheel();
                    else DrawLibrary();
                }
                finally { ConsoleStyle.PopWidgetStyle(); ConsoleStyle.EndBody(); }
                ConsoleStyle.BeginFooter();
                if (party.Error != null) ConsoleStyle.FooterWarning(Fit(party.Error, FullWidth));
                else if (party.Track is { } t)
                    ConsoleStyle.FooterStatus(Fit($"{t.Status}   {party.Data.Label(t.FileKey)}   /   Play {t.Plays}   /   Esc to stop", FullWidth), false);
                else ConsoleStyle.FooterStatus("Shift+E   Open wheel on EVA     /     Esc   Stop playback", false);
                ConsoleStyle.EndFooter();
            }
            finally { ConsoleStyle.EndWindow(); }
        }
        if (!open) Close();
    }

    private void DrawWheel()
    {
        if (_path.Count > 0)
        {
            if (Button("< Back", ImGui.GetFontSize()*5))
            {
                var parent = _path.Pop();
                _ring = parent.Ring;
                Select(parent.Slot);
            }
            ImGui.SameLine();
        }
        string title = "Main wheel" + string.Concat(_path.Reverse().Select(p => " / " + p.Ring.Buttons[p.Slot].Title(party.Data)));
        ImGui.Text(Fit(title, ImGui.GetContentRegionAvail().X));
        float count = _ring.Count;
        if (SliderRow("Buttons", "dp-count", ref count, 1, Ring.MaxButtons, 0, tip: "Clockwise from the top. A smaller wheel keeps hidden assignments."))
        {
            _ring.Resize((int)Math.Round(count));
            Select(_slot);
            party.Changed();
        }
        Gap();
        var size = ImGui.GetContentRegionAvail();
        float left = size.X * .32f;
        ImGui.BeginChild("dp-slots"u8, new float2(left, 0));
        try
        {
            for (int i = 0; i < _ring.Count; i++)
            {
                var b = _ring.Buttons[i];
                string text = $"{i+1:00}  {b.Title(party.Data)}";
                if (b.Kind == ActionKind.Folder) text += " >";
                if (b.Kind == ActionKind.Dance && b.WithAudio && b.File.Length > 0) text += " + " + party.Data.Label(b.File);
                if (Button(Fit(text, FullWidth - 18), FullWidth,
                    i == _slot ? ConsoleButton.Primary : ConsoleButton.Normal, $"dp-slot-{i}", tip: text)) Select(i);
            }
        }
        finally { ImGui.EndChild(); }
        ImGui.SameLine();
        ImGui.BeginChild("dp-detail"u8, new float2(0, 0));
        try { DrawAssignment(); }
        finally { ImGui.EndChild(); }
    }

    private void DrawAssignment()
    {
        var b = Selected;
        int kind = (int)b.Kind;
        if (Tabs("dp-kind", Kinds, ref kind))
        {
            b.Kind = (ActionKind)kind;
            if (b.Kind == ActionKind.Audio && b.File.Length == 0) b.File = _file;
            party.Changed();
        }
        Gap();
        if (b.Kind != ActionKind.Empty)
        {
            var (first, second) = b.WheelLabel(party.Data);
            bool edited = TextRow("Label line 1", "dp-line-1", _line1, hint: first);
            edited |= TextRow("Label line 2", "dp-line-2", _line2, hint: second.Length > 0 ? second : "Optional");
            if (edited)
            {
                b.LabelLine1 = _line1.ToString();
                b.LabelLine2 = _line2.ToString();
                party.Changed();
            }
            Hint("Clear both lines to use the default wheel label.");
            Gap();
        }
        switch (b.Kind)
        {
            case ActionKind.Empty:
                Hint("Choose a dance, an audio file or a folder for this button.");
                break;
            case ActionKind.Dance:
                int dance = Array.IndexOf(Dances, b.Dance);
                if (ComboRow("Dance", "dp-dance", Dances, ref dance))
                {
                    b.SelectDance(Dances[dance]);
                    party.Changed();
                }
                if (CheckboxRow("Loop", "dp-loop", ref b.Loop,
                    "Repeat until you move or press Escape. Turn off to choose a play count."))
                    party.Changed();
                if (!b.Loop)
                {
                    float plays = b.PlayCount;
                    if (SliderRow("Dance plays", "dp-plays", ref plays, 1, Assignment.MaxPlays, 0,
                        tip: "Total plays, including the first. Audio repeats are set separately."))
                    {
                        b.PlayCount = (int)Math.Round(plays);
                        party.Changed();
                    }
                }
                if (CheckboxRow("Play audio", "dp-with-audio", ref b.WithAudio,
                    "Start this track with the dance. The track stops when the dance ends."))
                {
                    if (b.WithAudio && b.File.Length == 0) b.File = _file;
                    party.Changed();
                }
                if (b.WithAudio) DrawAudio(b);
                else Hint(b.Loop ? "Loops until you move or press Escape."
                                 : "Move or press Escape to stop early.");
                break;
            case ActionKind.Audio:
                DrawAudio(b);
                break;
            case ActionKind.Folder:
                if (TextRow("Name", "dp-folder", _folder, hint: "Folder"))
                {
                    b.FolderName = _folder.ToString();
                    party.Changed();
                }
                if (Button("Edit folder  >", FullWidth, ConsoleButton.Primary, enabled: _path.Count < PartySettings.MaxDepth))
                {
                    _path.Push((_ring, _slot));
                    _ring = b.Children();
                    Select(0);
                    return;
                }
                Hint("Each folder has its own button count. Click the center of the wheel to go back.");
                break;
        }
        Gap();
        float w = ButtonColumn(2);
        if (Button("Move up", w, enabled: _slot > 0)) Move(-1);
        ImGui.SameLine();
        if (Button("Move down", w, enabled: _slot + 1 < _ring.Count)) Move(1);
    }

    private void Move(int step)
    {
        var buttons = _ring.Buttons;
        (buttons[_slot], buttons[_slot + step]) = (buttons[_slot + step], buttons[_slot]);
        Select(_slot + step);
        party.Changed();
    }

    private string Display(string file)
    {
        var label = party.Data.Label(file);
        string name = Path.GetFileName(file);
        string title = label == name ? name : $"{label}  /  {name}";
        return name == file ? title : $"{title}  (built-in)";
    }

    private void DrawAudio(Assignment b)
    {
        if (party.Files.Length == 0)
        {
            Hint("Import audio or scan the audio folder first.");
            if (Button("Open audio library", FullWidth, ConsoleButton.Primary)) _tab = 1;
            return;
        }
        int index = Array.IndexOf(party.Files, b.File);
        if (_audio.Row("File", party.Files, Display, index, out int picked, preview: index < 0 ? "Choose a file" : null))
        {
            b.File = party.Files[picked];
            PickFile(b.File);
            party.Changed();
        }
        if (!party.Files.Contains(b.File)) Warning("Missing file. Choose another or rescan.");
        var options = b.Audio;
        bool changed = SliderRow("Volume", "dp-volume", ref options.Volume, 0, 200, 0, "%");
        changed |= SliderRow("Speed", "dp-speed", ref options.Speed, 0, 200, 0, "%", "0% pauses playback. Speed also changes pitch.");
        changed |= SliderRow("Initial delay", "dp-initial", ref options.InitialDelay, 0, 5, 2, " s",
            "Wait once before the first play. A paired dance starts immediately.");
        int repeat = (int)options.Repeat;
        if (ComboRow("Repeat", "dp-repeat", Repeats, ref repeat))
        {
            options.Repeat = (RepeatMode)repeat;
            changed = true;
        }
        if (options.Repeat == RepeatMode.Repeat)
        {
            float times = options.Times;
            if (SliderRow("Extra plays", "dp-times", ref times, 0, 10, 0))
            {
                options.Times = (int)Math.Round(times);
                changed = true;
            }
        }
        if (options.Repeat != RepeatMode.Once)
            changed |= SliderRow("Repeat delay", "dp-delay", ref options.Delay, 0, 5, 2, " s");
        if (changed)
        {
            options.Speed = MathF.Round(options.Speed);
            options.Volume = MathF.Round(options.Volume);
            options.Normalize();
            party.Changed();
        }
        float w = ButtonColumn(2);
        Preview(b.File, options, w);
        ImGui.SameLine();
        if (Button("Reset audio", w))
        {
            if (party.Track?.Options == options) party.StopAudio();
            b.Audio = new();
            party.Changed();
        }
    }

    private void Preview(string file, AudioOptions options, float width)
    {
        if (party.Track != null)
        {
            if (Button("Stop audio", width, ConsoleButton.Danger)) party.StopAudio();
        }
        else if (Button("Preview", width, ConsoleButton.Primary, enabled: party.Files.Contains(file)))
        {
            try { party.Play(file, options, null); }
            catch (Exception ex) { party.Error = ex.Message; }
        }
    }

    private void DrawLibrary()
    {
        float w = ButtonColumn(3);
        if (Button("Import audio...", w, ConsoleButton.Primary)) _browser.Open();
        ImGui.SameLine();
        if (Button("Open folder", w)) OpenFolder();
        ImGui.SameLine();
        if (Button("Rescan", w)) Scan();
        Gap();
        Readout("Audio folder", party.Library.DirectoryPath, party.Library.DirectoryPath);
        if (party.Files.Length == 0)
        {
            Hint("Import WAV, MP3, OGG or FLAC files, or copy them to the folder and rescan.");
            return;
        }
        if (_audio.Row($"Files ({party.Files.Length})", party.Files, Display, Array.IndexOf(party.Files, _file), out int picked))
            PickFile(party.Files[picked]);
        if (TextRow("Label", "dp-label", _label, hint: Path.GetFileName(_file)))
        {
            party.Data.SetLabel(_file, _label.ToString());
            party.Changed();
        }
        Hint("Leave the label blank to use the filename and extension. This label follows the file on all wheels.");
        Gap();
        Preview(_file, _preview, FullWidth);
        Section("Assign to wheel");
        string where = _path.Count == 0 ? "Main wheel" : _path.Peek().Ring.Buttons[_path.Peek().Slot].Title(party.Data);
        Readout("Destination", $"{where}   /   {_slot+1:00}   {Selected.Title(party.Data)}");
        w = ButtonColumn(2);
        bool attach = Selected.Kind == ActionKind.Dance;
        if (Button(attach ? $"Attach to dance {_slot+1}" : $"Assign to button {_slot+1}", w, ConsoleButton.Primary))
        {
            Selected.File = _file;
            if (attach) Selected.WithAudio = true;
            else Selected.Kind = ActionKind.Audio;
            party.Changed();
            _tab = 0;
        }
        ImGui.SameLine();
        if (Button("Fill empty buttons", w, enabled: _ring.Buttons.Take(_ring.Count).Any(b => b.Kind == ActionKind.Empty),
            tip: "Use unassigned files in filename order. Existing buttons stay in place."))
        {
            var buttons = _ring.Buttons.Take(_ring.Count).ToArray();
            var files = party.Files.Except(buttons.Where(b => b.Kind == ActionKind.Audio || (b.Kind == ActionKind.Dance && b.WithAudio)).Select(b => b.File));
            foreach (var (button, file) in buttons.Where(b => b.Kind == ActionKind.Empty).Zip(files))
            {
                button.Kind = ActionKind.Audio;
                button.File = file;
            }
            party.Changed();
            _tab = 0;
        }
    }

    private void OpenFolder()
    {
        try
        {
            party.Library.EnsureDir();
            var app = OperatingSystem.IsWindows() ? "explorer.exe" : OperatingSystem.IsMacOS() ? "open" : "xdg-open";
            using var process = Process.Start(new ProcessStartInfo(app)
                { UseShellExecute = false, ArgumentList = { party.Library.DirectoryPath } });
        }
        catch (Exception e) { party.Error = e.Message; }
    }
}
