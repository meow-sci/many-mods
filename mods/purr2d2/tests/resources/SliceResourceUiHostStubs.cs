using Brutal.ImGuiApi;
using Purr2D2.Core;
using Purr2D2.Rendering;

namespace Brutal.ImGuiApi
{
    public enum ImGuiSliderFlags { None = 0, AlwaysClamp = 0x600 }

    public static class ImGui
    {
        internal static readonly HashSet<string> Clicks = [];
        internal static readonly Dictionary<string, int> SliderChanges = [];
        internal static readonly Dictionary<string, bool> CheckboxChanges = [];
        internal static readonly List<string> Text = [];
        private static readonly Stack<bool> Disabled = new();
        public static bool DragInt(string label, ref int value, float speed, int min, int max,
            string format = "%d", ImGuiSliderFlags flags = ImGuiSliderFlags.None)
        {
            if (!SliderChanges.Remove(label, out var changed)) return false;
            value = Math.Clamp(changed, min, max); return true;
        }
        public static bool Button(string label) => Clicks.Remove(label) && !Disabled.Contains(true);
        public static bool Checkbox(string label, ref bool value)
        {
            if (!CheckboxChanges.Remove(label, out var changed)) return false;
            value = changed; return true;
        }
        public static void TextWrapped(string text) => Text.Add(text);
        public static void TextDisabled(string text) => Text.Add(text);
        public static void BeginDisabled(bool disabled) => Disabled.Push(disabled);
        public static void EndDisabled() => Disabled.Pop();
        public static void EndTable() { }
        public static void SameLine() { }
        internal static void Reset()
        { Clicks.Clear(); SliderChanges.Clear(); CheckboxChanges.Clear(); Text.Clear(); Disabled.Clear(); }
        internal static bool Balanced => Disabled.Count == 0;
    }
}

namespace Purr2D2.Rendering
{
    // The UI consumes immutable snapshots; no live rendering or native-world access enters this harness.
    internal readonly record struct SliceResourceUsage(uint VertexBytesUsed, uint VertexBytesCapacity,
        uint IndexBytesUsed, uint IndexBytesCapacity, int RuntimeTemplateCount, int PreparedCacheCount,
        int FailedPreparationCount, int HotCapCount, int ActiveUploadJobs, uint ReclaimableVertexBytes, uint ReclaimableIndexBytes,
        long ReclaimedVertexBytes, long ReclaimedIndexBytes, bool GrowthEnabled = true,
        uint VertexBytesMaximum = 0, uint IndexBytesMaximum = 0, ulong GlobalVertexBufferBytes = 0,
        ulong GlobalIndexBufferBytes = 0, int GrowthCount = 0, bool GrowthPending = false,
        string GrowthStatus = "Not initialized");
}

namespace Purr2D2.Runtime
{
    internal sealed partial class SaberRuntime
    {
        private readonly SaberSettings _settings = new();
        private SliceResourceUsage _sliceResourceUsage;
        private int _sliceResourceVehicleCount, _sliceResourceDebrisCount;
        private string _sliceResourceStatus = "";
        private bool CanMaintainSliceResources = true;
        private int _appliedSettings, _cacheClears, _debrisClears, _pieceDeletions;
        private bool _confirmPieceDeletion;
        private string _savedPieceStatus = "";
        private Purr2D2.Persistence.SlicePieceUsage _pieces;
        private Purr2D2.Persistence.SlicePieceUsage SavedPieceUsage() => _pieces;
        private void DeleteSavedPieces() { _pieceDeletions++; _pieces = default; }
        private void ApplySliceResourceSettings() => _appliedSettings++;
        private void QueueSliceCacheClear() => _cacheClears++;
        private void QueueSliceDebrisClear() => _debrisClears++;
        // Stand-ins for SaberRuntime.ConsoleUi.cs: rows feed the stub ImGui under their "##id", text lands in Text.
        private enum UiButton { Normal, Primary, Positive, Danger }
        private static void Gap() { }
        private static void Section(string title, bool first = false) => ImGui.Text.Add("# " + title);
        private static void Hint(string text) => ImGui.TextWrapped(text);
        private static void Readout(string label, string value, string? tip = null) => ImGui.Text.Add(label + ": " + value);
        private static bool DragIntRow(string label, string id, ref int value, int min, int max, float speed = 1,
            string unit = "", string? tip = null) => ImGui.DragInt("##" + id, ref value, speed, min, max);
        private static bool CheckboxRow(string label, string id, ref bool value, string? tip = null) =>
            ImGui.Checkbox("##" + id, ref value);
        private static float ButtonColumn(int columns) => 1;
        private static bool ConsoleButton(string label, float width, UiButton kind = UiButton.Normal) => ImGui.Button(label);
        private static void ButtonGap() { }
    }
}
