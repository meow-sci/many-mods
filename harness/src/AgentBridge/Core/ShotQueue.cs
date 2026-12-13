using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using KsaAgent.Protocol;

namespace AgentBridge.Core;

/// <summary>One picture on its way to disk.</summary>
internal interface IPictureJob
{
    /// <summary>True once the frame has been read back: the scene may change while the file is still being written.</summary>
    bool Grabbed { get; }

    /// <summary>
    /// Asked once a frame until it returns true: the file is where it was wanted. Throws
    /// <see cref="BridgeException"/> when there will be no picture.
    /// </summary>
    bool Poll();

    /// <summary>Path, size and length of the written file.</summary>
    JsonObject Describe();
}

/// <summary>Takes pictures of what is being rendered. The game side provides it; the checks use one of their own.</summary>
internal interface IPictureTaker
{
    /// <summary>Where pictures go when the caller names no folder.</summary>
    string Folder { get; }

    /// <summary>Asks for a picture of the scene as it is now. The one before must have been written.</summary>
    IPictureJob Start(string path, bool ui, bool hud, int scale, int warmFrames);
}

/// <summary>
/// Takes a whole list of pictures in one command. Everything a picture needs is known beforehand, so nothing goes
/// back to the caller in between: the scene is set, watched every frame until it has settled, photographed, and the
/// next one is set while the last picture is still being written to disk.
/// </summary>
internal static class ShotQueue
{
    /// <summary>Frames a scaled picture renders at its own size first, unless the list asks for more; the game's own default.</summary>
    private const int ScaledWarmFrames = 30;

    internal static IPictureTaker? Taker { get; set; }

    [BridgeCommand(
        "capture.shots",
        "Takes a list of pictures in one go, without a round trip per step: for each entry it makes the calls (place, set, point the camera), asks the 'settle' command every frame until its conditions hold, takes the picture, records what was asked for, and moves on while the file is still being written. Returns a manifest, also written as shots.json, with every picture's path, timing and recorded results. The whole list is checked before anything runs.",
        Params =
        [
            "shots:array! - entries {name!, calls:[{call, params, optional}], settle, warmFrames, record, ui, hud, scale, picture}; picture false only sets the scene for the entries after it",
            "defaults:object - settle, warmFrames, record, ui, hud, scale for every picture that does not give its own (null switches one off)",
            "shots[].settle:object - {call, params, until:[{path, equals|min|max|steady}], holdFrames (3), holdSeconds (0), timeoutSeconds (30)}; a path is like craft[*].stepsLeft, steady is how far the value may move while it is held",
            "shots[].record:object - {name: {call, params, optional}}: results kept in the manifest beside the picture",
            "folder:string - absolute folder for <name>.png and shots.json; a new one under <instance>/agent-bridge/captures when absent",
            "name:string - the list's name, for the manifest and the log",
            "description:string - not used",
            "fps:number - frame-rate cap while the list runs, 0 = uncapped; put back afterwards. The bridge's own cap when absent",
            "stopOnError:bool - end at the first failed picture (default false); a failed entry without a picture always ends the list",
        ])]
    private static object Run(CommandContext context)
    {
        IPictureTaker taker = Taker ?? throw new BridgeException(BridgeProtocol.Errors.Failed, "This host takes no pictures.");
        CommandRegistry registry = BridgeCommands.Registry!;
        if (ShotList.TryParse(context.Params, "shots", out List<string> problems, "folder") is not { } list)
        {
            throw Invalid(problems);
        }

        foreach (string method in list.Methods)
        {
            if (method == context.Method)
            {
                problems.Add($"'{method}' cannot be used inside a list");
            }
            else if (!registry.TryGet(method, out _))
            {
                problems.Add($"there is no command '{method}'");
            }
        }

        if (problems.Count > 0)
        {
            throw Invalid(problems);
        }

