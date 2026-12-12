using System;
using System.Linq;
using System.Collections.Generic;
using System.Numerics;
using Brutal.ImGuiApi;
using Brutal.Numerics;
using KSA;
using MeowSci.KsaAbstractions;
using MeowSci.Ui;

namespace MeowSci.PebblesLib;

/// <summary>Detached collider workshop. GPU work runs only from the host's before-GUI Update.</summary>
public sealed partial class WorkshopEditor : IDisposable
{
    private WorkshopState _state = new();
    private readonly WorkshopHistory _history = new();
    private WorkshopPreview _preview = new();
    private Action<ObjectRecipe>? _done;
    private ClutterAssets? _assets;
    private bool _refreshRequested, _stale = true, _releaseRequested;
    private int _width = 600, _height = 400;
    private string _message = "";
    private ObjectRecipe? _numericBefore;
    private readonly ImInputString _name = new(128);
    private string _nameId = "";

    public bool IsOpen => _state.IsOpen;
    public void RebindCompletion(Action<ObjectRecipe> done) => _done = done;
    public void SetCompletion(Action<ObjectRecipe>? done) => _done = done;
    public void Open(ObjectRecipe recipe, Action<ObjectRecipe> done)
    {
        CancelGesture();
        _state.Object = RecipeCopy.Clone(recipe); _state.IsOpen = true;
        _state.PreviewLod = 0;
        _state.SelectedColliderId = recipe.Colliders.FirstOrDefault()?.Id ?? "";
        _history.Clear(); _done = done; _refreshRequested = true; _stale = true; _frameAfterRefresh = true;
        _message = ""; _nameId = "";
    }

    public void Update()
    {
        if (_releaseRequested) { _preview.Dispose(); _preview = new(); _releaseRequested = false; _stale = true; }
        if (!IsOpen || _assets == null) return;
        try
        {
            if (_refreshRequested)
            {
                _refreshRequested = false;
                _preview.Refresh(_state.Object, _assets, _state.PreviewLod);
                RefreshHullSources();
                _stale = false; _message = "";
                if (_frameAfterRefresh) { FrameMesh(); _frameAfterRefresh = false; }
            }
            if (!_stale) _preview.Render(_state.View, _width, _height);
        }
        catch (Exception ex) { _stale = true; _message = "Preview: " + ex.Message; Console.WriteLine("pebbles: " + _message); }
    }

    private const string Id = "pebbles-workshop";
    private static readonly string[] ToolNames = { "MOVE", "ROTATE", "RESIZE" };

    public void Draw(ClutterAssets assets)
    {
        _assets = assets;
        if (!IsOpen) return;
        bool open = true;
        ConsoleUi.PlaceFirstUse(0.5f, 0.5f, new float2(0.5f, 0.5f));
        if (!ConsoleStyle.BeginWindow(Id, "COLLIDER WORKSHOP", SubmodWindow.Signature, ref open, ConsoleUi.InitialSize(76f, 50f), SubmodWindow.Flags)) return;
        try
        {
            ConsoleStyle.PushWidgetStyle();
            try { Body(); }
            finally
            {
                ConsoleStyle.EndBody();
                ConsoleStyle.PopWidgetStyle();
            }
            Footer();
        }
        finally { ConsoleStyle.EndWindow(); }
        if (!open) Close(false);
    }

    /// <summary>The tools and the view on the left, what can be changed on the right. A narrow window puts the second
    /// under the first.</summary>
    private void Body()
    {
        var layout = ConsoleStyle.CurrentLayout;
        float pad = ConsoleStyle.ContentPaddingPx, em = ImGui.GetFontSize();
        var origin = layout.BodyPos + new float2(pad);
        var size = layout.BodySize - new float2(pad * 2f);
        bool wide = size.X >= 52f * em;
        float inspector = MathF.Min(30f * em, size.X * 0.45f);
        var view = wide ? new float2(size.X - inspector - pad * 2f, size.Y) : new float2(size.X, size.Y * 0.55f);

        ConsoleStyle.BeginBody(Id + "-view", origin, view, ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse);
        Toolbar();
        ConsoleUi.Gap();
        Canvas(MathF.Max(1f, view.Y - (ImGui.GetCursorScreenPos().Y - origin.Y)));
        ConsoleStyle.EndBody();

        var place = wide ? new float2(view.X + pad * 2f, 0f) : new float2(0f, view.Y + pad * 2f);
        ConsoleStyle.BeginBody(Id + "-inspector", origin + place, size - place);
        Inspector();
        ConsoleUi.Gap();
        ConsoleStyle.EndBody();
    }

