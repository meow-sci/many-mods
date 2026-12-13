using Purr2D2.Core;

internal static class TreeCutFireSettingsChecks
{
    internal static void Run()
    {
        var settings = new SaberSettings();
        Check(!settings.PassiveContactCutsEnabled, "new and reset settings default to intentional cuts");
        Check(settings.SliceIntervalMs == 100, "new settings leave 100 ms between cuts");
        foreach (var (set, kept) in new[] { (-1, 5), (4, 5), (5, 5), (1000, 1000), (1001, 1000) })
        {
            settings.SliceIntervalMs = set;
            settings.Validate();
            Check(settings.SliceIntervalMs == kept, "the time between cuts stays within 5 and 1000 ms");
        }
        Check(settings.TreeCutFireSeconds == 10, "new settings use ten seconds of tree fire");
        foreach (float value in new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity })
        {
            settings.TreeCutFireSeconds = value;
            settings.Validate();
            Check(settings.TreeCutFireSeconds == 10, "nonfinite fire duration recovers the default");
        }
        settings.TreeCutFireSeconds = -1;
        settings.Validate();
        Check(settings.TreeCutFireSeconds == 0, "zero duration disables tree fire");
        settings.TreeCutFireSeconds = 500;
        settings.Validate();
        Check(settings.TreeCutFireSeconds == 60, "fire duration has a bounded lifetime");
        string directory = Path.Combine(Path.GetTempPath(), "purr2d2-tree-fire-" + Guid.NewGuid().ToString("N"));
        string path = Path.Combine(directory, "settings.json");
        try
        {
            Directory.CreateDirectory(directory);
            File.WriteAllText(path, "{\"BladeLength\":1.4}");
            var migrated = SaberSettings.Load(path);
            Check(migrated.TreeCutFireSeconds == 10 && !migrated.PassiveContactCutsEnabled,
                "old preference files receive the defaults including intentional cuts");
            Check(migrated.SliceIntervalMs == 100, "preference files without it get the default time between cuts");
            settings.PassiveContactCutsEnabled = true;
            settings.SliceIntervalMs = 250;
            settings.Save(path);
            Check(SaberSettings.Load(path).SliceIntervalMs == 250, "the time between cuts survives save/load");
            Check(SaberSettings.Load(path).PassiveContactCutsEnabled, "passive contact preference survives save/load");
            // What older versions saved, with choices that are gone, must not cost the player the other settings.
            File.WriteAllText(path, "{\"VesselContactDetector\":\"legacy-ribbon\",\"ClutterContactDetector\":null,\"ContactPlaneStrategy\":\"blade-limited\",\"SliceExecutionMode\":\"legacy-serial\",\"SliceWorkerCount\":99,"
                + "\"SliceWorkingMemoryMiB\":\"x\",\"SliceClutterReachExtension\":true,\"BladeLength\":2.5}");
            Check(SaberSettings.Load(path).BladeLength == 2.5f, "choices that are gone are ignored and the other settings are kept");
            foreach (float seconds in new[] { 0f, 7.5f, 60f })
            {
                settings.TreeCutFireSeconds = seconds;
                settings.Save(path);
                Check(SaberSettings.Load(path).TreeCutFireSeconds == seconds, "configured fire duration survives save/load");
            }
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
        Console.WriteLine("Tree cut fire settings checks passed.");
    }

    private static void Check(bool value, string message)
    {
        if (!value) throw new InvalidOperationException(message);
    }
}
