using System;
using Brutal.ImGuiApi;
using Brutal.Numerics;
using MeowSci.KsaAbstractions;
using MeowSci.Ui;

namespace MeowSci.FreeFallinLib;

public sealed partial class FreeFallinSubmod : ISubmod
{
    public string Name => "Free Fallin - Parachute Customizer";
    public string Tooltip => "Customize the texture, tint, roughness, metallicness, and AO of every parachute canopy.";

    private readonly PngFileBrowser _browser = new("free_fallin", "Import Parachute PNG");
    private string[] _textures = Array.Empty<string>();
    private int _selectedTexture = -1;
    private int _textureMode;
    private float4 _tint = float4.One;
    private float _brightness = 1f;
    private float _decalScale = 0.45f;
    private float _fullCanopyRotation;
    private bool _useStockPbrMap = true;
    private float _ambientOcclusion = 1f;
    private float _roughness = 1f;
    private float _metallic = 1f;
    private string _message = "Stock parachute rendering is active.";
    private bool _messageIsError;

    public void Initialize()
    {
        PngLibrary.EnsureDir();
        Rescan();
    }

    public void Update(double dt) { }

    private static readonly string[] TextureModes = { "STOCK", "PANELS", "WHOLE CANOPY", "CENTRE" };
    private static readonly string[] TextureModeHints =
    {
        "The stock pattern, tinted.",
        "The picture repeats on every panel.",
        "One picture across the whole canopy.",
        "The picture in the middle of each stock panel pattern.",
    };
    private readonly ConsoleFilterCombo _texturePicker = new("fallin-texture");

    public void RenderContent()
    {
        ConsoleUi.Section("Canopy", first: true);
        ConsoleUi.ChoiceRow("Pattern", "fallin-mode", TextureModes, ref _textureMode);
        bool stock = _textureMode == (int)CanopyTextureMode.Stock;
        ImGui.BeginDisabled(stock);
        if (_texturePicker.Row("Picture", _textures, _selectedTexture, out int picked,
                _textures.Length == 0 ? "Import a PNG first" : "Select a picture..."))
            _selectedTexture = picked;
        ImGui.EndDisabled();
        if (_textureMode == (int)CanopyTextureMode.CenterDecal)
            ConsoleUi.DragRow("Picture size", "fallin-decal-size", ref _decalScale, 0.05f, 1f, 0.01f, tip: "Of the stock pattern's size.");
        else if (_textureMode == (int)CanopyTextureMode.FullCanopy)
            ConsoleUi.DragRow("Rotation", "fallin-rotation", ref _fullCanopyRotation, -180f, 180f, 1f, 0, " deg");
        ConsoleUi.Hint(TextureModeHints[_textureMode]);

        ConsoleUi.Gap();
        var tint = new float3(_tint.X, _tint.Y, _tint.Z);
        if (ConsoleUi.ColorRow("Tint", "fallin-tint", ref tint)) _tint = new float4(tint.X, tint.Y, tint.Z, _tint.W);
        ConsoleUi.DragRow("Brightness", "fallin-brightness", ref _brightness, 0f, 4f, 0.01f, 2, " x");

        ConsoleUi.Gap();
        float width = ConsoleUi.ButtonColumn(2);
        if (ConsoleUi.Button("IMPORT PNG...", width, id: "fallin-import")) _browser.Open();
        ConsoleUi.SameLine();
        if (ConsoleUi.Button("RESCAN PNGS", width, id: "fallin-rescan", tip: PngLibrary.PngsDir)) Rescan();

        RenderPbrSection();

        ConsoleUi.Section("Every parachute");
        width = ConsoleUi.ButtonColumn(3);
        if (ConsoleUi.Button("RESTORE STOCK", width, ConsoleButton.Danger, "fallin-restore"))
        {
            FreeFallinPatches.RestoreStock();
            _message = "Stock parachute rendering restored.";
            _messageIsError = false;
        }
        ConsoleUi.SameLine();
        if (ConsoleUi.Button("RESET THESE SETTINGS", width, id: "fallin-reset")) ResetControls();
        ConsoleUi.SameLine();
        if (ConsoleUi.Button("APPLY", width, ConsoleButton.Primary, "fallin-apply", tip: "To every canopy, also the ones that open later.")) Apply();
        ConsoleUi.Message(_message, _messageIsError);
    }