        string folder = context.Str("folder") ?? Path.Combine(taker.Folder, $"shots-{DateTime.UtcNow:yyyyMMdd-HHmmss}");
        if (!Path.IsPathFullyQualified(folder))
        {
            throw CommandContext.Invalid("folder", "an absolute path");
        }

        folder = Path.GetFullPath(folder);
        Directory.CreateDirectory(folder);
        return new Session(list, registry, taker, BridgeCommands.Pacer, folder).Run(context);
    }

    private static BridgeException Invalid(List<string> problems) =>
        new(BridgeProtocol.Errors.InvalidParams, "The shot list is not valid: " + string.Join("; ", problems));

    /// <summary>One run of one list, on the game's main thread.</summary>
    private sealed class Session(ShotList list, CommandRegistry registry, IPictureTaker taker, FramePacer? pacer, string folder)
    {
        private readonly JsonArray _entries = [];
        private readonly Stopwatch _clock = Stopwatch.StartNew();
        private Stack<IEnumerator<object?>>? _routine;
        private IPictureJob? _writing;
        private JsonObject? _writingEntry;
        private long _frames;
        private int _failed;
        private int _pictures;

        // What the last Invoke ended with.
        private JsonNode? _result;
        private string? _error;

        private double Now => _clock.Elapsed.TotalMilliseconds;

        public IEnumerator<object?> Run(CommandContext context)
        {
            double? cap = list.Fps is null ? null : pacer?.ActiveFps;
            string? ended = null;
            try
            {
                if (cap is not null)
                {
                    pacer!.ActiveFps = list.Fps!.Value;
                }

                foreach (Shot shot in list.Shots)
                {
                    var entry = new JsonObject { ["name"] = shot.Name, ["ok"] = true };
                    _entries.Add(entry);
                    foreach (bool _ in Take(shot, entry))
                    {
                        _frames++;
                        yield return null;
                        Collect();
                    }

                    if (!(bool)entry["ok"]! && (list.StopOnError || !shot.Picture))
                    {
                        ended = shot.Name;
                        break;
                    }
                }

                while (_writing is not null)
                {
                    _frames++;
                    yield return null;
                    Collect();
                }
            }
            finally
            {
                // Also reached when the caller gave up waiting: the cap goes back, and what was done is on record.
                DropRoutine();
                if (cap is { } before)
                {
                    pacer!.ActiveFps = before;
                }

                context.Result = Manifest(ended);
            }
        }

        /// <summary>One entry of the list. Yields once for every frame it has to wait.</summary>
        private IEnumerable<bool> Take(Shot shot, JsonObject entry)
        {
            double start = Now;
            foreach (ShotCall call in shot.Calls)
            {
                foreach (bool _ in Invoke(call))
                {
                    yield return true;
                }

                if (_error is not null && !call.Optional)
                {
                    // Not the scene that was asked for, so not worth a picture.
                    Fail(entry, $"{call.Method}: {_error}");
                    entry["ms"] = Round(Now - start);
                    yield break;
                }
            }

            double settling = Now;
            if (shot.Settle is not null)
            {
                foreach (bool _ in Settle(shot.Settle, entry))
                {
                    yield return true;
                }
            }

            // A scaled picture is drawn by passes built anew for its size, so only frames drawn after that warm it up.
            bool scaled = shot.Picture && shot.Scale > 1 && !shot.Ui;
            for (int i = 0; i < shot.WarmFrames && !scaled; i++)
            {
                yield return true;
            }

            entry["settleMs"] = Round(Now - settling);
            if (shot.Picture)
            {
                double waiting = Now;
                while (_writing is not null)
                {
                    yield return true;
                }

                entry["diskMs"] = Round(Now - waiting);
                Begin(shot, entry, scaled ? Math.Max(shot.WarmFrames, ScaledWarmFrames) : 0);
                while (_writing is { Grabbed: false })
                {
                    yield return true;
                }
            }

            if (shot.Record.Count > 0)
            {
                var record = new JsonObject();
                entry["record"] = record;
                foreach ((string key, ShotCall call) in shot.Record)
                {
                    foreach (bool _ in Invoke(call))
                    {
                        yield return true;
                    }

                    record[key] = _result;
                    if (_error is not null && !call.Optional)
                    {
                        Fail(entry, $"{call.Method}: {_error}");
                    }
                }
            }

            entry["ms"] = Round(Now - start);
        }

