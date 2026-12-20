using Brutal.ImGuiApi;
using Brutal.Numerics;
using KSA;
using MeowSci.OutOfOptions.LaunchComplex.Complex.Core;
using MeowSci.OutOfOptions.LaunchComplex.Complex.Launch;
using MeowSci.OutOfOptions.LaunchComplex.Contracts;
using MeowSci.OutOfOptions.Contracts;

namespace MeowSci.OutOfOptions.LaunchComplex.Complex.Ui;

internal static partial class ComplexHud
{
    private static BuildChoice _buildChoice;
    private static IReadOnlyList<RoverDesignChoice> _buildDesigns = [];
    private static KittenRosterData? _buildRoster;
    private static CelestialSystem? _buildWorld;
    private static (BuildChoice Choice, KittenRosterData? Roster, CelestialSystem? World)? _buildPending;
    private static (Vehicle Craft, KittenRosterData? Roster)? _launchControlPending;
    private static readonly Dictionary<string, float2> BuildPoints = [];

    internal static IReadOnlyDictionary<string, float2> BuildChoices => BuildPoints;
    internal static BuildChoice BuildSelection => _buildChoice;
    internal static float2? BuildOpenCentre, BuildCancelCentre, BuildSetupCentre, LastLaunchedCentre;

    private static void ResetBuildUi()
    {
        _buildDesigns = [];
        _buildRoster = null;
        _buildWorld = null;
        _buildPending = null;
        _launchControlPending = null;
        ClearBuildTrace();
    }

    private static void ClearBuildTrace()
    {
        BuildPoints.Clear();
        BuildOpenCentre = BuildCancelCentre = BuildSetupCentre = LastLaunchedCentre = null;
    }

    private static void OpenBuildPicker(LaunchComplexSystem system, bool rover)
    {
        _buildChoice = BuildChoice.Default(rover);
        _buildRoster = Universe.KittenRoster;
        _buildWorld = Universe.CurrentSystem;
        _buildDesigns = rover ? system.OutOfOptions.Designs.Designs() : [];
        ImGui.OpenPopup("##build-choice"u8);
    }

    internal static void ApplyBuildPending(LaunchComplexSystem system)
    {
        if (_buildPending is { } build)
        {
            _buildPending = null;
            if (ReferenceEquals(build.Roster, Universe.KittenRoster) && ReferenceEquals(build.World, Universe.CurrentSystem))
            {
                try { BuildFeedback(EditorVisit.Build(system, build.Choice), false); }
                catch (Exception ex) { BuildFeedback(ex.Message, true); }
            }
        }
        if (_launchControlPending is { } control)
        {
            _launchControlPending = null;
            if (ReferenceEquals(control.Roster, Universe.KittenRoster))
            {
                try
                {
                    if (!ReferenceEquals(EditorVisit.Launched, control.Craft))
                        throw new InvalidOperationException("The launched craft is no longer available.");
                    BuildFeedback(EditorVisit.SwitchToLaunched(), false);
                }
                catch (Exception ex) { BuildFeedback(ex.Message, true); }
            }
        }
    }

    private static void BuildFeedback(string message, bool error)
    {
        Message = message;
        MessageIsError = error;
        _messageAt = Environment.TickCount64;
    }

    private static void DrawLaunchHandoff(Canvas h)
    {
        if (EditorVisit.Launched is not { } craft) return;
        h.Text(.55f, 23.13f, .66f, Muted, "LAST LAUNCHED"u8);
        var left = h.P(.55f, 23.42f);
        var right = h.P(12.2f, 24.48f);
        ImGui.PushClipRect(left, right, true);
        h.Text(.55f, 23.94f, .84f, Ink, craft.Id);
        ImGui.PopClipRect();
        if (ImGui.IsWindowHovered() && ImGui.IsMouseHoveringRect(left, right)) ImGui.SetTooltip(craft.Id);
        if (h.Button(12.35f, 22.98f, 5.2f, "##last-launched"u8, "CONTROL"u8, "Take control of the craft launched from the editor"u8,
                out float2 centre, ReferenceEquals(Program.ControlledVehicle, craft), !Program.IsEditorOpen))
            _launchControlPending = (craft, Universe.KittenRoster);
        LastLaunchedCentre = centre;
    }

    private static readonly BuildSite[] BuildSites = [BuildSite.Shed, BuildSite.LaunchPad, BuildSite.ProvingGrounds];