    public void RenderFloatingWindows() => _browser.Render(Import);

    public void Dispose() => FreeFallinPatches.RestoreStock();

    private void RenderPbrSection()
    {
        ConsoleUi.Section("Material");
        ConsoleUi.CheckboxRow("Keep the stock weave", "fallin-stock-pbr", ref _useStockPbrMap,
            "On, the values multiply the stock material. Off, they replace it with one even material.");
        float max = _useStockPbrMap ? 4f : 1f;
        string unit = _useStockPbrMap ? " x" : "";
        ConsoleUi.DragRow("Ambient occlusion", "fallin-occlusion", ref _ambientOcclusion, 0f, max, .01f, 2, unit);
        ConsoleUi.DragRow("Roughness", "fallin-roughness", ref _roughness, 0f, max, .01f, 2, unit);
        ConsoleUi.DragRow("Metallic", "fallin-metallic", ref _metallic, 0f, max, .01f, 2, unit,
            _useStockPbrMap ? "The stock cloth is not metal at all, so this does nothing unless the weave is off." : null);
    }

    /// <summary>The panel's status line.</summary>
    internal string Message => _message;

    /// <summary>The panel's texture-mode radio, texture list, tint and Apply button in one call (harness
    /// <c>unscience.freeFallin</c>): rescans the PNG library, selects <paramref name="texture"/> when given,
    /// then applies exactly as the button does. Returns the status line.</summary>
    internal string ApplyFromAgent(CanopyTextureMode mode, string? texture, float4? tint)
    {
        Rescan();
        _textureMode = (int)mode;
        if (texture != null)
        {
            _selectedTexture = Array.IndexOf(_textures, texture);
            if (_selectedTexture < 0)
                throw new ArgumentException($"no PNG '{texture}' in {PngLibrary.PngsDir} (have: {string.Join(", ", _textures)})");
        }
        if (tint is { } t) _tint = t;
        Apply();
        return _message;
    }

    private void Apply()
    {
        try
        {
            string? texture = _selectedTexture >= 0 && _selectedTexture < _textures.Length ? _textures[_selectedTexture] : null;
            CanopyMaterialController.Apply(new CanopyMaterialSettings
            {
                TextureMode = (CanopyTextureMode)_textureMode,
                TextureName = texture,
                Tint = _tint,
                Brightness = Math.Clamp(_brightness, 0f, 4f),
                DecalScale = Math.Clamp(_decalScale, .05f, 1f),
                FullCanopyRotationDegrees = Math.Clamp(_fullCanopyRotation, -180f, 180f),
                UseStockPbrMap = _useStockPbrMap,
                AmbientOcclusion = Math.Clamp(_ambientOcclusion, 0f, _useStockPbrMap ? 4f : 1f),
                Roughness = Math.Clamp(_roughness, 0f, _useStockPbrMap ? 4f : 1f),
                Metallic = Math.Clamp(_metallic, 0f, _useStockPbrMap ? 4f : 1f)
            });
            _message = "Applied globally. Deploy a parachute to preview it.";
            _messageIsError = false;
        }
        catch (Exception ex)
        {
            _message = ex.Message;
            _messageIsError = true;
            Console.WriteLine($"free-fallin: apply failed: {ex.Message}");
        }
    }

    private void Import(string imported)
    {
        Rescan();
        _selectedTexture = Array.FindIndex(_textures, name => string.Equals(name, imported, StringComparison.OrdinalIgnoreCase));
        _message = $"Imported {imported} into the shared PNG library.";
        _messageIsError = false;
    }

    private void Rescan()
    {
        string? selected = _selectedTexture >= 0 && _selectedTexture < _textures.Length ? _textures[_selectedTexture] : null;
        _textures = PngLibrary.Scan();
        _selectedTexture = selected == null ? (_textures.Length > 0 ? 0 : -1) : Array.FindIndex(_textures,
            name => string.Equals(name, selected, StringComparison.OrdinalIgnoreCase));
        if (_selectedTexture < 0 && _textures.Length > 0) _selectedTexture = 0;
    }

    private void ResetControls()
    {
        _textureMode = 0; _tint = float4.One; _brightness = 1f; _decalScale = .45f; _fullCanopyRotation = 0f;
        _useStockPbrMap = true; _ambientOcclusion = 1f; _roughness = 1f; _metallic = 1f;
    }
}
