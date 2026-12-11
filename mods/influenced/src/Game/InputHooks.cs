using System;
using System.Reflection;
using Brutal.GlfwApi;
using HarmonyLib;
using KSA;
using MeowSci.Influenced.Core;
using RenderCore.Input;

namespace MeowSci.Influenced.Game;

/// <summary>
/// Input while placing a logo: W/A/S/D/Q/E change the logo's pose instead of steering the vessel, Esc
/// leaves place mode, and a left click in the world places the logo instead of picking a part.
/// </summary>
/// <remarks>
/// <para>Keys: a prefix on <c>GameSettings.OnKeyAll</c>, the first thing <c>Program.OnKey</c> asks before
/// it dispatches a key to the camera, editor or flight controller; returning true there stops the key.
/// Only presses and repeats are taken: a release always passes, so a key held down before place mode
/// began is still released for the flight controller (which steers from key-down flags).</para>
/// <para>Mouse: a prefix on the internal <c>PartPicking.OnMouseButton</c>, which <c>Program.OnMouseButton</c>
/// asks before part picking, the vehicle editor and flight input; <c>Consumed</c> ends the click there. ImGui still
/// sees the click (its backend has its own callback), which is how place mode reads it. The release of a press
/// taken there is taken too, though place mode has ended by then: the editor picks a part up on the release.</para>
/// </remarks>
internal static class InputHooks
{
    /// <summary>Set by the runtime: true while place mode is on.</summary>
    public static Func<bool>? IsPlacing;

    /// <summary>Set by the runtime: a placement key was pressed.</summary>
    public static Action<PlacementKey>? OnPlacementKey;

    /// <summary>Set by the runtime: Esc was pressed in place mode.</summary>
    public static Action? OnCancel;

    // Esc cancels on press; its release must not then reach the game (which opens its menu on Esc).
    private static bool _swallowEscapeRelease;

    // A placing click ends place mode on its press (ImGui sees it a frame later), so the release arrives with place
    // mode already off. It must not reach the game either: the vehicle editor acts on the RELEASE, picking up the
    // part under the cursor, which takes it off the craft and with it the logo just placed.
    private static bool _swallowLeftRelease;

    private static MethodInfo? _keyTarget, _keyPrefix, _mouseTarget, _mousePrefix;

    public static void Apply(Harmony harmony)
    {
        _keyTarget = AccessTools.Method(typeof(GameSettings), nameof(GameSettings.OnKeyAll))
                     ?? throw new MissingMethodException(nameof(GameSettings), nameof(GameSettings.OnKeyAll));
        _keyPrefix = AccessTools.Method(typeof(InputHooks), nameof(BeforeKey))!;
        harmony.Patch(_keyTarget, prefix: new HarmonyMethod(_keyPrefix));

        _mouseTarget = AccessTools.Method(typeof(PartPicking), "OnMouseButton",
            new[] { typeof(GlfwMouseButton), typeof(GlfwButtonAction) });
        if (_mouseTarget != null)
        {
            _mousePrefix = AccessTools.Method(typeof(InputHooks), nameof(BeforeMouseButton))!;
            harmony.Patch(_mouseTarget, prefix: new HarmonyMethod(_mousePrefix));
        }
        else
            Console.WriteLine("influenced: PartPicking.OnMouseButton not found; a placing click may also pick a part");
    }

    public static void Remove(Harmony harmony)
    {
        if (_keyTarget != null && _keyPrefix != null) harmony.Unpatch(_keyTarget, _keyPrefix);
        if (_mouseTarget != null && _mousePrefix != null) harmony.Unpatch(_mouseTarget, _mousePrefix);
        _keyTarget = _keyPrefix = _mouseTarget = _mousePrefix = null;
    }

    /// <summary>The placement key for a GLFW key, if it is one.</summary>
    public static PlacementKey? Map(GlfwKey key) => key switch
    {
        GlfwKey.A => PlacementKey.RotateLeft,
        GlfwKey.D => PlacementKey.RotateRight,
        GlfwKey.W => PlacementKey.FlipVertical,
        GlfwKey.S => PlacementKey.FlipHorizontal,
        GlfwKey.Q => PlacementKey.Shrink,
        GlfwKey.E => PlacementKey.Grow,
        GlfwKey.R => PlacementKey.ToggleWrap,
        _ => null,
    };

    private static bool BeforeKey(GlfwKeyEvent keyEvent, ref bool __result)
    {
        try
        {
            if (keyEvent.IsMouse)
                return true;
            if (keyEvent.Key == GlfwKey.Escape && keyEvent.Action == GlfwKeyAction.Release && _swallowEscapeRelease)
            {
                _swallowEscapeRelease = false;
                __result = true;
                return false;
            }
            if (IsPlacing?.Invoke() != true || keyEvent.Action == GlfwKeyAction.Release)
                return true;
            // A text field keeps its keys (e.g. typing a brand name while place mode is on).
            if (Brutal.ImGuiApi.ImGui.GetIO().WantTextInput)
                return true;
            if (keyEvent.Key == GlfwKey.Escape)
            {
                if (keyEvent.Action == GlfwKeyAction.Press)
                {
                    _swallowEscapeRelease = true;
                    OnCancel?.Invoke();
                }
                __result = true;
                return false;
            }
            if (Map(keyEvent.Key) is { } placementKey)
            {
                OnPlacementKey?.Invoke(placementKey);
                __result = true;
                return false;
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"influenced: key hook: {ex.Message}");
        }
        return true;
    }

    private static bool BeforeMouseButton(GlfwMouseButton button, GlfwButtonAction action, ref PartPickInput __result)
    {
        if (button != GlfwMouseButton.Left)
            return true;
        if (action == GlfwButtonAction.Release && _swallowLeftRelease)
        {
            _swallowLeftRelease = false;
            __result = PartPickInput.Consumed;
            return false;
        }
        if (IsPlacing?.Invoke() != true)
        {
            // A new press outside place mode: any release still owed (one lost to a focus change) is not this one's.
            if (action == GlfwButtonAction.Press)
                _swallowLeftRelease = false;
            return true;
        }
        // Over an ImGui window the click belongs to the window (Program checks that before asking us).
        if (action == GlfwButtonAction.Press)
            _swallowLeftRelease = true;
        __result = PartPickInput.Consumed;
        return false;
    }
}