    private static void DrawBuildPicker(LaunchComplexSystem system, ImGuiViewportPtr viewport, float em)
    {
        if (!ImGui.IsPopupOpen("##build-choice"u8)) return;
        float pad = .6f * em;
        var style = ImGui.GetStyle();
        float gap = .25f * em;
        var room = viewport.WorkSize;
        float width = Math.Min(room.X, 21.5f * em);
        float height = Math.Min(room.Y, (_buildChoice.Rover ? 18f + 1.45f * _buildDesigns.Count : 15.5f) * em);
        float left = Corner.X + viewport.Pos.X - viewport.WorkPos.X;
        float x = room.X - left - Size.X >= left ? Corner.X + Size.X + gap : Corner.X - width - gap;
        var pos = Clamp(new float2(x, Corner.Y + (Size.Y - height) / 2), new float2(width, height), viewport);
        ImGui.SetNextWindowViewport(viewport.ID);
        ImGui.SetNextWindowPos(viewport.Pos + pos, ImGuiCond.Appearing);
        ImGui.SetNextWindowSize(new float2(width, height));
        ImGui.PushFont(ImGui.GetFont(), .87f * em / (style.FontScaleMain * style.FontScaleDpi));
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new float2(pad));
        ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, new float2(gap));
        ImGui.PushStyleVar(ImGuiStyleVar.PopupRounding, .35f * em);
        ImGui.PushStyleVar(ImGuiStyleVar.PopupBorderSize, 0);
        ImGui.PushStyleVar(ImGuiStyleVar.SelectableTextAlign, new float2(.04f, .5f));
        PushHudControlPalette();
        bool open = ImGui.BeginPopup("##build-choice"u8);
        try
        {
            if (!open) return;
            if (Program.IsEditorOpen || !ReferenceEquals(_buildRoster, Universe.KittenRoster)
                || !ReferenceEquals(_buildWorld, Universe.CurrentSystem))
            {
                ImGui.CloseCurrentPopup();
                return;
            }
            ImGui.TextColored(Mint.AsFloat4(), _buildChoice.Rover ? "BUILD ROVER"u8 : "BUILD ROCKET"u8);
            ImGui.SameLine(0, .8f * em);
            ImGui.TextDisabled(_buildChoice.Rover ? "Horizontal"u8 : "Vertical"u8);
            bool hasSite = system.TryGetSite(out SiteFrame site);
            // The catalogue can grow and the popup may be constrained by the game's viewport. Scroll only
            // the choices and reserve space for the setup checkbox and confirmation buttons on every frame.
            float footer = ImGui.GetFrameHeightWithSpacing() * (_buildChoice.Rover ? 2 : 1) + .8f * em;
            float bodyHeight = Math.Max(1, ImGui.GetContentRegionAvail().Y - footer);
            bool body = ImGui.BeginChild("##build-options"u8, new float2(0, bodyHeight));
            try
            {
                if (body) DrawBuildOptions(viewport, em, hasSite, site);
            }
            finally { ImGui.EndChild(); }

            bool selectedSiteAvailable = hasSite && site.Body.GetLocation(EditorVisit.Landmark(_buildChoice.Site)) != null;
            bool designAvailable = _buildChoice.Source != BuildSource.ReadyMadeRover;
            if (_buildChoice.Rover)
            {
                foreach (var design in _buildDesigns)
                    if (_buildChoice.Source == BuildSource.ReadyMadeRover && _buildChoice.Design == design.Name)
                        designAvailable = design.Obstacle == null;
                bool selectedSetup = _buildChoice.ShowRoverSetup;
                bool setup = selectedSetup;
                if (selectedSetup)
                {
                    ImGui.PushStyleColor(ImGuiCol.FrameBg, Active);
                    ImGui.PushStyleColor(ImGuiCol.Text, Gold);
                }
                bool changed = ImGui.Checkbox("Show rover setup and forward arrow"u8, ref setup);
                if (selectedSetup) ImGui.PopStyleColor(2);
                if (changed)
                    _buildChoice = _buildChoice with { ShowRoverSetup = setup };
                if (ImGui.IsItemVisible()) BuildSetupCentre = ItemCentre(viewport);
            }
            ImGui.Separator();
            bool canOpen = _buildChoice.Valid && selectedSiteAvailable && designAvailable;
            if (!canOpen) ImGui.BeginDisabled();
            if (canOpen)
            {
                ImGui.PushStyleColor(ImGuiCol.Button, Active);
                ImGui.PushStyleColor(ImGuiCol.Text, Gold);
            }
            bool openEditor = ImGui.Button(" OPEN EDITOR "u8);
            if (canOpen) ImGui.PopStyleColor(2);
            if (openEditor)
            {
                _buildPending = (_buildChoice, _buildRoster, _buildWorld);
                ImGui.CloseCurrentPopup();
            }
            if (!canOpen) ImGui.EndDisabled();
            if (ImGui.IsItemVisible()) BuildOpenCentre = ItemCentre(viewport);
            ImGui.SameLine(0, .6f * em);
            if (ImGui.Button(" Cancel "u8)) ImGui.CloseCurrentPopup();
            if (ImGui.IsItemVisible()) BuildCancelCentre = ItemCentre(viewport);
        }
        finally
        {
            if (open) ImGui.EndPopup();
            PopHudControlPalette();
            ImGui.PopStyleVar(5);
            ImGui.PopFont();
        }
    }

    private static void DrawBuildOptions(ImGuiViewportPtr viewport, float em, bool hasSite, SiteFrame site)
    {
        ImGui.SeparatorText("Launch site"u8);
        foreach (BuildSite destination in BuildSites)
        {
            if (!_buildChoice.Rover && destination == BuildSite.ProvingGrounds) continue;
            string key = EditorVisit.Landmark(destination);
            bool available = hasSite && site.Body.GetLocation(key) != null;
            if (!available) ImGui.BeginDisabled();
            ImGui.PushID((int)destination);
            if (BuildSelectable(LaunchLocations.DisplayName(key) ?? key, _buildChoice.Site == destination, em))
                _buildChoice = _buildChoice with { Site = destination };
            if (destination == BuildSite.Shed && ImGui.IsItemHovered())
                ImGui.SetTooltip("Launch onto the platform at its current position. It stops if rolling."u8);
            ImGui.PopID();
            if (!available) ImGui.EndDisabled();
            TraceChoice(viewport, destination switch
            {
                BuildSite.Shed => "shed",
                BuildSite.LaunchPad => "launchPad",
                _ => "proving",
            });
        }
        ImGui.TextDisabled("Other sites in the native editor."u8);
        ImGui.SeparatorText("Design"u8);
        DrawSource(viewport, em, BuildSource.Blank, "Blank craft"u8, "blank");
        DrawSource(viewport, em, BuildSource.SavedDesign, "Saved design (Vehicle Saves)"u8, "saved");
        if (!_buildChoice.Rover) return;
        if (_buildDesigns.Count > 0) ImGui.TextDisabled("Ready-made rovers"u8);
        foreach (var design in _buildDesigns)
        {
            if (design.Obstacle != null) ImGui.BeginDisabled();
            ImGui.PushID(design.Name);
            bool selected = _buildChoice.Source == BuildSource.ReadyMadeRover && _buildChoice.Design == design.Name;
            if (BuildSelectable(design.Label ?? design.Name, selected, em))
                _buildChoice = _buildChoice with { Source = BuildSource.ReadyMadeRover, Design = design.Name };
            ImGui.PopID();
            if (design.Obstacle != null)
            {
                if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled)) ImGui.SetTooltip(design.Obstacle);
                ImGui.EndDisabled();
            }
            TraceChoice(viewport, design.Name);
        }
        ImGui.TextWrapped("Loading a ready-made rover replaces the current assembly. Use editor Undo to restore it."u8);
    }

    private static void DrawSource(ImGuiViewportPtr viewport, float em, BuildSource source, ImString label, string key)
    {
        if (BuildSelectable(label, _buildChoice.Source == source, em))
            _buildChoice = _buildChoice with { Source = source, Design = null };
        TraceChoice(viewport, key);
    }

    private static bool BuildSelectable(ImString label, bool selected, float em)
    {
        if (selected) ImGui.PushStyleColor(ImGuiCol.Text, Gold);
        bool clicked = ImGui.Selectable(label, selected, ImGuiSelectableFlags.NoAutoClosePopups, new float2(0, 1.2f * em));
        if (selected) ImGui.PopStyleColor();
        return clicked;
    }

    private static void TraceChoice(ImGuiViewportPtr viewport, string key)
    {
        if (!ImGui.IsItemVisible()) return;
        var centre = ItemCentre(viewport);
        var top = ImGui.GetWindowPos() - viewport.Pos;
        if (centre.Y >= top.Y && centre.Y < top.Y + ImGui.GetWindowSize().Y) BuildPoints[key] = centre;
    }

    private static float2 ItemCentre(ImGuiViewportPtr viewport) => (ImGui.GetItemRectMin() + ImGui.GetItemRectMax()) / 2 - viewport.Pos;
}
