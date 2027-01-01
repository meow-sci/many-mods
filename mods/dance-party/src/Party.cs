using KSA;
using MeowSci.DancePartyLib;
using MeowSci.ModData;
using MeowSci.KsaAbstractions;

namespace MeowSci.DanceParty;

internal sealed class Party
{
    private readonly string _path;
    // A bundled key includes "Audio/" so an import with the same filename stays independent.
    private readonly Dictionary<string, string> _bundled = Routine.BuiltIns
        .Where(r => r.AudioFile.Length > 0)
        .ToDictionary(r => r.AudioFile, r => Path.Combine(Path.GetDirectoryName(typeof(Party).Assembly.Location)!, r.AudioFile));
    private long? _saveAt;
    private readonly bool _readOnly;
    private readonly Dictionary<KittenEva, AudioTrack> _tracks = new(ReferenceEqualityComparer.Instance);
    private readonly List<AudioTrack> _fading = [];
    internal int FadeCount => _fading.Count;
    private AudioTrack? _preview;
    public SharedFileLibrary Library { get; }
    public PartySettings Data { get; }
    public string[] Files { get; private set; } = [];
    public AudioTrack? Track => _preview ?? (Mod.Controlled is { } owner ? _tracks.GetValueOrDefault(owner) : null);
    public int TrackCount => _tracks.Count;
    public string? Error { get; set; }
    public bool Preview => _preview != null;

    public Party(ModDataDirectory root)
    {
        _path = root.FilePath("settings.json");
        Library = root.Library("audio", "Dance Party", [".wav", ".mp3", ".ogg", ".flac"]);
        Scan();
        try { Data = PartySettings.Load(_path); }
        catch (Exception ex)
        {
            Data = new();
            Error = "Could not read settings. " + ex.Message;
            try { File.Move(_path, _path + $".bad-{DateTime.UtcNow.Ticks}"); }
            catch (Exception backup)
            {
                _readOnly = true;
                Error = "Settings are read-only. " + backup.Message;
            }
        }
    }

    public void Scan()
    {
        try
        {
            Library.EnsureDir();
            Files = [.. Library.Scan(), .. _bundled.Keys.Where(key => File.Exists(_bundled[key]))];
            Error = null;
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    public void Changed()
    {
        if (!_readOnly) _saveAt = Environment.TickCount64 + 300;
        else Error = "Settings are read-only.";
    }

    public void Flush()
    {
        if (_saveAt == null || _readOnly) return;
        _saveAt = null;
        try { Library.EnsureDir(); Data.Save(_path); }
        catch (Exception ex) { Error = "Save failed. " + ex.Message; }
    }

    public void EndDance(KittenEva owner)
    {
        if (_tracks.GetValueOrDefault(owner)?.Paired == true) StopTrack(owner);
    }

    public void Play(string file, AudioOptions options, KittenEva? kitten, bool paired = false)
    {
        if (!Library.Supports(file)) throw new IOException("Select an audio file first.");
        string path = _bundled.TryGetValue(file, out var bundled) ? bundled : Library.FullPath(file);
        var next = new AudioTrack(file, path, options, kitten, paired);
        if (kitten == null)
        {
            _preview?.Dispose();
            _preview = next;
        }
        else
        {
            StopTrack(kitten);
            _tracks.Add(kitten, next);
        }
        Error = null;
    }

    private void StopTrack(KittenEva owner, bool fade = true)
    {
        if (!_tracks.Remove(owner, out var track)) return;
        if (fade && !owner.IsDisposed && track.BeginFade()) _fading.Add(track);
        else track.Dispose();
    }

    public void StopAudio()
    {
        if (_preview == null && Mod.Controlled is { } owner) StopTrack(owner);
        _preview?.Dispose();
        _preview = null;
    }

    public void StopAllAudio()
    {
        foreach (var track in _tracks.Values) track.Dispose();
        _tracks.Clear();
        foreach (var track in _fading) track.Dispose();
        _fading.Clear();
        _preview?.Dispose();
        _preview = null;
    }

    public void Update()
    {
        for (int i = _fading.Count - 1; i >= 0; i--)
        {
            if (_fading[i].Fading) continue;
            _fading[i].Dispose();
            _fading.RemoveAt(i);
        }
        if (_saveAt <= Environment.TickCount64) Flush();
        if (_preview != null && !UpdateTrack(_preview)) StopAudio();
        foreach (var (owner, track) in _tracks)
            if (owner.IsDisposed || !UpdateTrack(track)) StopTrack(owner, fade: false);
    }

    private bool UpdateTrack(AudioTrack track)
    {
        try { return track.Update(); }
        catch (Exception e)
        {
            Error = e.Message;
            Console.WriteLine($"dance-party: {track.FileKey}: {Error}");
            return false;
        }
    }
}