        private void Begin(Shot shot, JsonObject entry, int warmFrames)
        {
            try
            {
                _writing = taker.Start(Path.Combine(folder, shot.Name + ".png"), shot.Ui, shot.Hud, shot.Scale, warmFrames);
                _writingEntry = entry;
            }
            catch (Exception error)
            {
                Fail(entry, Describe(error));
            }
        }

        /// <summary>
        /// Asks once a frame until every condition has held for long enough. Giving up fails the entry, but its
        /// picture is still taken: it usually shows why.
        /// </summary>
        private IEnumerable<bool> Settle(ShotSettle settle, JsonObject entry)
        {
            double start = Now;
            double since = 0.0;
            int held = 0;
            List<JsonNode?>[] first = [];
            string? lastReason = null;
            while (true)
            {
                foreach (bool _ in Invoke(settle.Call))
                {
                    yield return true;
                }

                string? waitingFor = _error ?? Unmet(settle.Until, _result);
                if (waitingFor is not null)
                {
                    held = 0;
                }
                else
                {
                    waitingFor = held > 0 ? Moved(settle.Until, _result, first) : null;
                    if (held == 0 || waitingFor is not null)
                    {
                        // A value that moved too far is waited for again from where it is now.
                        held = 0;
                        since = Now;
                        first = [.. settle.Until.Select(c => c.Path.Find(_result))];
                    }

                    held++;
                    if (held >= settle.HoldFrames && Now - since >= settle.HoldSeconds * 1000.0)
                    {
                        yield break;
                    }
                }

                lastReason = waitingFor ?? lastReason;
                if (Now - start > settle.TimeoutSeconds * 1000.0)
                {
                    Fail(entry, $"did not settle within {settle.TimeoutSeconds.ToString(CultureInfo.InvariantCulture)} s: {lastReason ?? "its conditions have not held for long enough yet"}");
                    yield break;
                }

                yield return true;
            }
        }

        /// <summary>The first condition whose limits the result does not meet, in words, or null.</summary>
        private static string? Unmet(IReadOnlyList<ShotCondition> until, JsonNode? result)
        {
            foreach (ShotCondition condition in until)
            {
                List<JsonNode?> values = condition.Path.Find(result);
                if (values.Count == 0)
                {
                    return $"{condition.Path} is not there";
                }

                foreach (JsonNode? value in values)
                {
                    double? number = ShotPath.Number(value);
                    if ((condition.HasEquals && !Same(value, condition.EqualsValue)) ||
                        (condition.Min is { } min && !(number >= min)) ||
                        (condition.Max is { } max && !(number <= max)))
                    {
                        return $"{condition.Path} is {Text(value)}";
                    }
                }
            }

            return null;
        }

        /// <summary>The first value that moved further than it may since the hold began, in words, or null.</summary>
        private static string? Moved(IReadOnlyList<ShotCondition> until, JsonNode? result, List<JsonNode?>[] first)
        {
            for (int i = 0; i < until.Count; i++)
            {
                if (until[i].Steady is not { } steady)
                {
                    continue;
                }

                List<JsonNode?> values = until[i].Path.Find(result);
                if (values.Count != first[i].Count)
                {
                    return $"{until[i].Path} went from {first[i].Count} values to {values.Count}";
                }

                for (int j = 0; j < values.Count; j++)
                {
                    bool still = ShotPath.Number(values[j]) is { } now && ShotPath.Number(first[i][j]) is { } then
                        ? Math.Abs(now - then) <= steady
                        : Same(values[j], first[i][j]);
                    if (!still)
                    {
                        return $"{until[i].Path} still moves, from {Text(first[i][j])} to {Text(values[j])}";
                    }
                }
            }

            return null;
        }

