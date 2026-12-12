using Brutal.Numerics;
using KSA;
using Purr2D2.Core;
using Purr2D2.Force;
using Purr2D2.Slicing;

internal static class ClutterSlicerChecks
{
    internal static void Run()
    {
        CaptureConsole(() =>
        {
            FallbackWaitsForCommitPermission();
            PreparedSplitWaitsForCommitPermission();
            NativeFailureReportsItsOwnReason();
            FailedPreparationRoutesToActualFallback();
            HeldTargetNeverCommitsOrTopples();
            EveryFailureTopples();
            CommittedCutSurvivesEffectFaults();
            UnexpectedPostCommitFaultRetainsSuccess();
            OwnerAndTargetChangesCancel();
            CancellationDoesNotJoinWorker();
            SeveralCuttersWorkAtOnce();
            TimeSharesHoldBackPreparation();
        });
        Console.WriteLine("PASS: production clutter slicing orchestration: deferred native commits, truthful fallback, committed-cut fault containment, bounded effects, stale-scene cancellation and nonblocking retirement");
    }

    private static void HeldTargetNeverCommitsOrTopples()
    {
        foreach (string phase in new[] { "capture", "worker", "upload" })
        {
            ClutterScenario.Reset();
            using var slicer = new ClutterSlicer(); var owner = new KittenEva(); var target = new ClutterForceTarget();
            Start(slicer, owner, target);
            if (phase == "worker")
                Check(SpinWait.SpinUntil(() => { slicer.Update(owner, false, 1, 0); return ClutterScenario.WorkerThread != 0; }, TimeSpan.FromSeconds(5)),
                    "worker fixture starts before Furce captures target");
            if (phase == "upload")
                Check(SpinWait.SpinUntil(() => { slicer.Update(owner, false, 1, 0); return ClutterScenario.UploadAdvances > 0; }, TimeSpan.FromSeconds(5)),
                    "upload fixture prepares before Furce captures target");
            target.Held = true;
            slicer.Update(owner, true, 2, 0);
            Check(!slicer.Active && ClutterScenario.Replacements == 0 && ClutterScenario.Topples == 0
                && slicer.Status.Contains("held by Furce"), phase + " held target cancels without replacement or toppling");
        }
    }

    private static void EveryFailureTopples()
    {
        ClutterScenario.Reset(); ClutterScenario.CaptureError = "fixture failure";
        using var slicer = new ClutterSlicer(); var owner = new KittenEva(); Start(slicer, owner);
        slicer.Update(owner, true, 1, 0);
        Check(!slicer.Active && ClutterScenario.Topples == 1 && ClutterScenario.Replacements == 0, "a tree or rock that cannot be cut falls over");
    }

    private static void PreparedSplitWaitsForCommitPermission()
    {
        ClutterScenario.Reset(); using var slicer = new ClutterSlicer(); var owner = new KittenEva(); Start(slicer, owner);
        Check(SpinWait.SpinUntil(() =>
        { slicer.Update(owner, false, 1, 10); return ClutterScenario.UploadAdvances > 0; }, TimeSpan.FromSeconds(5)),
            "CPU and detached upload preparation can finish while world mutation is deferred");
        for (int i = 0; i < 10; i++) slicer.Update(owner, false, 2, 10);
        Check(slicer.Active && ClutterScenario.Replacements == 0 && ClutterScenario.Topples == 0,
            "a prepared split cannot replace the original without commit permission");
        slicer.Update(owner, true, 3, 10);
        Check(!slicer.Active && ClutterScenario.Replacements == 1 && ClutterScenario.Topples == 0,
            "the first permitted settled update publishes exactly one prepared split");
    }

    private static void FallbackWaitsForCommitPermission()
    {
        ClutterScenario.Reset();
        const string diagnostic = "fixture opacity/transmission shader unsupported";
        ClutterScenario.CaptureError = diagnostic;
        using var slicer = new ClutterSlicer(); var owner = new KittenEva();
        Start(slicer, owner);
        var output = CaptureConsole(() =>
        {
            for (int i = 0; i < 10; i++) slicer.Update(owner, false, i, 10);
            Check(slicer.Active && ClutterScenario.Topples == 0 && ClutterScenario.Replacements == 0,
                "preparation failure cannot mutate native bodies without commit permission");
            Check(!slicer.Status.Contains("opacity") && !slicer.Status.Contains("failed"),
                "deferred interaction does not display a shader failure");
            slicer.Update(owner, true, 11, 10);
        });
        Check(!slicer.Active && ClutterScenario.Topples == 1 && ClutterScenario.CommitThread == ClutterScenario.MainThread,
            "resuming performs exactly one real native fallback on the settled caller thread");
        Check(slicer.Status == ClutterScenario.ToppleReason && !slicer.Status.Contains(diagnostic),
            "successful native toppling has a concise successful status");
        Check(output.Split(diagnostic).Length == 2, "the detailed capture failure is logged exactly once");
    }

