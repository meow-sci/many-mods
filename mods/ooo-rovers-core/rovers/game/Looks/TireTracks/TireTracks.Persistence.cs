using System.Diagnostics;
using System.Text.Json.Nodes;
using KSA;
using MeowSci.ProjectedDecals;

namespace MeowSci.OutOfOptions.Rovers;

internal static partial class TireTracks
{
    private static string _trackWriteStatus = "", _trackReadStatus = "";
    private static string? _trackSaveProblem, _trackLoadProblem;
    private static int _trackSavedCount, _trackRestoredCount;
    private static long _trackSavedBytes, _trackLoadedBytes;
    private static double _trackSaveMicros, _trackLoadMicros;

    /// <summary>
    /// The game replaces the whole save directory in UncompressedSave.Write, before the success postfix.
    /// A bounded sidecar with a valid newer header must survive that replacement byte for byte.
    /// </summary>
    public static byte[]? PreserveNewerSidecar(string directory)
    {
        string path = Path.Combine(directory, TrackSaveCodec.FileName);
        try
        {
            if (!File.Exists(path)) return null;
            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (TrackSaveCodec.ProbeVersion(file) is not { } version || version <= TrackSaveCodec.Version) return null;
            file.Position = 0;
            // ProbeVersion rejects files outside the bounded format before reading its header.
            var bytes = new byte[(int)file.Length];
            file.ReadExactly(bytes);
            return bytes;
        }
        catch (Exception ex)
        {
            _log?.Invoke("tire tracks: newer-file check failed: " + ex.Message);
            return null;
        }
    }

    /// <summary>After the stock save has been written successfully. No game objects are serialized.</summary>
    public static void SaveSidecar(string directory, byte[]? newer)
    {
        long start = Stopwatch.GetTimestamp();
        _trackSavedCount = 0;
        _trackSavedBytes = 0;
        _trackSaveProblem = null;
        try
        {
            string path = Path.Combine(directory, TrackSaveCodec.FileName);
            if (newer != null)
            {
                _trackSavedBytes = WriteAtomically(path, file => file.Write(newer));
                _trackWriteStatus = "preservedNewer";
                return;
            }
            // A save can be requested before the next joined-frame refresh after a system transition.
            if (Universe.CurrentSystem != _world)
            {
                ClearWorld();
                _world = Universe.CurrentSystem;
            }
            var marks = new SavedTrack[Store.Count];
            for (int i = 0; i < marks.Length; i++)
            {
                ref readonly Entry entry = ref Store.At(i);
                marks[i] = new SavedTrack(entry.Body.Id, entry.Strip);
            }
            // A valid empty sidecar overwrites any stale supported history, even when count is zero.
            _trackSavedBytes = WriteAtomically(path, file => TrackSaveCodec.Write(file, marks));
            _trackSavedCount = marks.Length;
            _trackWriteStatus = "saved";
        }
        catch (Exception ex)
        {
            _trackWriteStatus = "failed";
            _trackSaveProblem = ex.Message;
            _log?.Invoke("tire tracks not saved: " + ex.Message);
        }
        finally { _trackSaveMicros = Micros(start); }
    }

    private static long WriteAtomically(string path, Action<FileStream> write)
    {
        string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            long size;
            using (var file = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                write(file);
                file.Flush(flushToDisk: true);
                size = file.Length;
            }
            File.Move(temporary, path, overwrite: true);
            return size;
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }
    }

    /// <summary>After ApplyLoaded has deserialized the universe and called the game's OnGameLoaded.</summary>
    public static void LoadSidecar(string directory)
    {
        long start = Stopwatch.GetTimestamp();
        _trackRestoredCount = 0;
        _trackLoadedBytes = 0;
        _trackLoadProblem = null;
        // The load prefix has already cleared the previous world's marks and GPU resources. Remember the new
        // system now, so the next joined frame does not clear this restored history as a system transition.
        _world = Universe.CurrentSystem;
        try
        {
            if (Limit == 0)
            {
                _trackReadStatus = "disabled";
                return;
            }
            string path = Path.Combine(directory, TrackSaveCodec.FileName);
            if (!File.Exists(path))
            {
                _trackReadStatus = "missing";
                return;
            }
            if (_world is not { } world)
            {
                _trackReadStatus = "noSystem";
                return;
            }
            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            _trackLoadedBytes = file.Length;
            TrackReadResult result = TrackSaveCodec.Read(file);
            if (result.Status != TrackReadStatus.Valid)
            {
                _trackReadStatus = result.Status == TrackReadStatus.UnsupportedVersion ? "unsupportedVersion" : "invalid";
                _trackLoadProblem = result.Problem;
                _log?.Invoke("tire tracks not loaded: " + result.Problem);
                return;
            }
            var bodies = new Dictionary<string, Celestial>(StringComparer.Ordinal);
            foreach (Astronomical item in world.All.AsSpan())
                if (item is Celestial body) bodies.TryAdd(body.Id, body);
            _trackRestoredCount = TrackSaveCodec.Restore(result.Marks, bodies, Limit,
                static (body, strip) => Store.Add(new Entry(body, strip)));
            DecalPassHook.Active = Enabled && !_suppressDraw && Store.Count > 0;
            _trackReadStatus = "loaded";
        }
        catch (Exception ex)
        {
            // Even an unexpected body lookup or adapter failure must not leave a partially restored trail.
            ClearWorld();
            _trackRestoredCount = 0;
            _trackReadStatus = "failed";
            _trackLoadProblem = ex.Message;
            _log?.Invoke("tire tracks not loaded: " + ex.Message);
        }
        finally { _trackLoadMicros = Micros(start); }
    }

    private static JsonObject PersistenceState() => new()
    {
        ["file"] = TrackSaveCodec.FileName, ["lastSaveStatus"] = _trackWriteStatus,
        ["savedMarks"] = _trackSavedCount, ["savedBytes"] = _trackSavedBytes, ["saveMicros"] = _trackSaveMicros,
        ["saveProblem"] = _trackSaveProblem, ["lastLoadStatus"] = _trackReadStatus,
        ["restoredMarks"] = _trackRestoredCount, ["loadedBytes"] = _trackLoadedBytes, ["loadMicros"] = _trackLoadMicros,
        ["loadProblem"] = _trackLoadProblem,
    };
}