        private static bool Same(JsonNode? a, JsonNode? b) =>
            ShotPath.Number(a) is { } x && ShotPath.Number(b) is { } y ? x == y : JsonNode.DeepEquals(a, b);

        private static string Text(JsonNode? value) => value?.ToJsonString() ?? "null";

        /// <summary>Runs a command to its end, over as many frames as it takes, and leaves its result or error behind.</summary>
        private IEnumerable<bool> Invoke(ShotCall call)
        {
            _result = null;
            _error = null;
            var context = new CommandContext(call.Method, (JsonObject)call.Params.DeepClone());
            bool running = Guard(() =>
            {
                registry.TryGet(call.Method, out CommandInfo info);
                object? value = info.Invoke(context);
                if (value is IEnumerator<object?> routine)
                {
                    _routine = new Stack<IEnumerator<object?>>([routine]);
                    return true;
                }

                _result = JsonUtil.ToNode(value);
                return false;
            });
            while (running)
            {
                running = Guard(() =>
                {
                    if (Dispatcher.Advance(_routine!))
                    {
                        return true;
                    }

                    _result = JsonUtil.ToNode(context.Result);
                    return false;
                });
                if (running)
                {
                    yield return true;
                }
            }

            DropRoutine();
        }

        private bool Guard(Func<bool> step)
        {
            try
            {
                return step();
            }
            catch (Exception error)
            {
                _error = Describe(error);
                return false;
            }
        }

        /// <summary>Once a frame: looks after the one picture that may be on its way to disk.</summary>
        private void Collect()
        {
            if (_writing is null)
            {
                return;
            }

            try
            {
                if (!_writing.Poll())
                {
                    return;
                }

                foreach ((string key, JsonNode? value) in _writing.Describe())
                {
                    _writingEntry![key] = value?.DeepClone();
                }

                _pictures++;
            }
            catch (Exception error)
            {
                Fail(_writingEntry!, Describe(error));
            }

            _writing = null;
            _writingEntry = null;
        }

        private void Fail(JsonObject entry, string error)
        {
            if (!(bool)entry["ok"]!)
            {
                return;
            }

            entry["ok"] = false;
            entry["error"] = error;
            _failed++;
            BridgeLog.Warn($"shot '{entry["name"]}': {error}");
        }

        private JsonObject Manifest(string? ended)
        {
            if (_writingEntry is not null)
            {
                Fail(_writingEntry, "the list ended before its picture was written");
            }

            double seconds = _clock.Elapsed.TotalSeconds;
            string path = Path.Combine(folder, "shots.json");
            var manifest = new JsonObject
            {
                ["name"] = list.Name,
                ["folder"] = folder,
                ["manifest"] = path,
                ["pictures"] = _pictures,
                ["failed"] = _failed,
                ["skipped"] = list.Shots.Count - _entries.Count,
                ["endedAt"] = ended,
                ["seconds"] = Math.Round(seconds, 2),
                ["frames"] = _frames,
                ["shots"] = _entries.DeepClone(),
            };
            try
            {
                File.WriteAllText(path, manifest.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                BridgeLog.Error("writing the shot list's manifest", error);
            }

            BridgeLog.Info($"shot list '{list.Name}': {_pictures} pictures, {_failed} failed, {seconds:0.0} s, in {folder}");
            return manifest;
        }

        private void DropRoutine()
        {
            while (_routine is { Count: > 0 })
            {
                try
                {
                    _routine.Pop().Dispose();
                }
                catch (Exception error)
                {
                    BridgeLog.Error("cleanup of a command in a shot list", error);
                }
            }

            _routine = null;
        }

        private static double Round(double ms) => Math.Round(ms, 1);

        private static string Describe(Exception error) =>
            error is BridgeException ? error.Message : $"{error.GetType().Name}: {error.Message}";
    }
}
