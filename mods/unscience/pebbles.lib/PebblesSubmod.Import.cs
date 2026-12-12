using System;
using System.Collections.Generic;
using System.Linq;
using MeowSci.KsaAbstractions;
using MeowSci.Ui;

namespace MeowSci.PebblesLib;

public sealed partial class PebblesSubmod
{
    private readonly LibraryFileBrowser _glbBrowser = new(GlbLibrary.Files, "pebbles", "IMPORT GLB") { ConsoleSignature = SubmodWindow.Signature };
    private string _glbSelected = "", _glbStatus = "";
    private IReadOnlyList<GlbMeshOption> _glbOptions = [];
    private bool _releaseImports, _glbFailed;
    private void ImportGlb(string path)
    {
        if (_workshop.IsOpen) throw new InvalidOperationException("Finish or cancel collider setup before selecting another mesh.");
        var options = _assets.ImportGlb(path);
        SelectMesh(options[0].Id);
        _glbOptions = options;
        _glbSelected = options[0].Id;
    }
    private void ImportControls()
    {
        if (_glbOptions.Count > 1)
        {
            int current = -1;
            for (int i = 0; i < _glbOptions.Count; i++) if (_glbOptions[i].Id == _glbSelected) current = i;
            if (_partCombo.Row("Part of the file", _glbOptions, static o => o.Label, current, out int picked))
                ImportAttempt(() => { SelectMesh(_glbOptions[picked].Id); });
        }
        if (ConsoleUi.Button("IMPORT GLB...", ConsoleUi.ButtonColumn(2), id: "pebbles-import",
                tip: "Copies a model into " + GlbLibrary.Files.DirectoryPath)) _glbBrowser.Open();
        if (_glbStatus.Length == 0) return;
        if (_glbFailed) ConsoleUi.Error(_glbStatus);
        else ConsoleUi.Hint(_glbStatus);
    }
    private void ImportAttempt(Action action)
    {
        try { _glbFailed = false; action(); }
        catch (Exception ex) { _glbFailed = true; _glbStatus = ex.Message; Console.WriteLine($"pebbles GLB: {ex}"); }
    }
}
