// Arguments: the tests/fixtures folder, then content folders to cut. --time also measures, --rounds=N repeats the damage checks.
internal static class SliceChecks
{
    internal static int Run(string[] args)
    {
        Purr2D2.Core.DebugTimings.Enabled = false;
        var folders = args.Where(a => !a.StartsWith("--", StringComparison.Ordinal)).ToArray(); bool time = args.Contains("--time");
        int rounds = args.FirstOrDefault(a => a.StartsWith("--rounds=", StringComparison.Ordinal)) is { } r ? int.Parse(r[9..]) : 4, failed = 0;
        Step(SlicePlaneChecks.Run); Step(SliceShapeChecks.Run); Step(() => SliceFragmentChecks.Run(folders[0])); Step(() => SliceDamageChecks.Run(rounds));
        foreach (string folder in folders.Skip(1)) Step(() => SliceContentChecks.Run(folder, time));
        return failed;

        void Step(Action check)
        {
            try { check(); }
            catch (Exception error) { failed++; Console.WriteLine("FAIL: " + error); }
        }
    }
}