    private void Toolbar()
    {
        int tool = (int)_state.Tool;
        if (ConsoleUi.Tabs(Id + "-tools", ToolNames, ref tool)) { CancelGesture(); _state.Tool = (WorkshopTool)tool; }
        ConsoleUi.Gap();
        float column = ConsoleUi.ButtonColumn(4);
        if (ConsoleUi.Button("SHOW ALL", column, id: Id + "-frame", tip: "Moves the view back so the whole mesh fits.")) FrameMesh();
        ConsoleUi.SameLine();
        if (ConsoleUi.Button("RELOAD", column, _stale ? ConsoleButton.Primary : ConsoleButton.Normal, Id + "-reload", tip: "Loads the mesh again.")) _refreshRequested = true;
        ConsoleUi.SameLine();
        if (ConsoleUi.Button("UNDO", column, id: Id + "-undo", enabled: _history.CanUndo))
        { CancelGesture(); _state.Object = _history.Undo(_state.Object); _refreshRequested = true; _nameId = ""; }
        ConsoleUi.SameLine();
        if (ConsoleUi.Button("REDO", column, id: Id + "-redo", enabled: _history.CanRedo))
        { CancelGesture(); _state.Object = _history.Redo(_state.Object); _refreshRequested = true; _nameId = ""; }
    }

    private void Footer()
    {
        ConsoleStyle.BeginFooter();
        if (_message.Length > 0) ConsoleStyle.FooterWarning(_message);
        else ConsoleStyle.FooterStatus(_stale ? "Reload to see the mesh" : !_preview.IsReady ? _preview.Status
            : "Left: select and drag   Right: turn   Middle: pan   Wheel: zoom", pending: false);
        float cancel = ConsoleWidgets.ButtonWidth("CANCEL"), keep = ConsoleWidgets.ButtonWidth("KEEP COLLIDERS");
        ConsoleStyle.FooterRightAlign(cancel + keep + ImGui.GetStyle().ItemSpacing.X);
        if (ConsoleUi.Button("CANCEL", cancel, id: Id + "-cancel")) Close(false);
        ConsoleUi.SameLine();
        if (ConsoleUi.Button("KEEP COLLIDERS", keep, ConsoleButton.Primary, Id + "-keep", tip: "The planet changes when you apply on the Pebbles page.")) Close(true);
        ConsoleStyle.EndFooter();
    }

    private void Close(bool accept)
    {
        CancelGesture();
        if (accept)
        {
            if (_done == null) { _message = "Open the workshop from the Pebbles page to keep the colliders."; return; }
            try { RecipeValidation.Object(_state.Object); _done(RecipeCopy.Clone(_state.Object)); }
            catch (Exception ex) { _message = ex.Message; return; }
        }
        _state.IsOpen = false;
    }

    private ColliderRecipe? Selected => _state.Object.Colliders.FirstOrDefault(c => c.Id == _state.SelectedColliderId);
    private void Edit(Action action, bool refresh = false)
    {
        CancelGesture(); _history.Record(_state.Object); action();
        if (refresh) { _refreshRequested = true; _stale = true; }
    }
    private void NumericChanged(ObjectRecipe before, bool refresh)
    {
        _numericBefore ??= before;
        if (refresh) { _refreshRequested = true; _stale = true; }
    }
    private void FinishNumeric()
    {
        if (_numericBefore != null && !ImGui.IsAnyItemActive()) { _history.Record(_numericBefore); _numericBefore = null; }
    }
    public void CancelGesture()
    {
        if (_dragBefore != null) _state.Object = _dragBefore;
        _dragBefore = null; _activeAxis = -1; _cameraDrag = 0;
    }
    public void Release() { CancelGesture(); _refreshRequested = false; _releaseRequested = true; _stale = true; _assets = null; }
    public void Dispose() { CancelGesture(); _preview.Dispose(); _stale = true; _assets = null; }
}