    private static void NativeFailureReportsItsOwnReason()
    {
        ClutterScenario.Reset(); ClutterScenario.CaptureError = "fixture mesh unavailable";
        ClutterScenario.ToppleSucceeds = false; ClutterScenario.ToppleReason = "fixture native ownership changed";
        using var slicer = new ClutterSlicer(); var owner = new KittenEva(); Start(slicer, owner);
        slicer.Update(owner, true, 1, 10);
        Check(!slicer.Active && ClutterScenario.Topples == 1 && slicer.Status.Contains(ClutterScenario.ToppleReason)
            && slicer.Status.Contains("failed") && !slicer.Status.Contains("toppling"),
            "a native refusal cannot be reported as a completed cut or topple");
    }

    private static void FailedPreparationRoutesToActualFallback()
    {
        foreach (string phase in new[] { "worker", "upload", "replace" })
        {
            ClutterScenario.Reset();
            if (phase == "worker") ClutterScenario.WorkerError = "fixture worker refusal";
            if (phase == "upload") ClutterScenario.UploadError = "fixture upload refusal";
            if (phase == "replace") { ClutterScenario.ReplaceSucceeds = false; ClutterScenario.ReplaceReason = "fixture original retained"; }
            using var slicer = new ClutterSlicer(); var owner = new KittenEva(); Start(slicer, owner);
            Finish(slicer, owner);
            Check(ClutterScenario.Topples == 1 && slicer.Status == ClutterScenario.ToppleReason,
                phase + " failure really invokes native fallback before claiming success");
            slicer.PumpRetired();
            Check(ClutterScenario.UploadDisposals == (phase == "worker" ? 0 : 1),
                phase + " failure retires its detached resources");
        }
    }

    private static void CommittedCutSurvivesEffectFaults()
    {
        foreach (bool fireEnabled in new[] { true, false })
        {
            ClutterScenario.Reset(); ClutterScenario.MarkHotThrows = true;
            using var slicer = new ClutterSlicer(); var owner = new KittenEva(); int sparks = 0, fires = 0;
            slicer.CutSparks = (_, _, _, _) => { sparks++; throw new InvalidOperationException("spark fixture fault"); };
            slicer.TreeFire = (_, _, _, _, _) => fires++;
            Start(slicer, owner); Finish(slicer, owner, fireEnabled ? 10 : 0);
            Check(ClutterScenario.Replacements == 1 && ClutterScenario.Topples == 0
                && slicer.Status.StartsWith("Tree cut into 2 separating fragments."),
                "a committed split stays successful when optional bookkeeping and sparks throw");
            Check(ClutterScenario.HotMarks == 2 && sparks == 8 && fires == (fireEnabled ? 8 : 0),
                "each native fragment gets at most four independent spark/fire anchors and zero duration disables fire");
            Check(ClutterScenario.CaptureThread == ClutterScenario.MainThread
                && ClutterScenario.CommitThread == ClutterScenario.MainThread
                && ClutterScenario.WorkerThread != ClutterScenario.MainThread,
                "capture and world mutation stay on the caller while geometry runs on its real worker");
        }
    }

    private static void UnexpectedPostCommitFaultRetainsSuccess()
    {
        ClutterScenario.Reset(); ClutterScenario.SparkDataThrows = true;
        using var slicer = new ClutterSlicer(); var owner = new KittenEva(); Start(slicer, owner); Finish(slicer, owner);
        Check(ClutterScenario.Replacements == 1 && ClutterScenario.Topples == 0
            && slicer.Status.StartsWith("Tree cut into 2 separating fragments."),
            "an unexpected post-commit fault never retries the removed original or reports a refused cut");
    }

    private static void OwnerAndTargetChangesCancel()
    {
        foreach (bool changeOwner in new[] { true, false })
        {
            ClutterScenario.Reset();
            using var slicer = new ClutterSlicer(); var owner = new KittenEva(); var target = new ClutterForceTarget();
            Start(slicer, owner, target);
            if (!changeOwner) target.IsValid = false;
            slicer.Update(changeOwner ? new KittenEva() : owner, true, 1, 10);
            Check(!slicer.Active && ClutterScenario.Topples == 0 && ClutterScenario.Replacements == 0
                && ClutterScenario.CaptureDisposals == 1 && slicer.Status.Contains("cancelled"),
                "a changed owner/target cancels without touching the old scene");
        }
    }

    private static void CancellationDoesNotJoinWorker()
    {
        ClutterScenario.Reset(); using var entered = new ManualResetEventSlim(); using var release = new ManualResetEventSlim();
        ClutterScenario.WorkerEntered = entered.Set; ClutterScenario.WorkerRelease = release;
        using var slicer = new ClutterSlicer(); var owner = new KittenEva(); Start(slicer, owner);
        slicer.Update(owner, true, 1, 10); slicer.Update(owner, true, 2, 10);
        Check(entered.Wait(TimeSpan.FromSeconds(5)), "the asynchronous geometry fixture starts");
        try
        {
            var elapsed = System.Diagnostics.Stopwatch.StartNew(); slicer.Cancel();
            Check(elapsed.Elapsed.TotalMilliseconds < 100 && !slicer.Active && slicer.HasRetired,
                "cancellation returns while the worker is still blocked");
            Check(!slicer.Begin(owner, new(), default, double3.UnitY, double3.UnitX),
                "unfinished retired work blocks another cut");
        }
        finally { release.Set(); }
        Check(SpinWait.SpinUntil(() => { slicer.PumpRetired(); return !slicer.HasRetired; }, TimeSpan.FromSeconds(5)),
            "retired work drains without publishing its stale result");
        Check(ClutterScenario.Replacements == 0 && ClutterScenario.Topples == 0, "a late cancelled result cannot touch the world");
    }

    // Every cut has its own cutter: they overlap, and one that is blocked or cancelled does not hold up another.
    private static void SeveralCuttersWorkAtOnce()
    {
        ClutterScenario.Reset(); using var release = new ManualResetEventSlim(); ClutterScenario.WorkerRelease = release;
        var owner = new KittenEva(); var made = new SliceStrokeProvenance<Part>(); var pieces = new List<Part>[3];
        var cutters = Enumerable.Range(0, 3).Select(_ => new ClutterSlicer()).ToArray();
        for (int i = 0; i < 3; i++)
        {
            int index = i; pieces[i] = [];
            cutters[i].FragmentCreated = part => { pieces[index].Add(part); made.Mark(part, (ulong)(40 + index)); };
            Start(cutters[i], owner);
        }
        Check(SpinWait.SpinUntil(() => { foreach (var cutter in cutters) cutter.Update(owner, true, 1, 0); return Volatile.Read(ref ClutterScenario.WorkersRunning) == 3; }, TimeSpan.FromSeconds(10)),
            "the calculations of several cuts overlap");
        cutters[1].Cancel(); release.Set();
        Finish(cutters[0], owner); Finish(cutters[2], owner);
        Check(ClutterScenario.Replacements == 2 && pieces[0].Count == 2 && pieces[1].Count == 0 && pieces[2].Count == 2, "the others finish when one is cancelled");
        Check(pieces[0].All(part => made.Suppress(part, 40) && !made.Suppress(part, 41)) && pieces[2].All(part => made.Suppress(part, 42)),
            "pieces keep the stroke that made them: it may not cut them again, a later one may");
        Check(SpinWait.SpinUntil(() => { cutters[1].PumpRetired(); return !cutters[1].HasRetired; }, TimeSpan.FromSeconds(5)), "a cancelled cutter becomes free again");
        Start(cutters[1], owner); Finish(cutters[1], owner); Check(pieces[1].Count == 2, "and cuts the next thing");
        foreach (var cutter in cutters) cutter.Dispose();
    }

    private static void TimeSharesHoldBackPreparation()
    {
        ClutterScenario.Reset(); using var slicer = new ClutterSlicer(); var owner = new KittenEva(); Start(slicer, owner);
        for (int i = 0; i < 10; i++) slicer.Update(owner, true, 1, 0, permitCapture: false);
        Check(slicer.NeedsCapture && ClutterScenario.CaptureThread == 0, "without time for copying nothing is copied");
        slicer.Update(owner, true, 1, 0); Check(!slicer.NeedsCapture, "and with it the copy is made");
        Check(SpinWait.SpinUntil(() => { slicer.Update(owner, true, 1, 0, permitUpload: false); return ClutterScenario.WorkerThread != 0; }, TimeSpan.FromSeconds(5)), "the worker starts without time for uploads");
        for (int i = 0; i < 20; i++) { slicer.Update(owner, true, 1, 0, permitUpload: false); Thread.Sleep(1); }
        Check(ClutterScenario.UploadAdvances == 0 && !slicer.WantsCommit, "without time for uploads nothing is uploaded");
        Finish(slicer, owner); Check(ClutterScenario.Replacements == 1, "and with it the cut is made");
    }

    private static void Start(ClutterSlicer slicer, KittenEva owner, ClutterForceTarget? target = null) =>
        Check(slicer.Begin(owner, target ?? new(), default, double3.UnitY, double3.UnitX), "the identified local ground cut starts");
    private static void Finish(ClutterSlicer slicer, KittenEva owner, double seconds = 10)
    {
        Check(SpinWait.SpinUntil(() => { slicer.Update(owner, true, 1, seconds); return !slicer.Active; }, TimeSpan.FromSeconds(5)),
            "the nonblocking cut completes");
        slicer.PumpRetired();
    }
    private static string CaptureConsole(Action action)
    {
        var original = Console.Out; using var writer = new StringWriter(); Console.SetOut(writer);
        try { action(); return writer.ToString(); }
        finally { Console.SetOut(original); }
    }
    private static void Check(bool result, string message)
    { if (!result) throw new InvalidOperationException("Clutter runtime: " + message); }
}
