using HarmonyLib;
using Brutal.GlfwApi;
using Brutal.ImGuiApi;
using KSA;
using purrTTY.Display.Ghostty;
using purrTTY.GameMod;
using purrTTY.GameMod.InWorld;
using purrTTY.GameMod.Patches;
using purrTTY.GameMod.InWorld.Patches;
using purrTTY.GameMod.Kfs;
using purrTTY.Kfs;
using purrTTY.Kfs.Commands;
using purrTTY.Kfs.Game;
using purrTTY.Logging;
using RenderCore.Input;

internal static class Patcher
{
  private static Harmony? m_harmony;

  // Each Harmony patch is applied independently with its own try/catch so one
  // drifted target (a KSA/Brutal API rename, an IL reshuffle) can never abort
  // the whole mod — the old PatchAll path threw on the first failure and took
  // InitializeTerminal() down with it. Patches are classified by impact:
  //   required — input gating / typing guard; a failure degrades core function.
  //   optional — menu fallback + console capture; a failure leaves the mod usable.
  private static readonly Type[] s_requiredPatches =
  {
    typeof(Patch01),
    typeof(Patch03_HotkeyGuard),
    typeof(Patch04_MouseBindingGate),
  };

  private static readonly Type[] s_optionalPatches =
  {
    typeof(Patch02),
    typeof(ConsoleWindowPrintPatch),
    // In-world quad draw injection (no-op unless the in-world feature is active).
    typeof(RenderTranslucencyPassPatch),
    // The main view's panels draw after bloom when this applies (see GizmoPassPatch).
    typeof(GizmoPassPatch),
    // In-world click-to-focus and typing every frame, also with the game UI hidden (F2).
    typeof(InWorldInputPatch),
    // Flat Terminal status light: red instead of dark when switched off.
    typeof(StatusLightPatch),
    // The frame's upkeep inside the game profiler's frame (else OnAfterFrame runs it, unprofiled).
    typeof(PostRenderPatch),
    // kFS language server: keeps `kfs` errors single in the console while its output tee is in place (R17).
    typeof(KfsErrorEchoPatch),
  };

  public static void patch()
  {
    // Recreate the instance if a previous unload() nulled it: a StarMap reload
    // without an ALC unload reuses these static types, and `null?.Patch…` would
    // make patch() a silent no-op (no input gating, no menu, no capture).
    var harmony = m_harmony ??= new Harmony("purrTTY");

    foreach (var type in s_requiredPatches)
    {
      ApplyPatch(harmony, type, required: true);
    }

    foreach (var type in s_optionalPatches)
    {
      ApplyPatch(harmony, type, required: false);
    }

    // After the terminal's own patches, on its own: the kFS extension (purrTTY.Kfs) is
    // all-or-nothing and never throws, and nothing here may ever affect the terminal.
    InstallKfs(harmony);

    // The `purr` console command for as long as the mod is loaded, whether or not the extension
    // installed (verbs that need it refuse with the reason; purr nvim, purr lsp work regardless).
    RegisterPurrCommand();
  }

  private static void RegisterPurrCommand()
  {
    try
    {
      PurrCommandState state = PurrConsole.Register(new KsaConsoleHost(), out string message);
      if (state == PurrCommandState.Failed)
      {
        ModLog.Log.Warning($"purrTTY: the purr console command is not registered ({message}); the purrTTY menu still runs its verbs");
      }
    }
    catch (Exception ex)
    {
      ModLog.Log.Warning($"purrTTY: registering the purr console command failed ({ex.Message})");
    }
  }

  /// <summary>
  /// Installs the kFS extension (x_ services for lights and part animations) unless
  /// <c>kfs.toml</c> switches it off. <see cref="KfsExtension.Install"/> logs its own one status
  /// line (<c>purrTTY kFS extension: active — … , game back end</c> or <c>… disabled — reason</c>).
  /// </summary>
  private static void InstallKfs(Harmony harmony)
  {
    try
    {
      KfsConfig config = KfsConfig.Load();
      KfsExtension.Install(harmony, new KfsExtensionOptions { Enabled = config.Enabled }, KsaGameServices.Create());
    }
    catch (Exception ex)
    {
      ModLog.Log.Error($"purrTTY kFS extension: install failed ({ex.GetType().Name}: {ex.Message}); the terminal is unaffected");
    }
  }

  private static void ApplyPatch(Harmony harmony, Type type, bool required)
  {
    try
    {
      harmony.CreateClassProcessor(type).Patch();
      if (type == typeof(InWorldInputPatch))
      {
        InWorldInputPatch.MarkApplied();
      }
      if (type == typeof(GizmoPassPatch))
      {
        if (GizmoPassPatch.HasForeignSkippingPrefix(harmony.Id, out string owners))
        {
          // Another prefix can skip GizmoPass.Run (and ours with it): keep drawing the main view
          // in the translucency pass instead (see GizmoPassPatch).
          harmony.Unpatch(AccessTools.Method(typeof(GizmoPass), nameof(GizmoPass.Run)), HarmonyPatchType.Prefix, harmony.Id);
          ModLog.Log.Info($"purrTTY: in-world panels draw before bloom: GizmoPass.Run can be skipped by '{owners}'");
        }
        else
        {
          GizmoPassPatch.MarkApplied();
        }
      }
    }
    catch (Exception ex)
    {
      string severity = required ? "REQUIRED" : "optional";
      string consequence = required
        ? "terminal input gating may be degraded; the terminal will still initialize"
        : "the mod remains usable without it";
      ModLog.Log.Error(
        $"purrTTY: {severity} Harmony patch '{type.Name}' failed to apply ({consequence}): {ex.Message}");
    }
  }

  public static void unload()
  {
    // The kFS extension first, while its patches are still in place: it stops its pump and
    // dispatch fallback, restores private light templates, removes its own hooks (only those)
    // and its header, and unbinds every vehicle. UnpatchAll below is the backstop for its hooks,
    // which share this Harmony id.
    try
    {
      KfsExtension.Uninstall();
    }
    catch (Exception ex)
    {
      ModLog.Log.Error($"purrTTY kFS extension: uninstall failed ({ex.GetType().Name}: {ex.Message})");
    }

    // The mod's own `purr` registration, after the uninstall (which leaves it in place).
    try
    {
      PurrConsole.Unregister();
    }
    catch (Exception ex)
    {
      ModLog.Log.Error($"purrTTY: removing the purr console command failed ({ex.Message})");
    }

    m_harmony?.UnpatchAll("purrTTY");
    m_harmony = null;

    // Statics survive a StarMap reload without an ALC unload (same reason
    // m_harmony is recreated lazily above), so cached environment probes must
    // be re-evaluated by the next patch() — the mod set may have changed — and
    // the held-key model must not carry stale entries across a reload.
    Patch02.Reset();
    Patch01.Reset();
    Patch04_MouseBindingGate.Reset();
    GizmoPassPatch.Reset();
    InWorldInputPatch.Reset();
    purrTTY.GameMod.InWorld.Display.KsaSceneOutput.Reset();
  }
}

/// <summary>
/// Draws the fallback "purrTTY" game menu via the <c>DrawProgramMenusHook()</c>
/// extension point KSA calls at the end of its menu bar (right after the View
/// menu), used only when the ModMenu companion mod is absent. A postfix on that
/// empty public hook replaces the previous fragile IL transpiler — no opcode
/// pattern matching to drift.
/// </summary>
[HarmonyPatch(typeof(KSA.Program), nameof(KSA.Program.DrawProgramMenusHook))]
static class Patch02
{
  private static bool? s_isModMenuEnabled;

  /// <summary>Drops the cached ModMenu-presence probe (called on unload; see Patcher.unload).</summary>
  internal static void Reset() => s_isModMenuEnabled = null;

  [HarmonyPostfix]
  public static void Postfix()
  {
    if (IsModMenuEnabled())
    {
      return;
    }

    if (ImGuiHelper.BeginMenu("purrTTY"))
    {
      // Keep the (possibly auto-hidden) menu bar shown while our menu is open.
      // KSA 5402 made IGameViewport.MenuBarInUse read-only; the setter lives on the
      // public IGameViewportLifecycle interface (same call KSA's DrawMenuBar makes).
      ((IGameViewportLifecycle)Program.MainViewport).SetMenuBarInUse(true);

      TerminalMenus.DrawMenuContent();

      ImGui.EndMenu();
    }
  }

  private static bool IsModMenuEnabled()
  {
    return s_isModMenuEnabled ??= ModLibrary.Find("ModMenu") is not null;
  }
}

/// <summary>
/// Blocks game hotkeys (GameSettings.OnKeyAll) whenever an ImGui text input has
/// keyboard focus (e.g. the save-theme name field), so typing does not trigger
/// game key bindings. The in-game console is exempt so it keeps working.
/// </summary>
[HarmonyPatch(typeof(GameSettings), nameof(GameSettings.OnKeyAll))]
static class Patch03_HotkeyGuard
{
  [HarmonyPrefix]
  static bool Prefix(ref bool __result)
  {
    // Program.ConsoleWindow can be unassigned very early in startup; treat a
    // null/closed console as "not open" so a focused text field still suppresses
    // game hotkeys without NREing on the static field.
    bool consoleOpen = Program.ConsoleWindow is { IsOpen: true };
    if (!consoleOpen && (ImGui.GetIO().WantTextInput || InWorldTerminalManager.IsInputFocused || PtyWindow.IsAnyFocused))
    {
      __result = true;
      return false;
    }
    return true;
  }
}

[HarmonyPatch(typeof(KSA.Program))]
class Patch01
{
  // Keys whose PRESS was forwarded to KSA.Program.OnKey (i.e. pressed while no
  // terminal was capturing input). This models the down-state the game believes
  // each key holds, so a RELEASE is forwarded only for a key the game actually
  // saw go down. Same idea as the per-button _appMousePressSent gating in
  // TerminalWindow.Input. Accessed only from Prefix1, which runs on the GLFW
  // poll (tick) thread — no locking needed.
  private static readonly HashSet<GlfwKey> s_gameHeldKeys = new();

  /// <summary>Drops the held-key model (called on unload; statics survive a StarMap reload).</summary>
  internal static void Reset() => s_gameHeldKeys.Clear();

  // The terminal owns the keyboard while a 2D window is focused OR the in-world
  // quad is focused — game keys are gated and routed to a shell in either case.
  // Shared with Patch04_MouseBindingGate so mouse-bound game actions gate identically.
  internal static bool TerminalOwnsKeyboard =>
    GhosttyTerminalController.IsAnyTerminalActive || InWorldTerminalManager.IsInputFocused || PtyWindow.IsAnyFocused;

  [HarmonyPrefix]
  [HarmonyPatch(nameof(KSA.Program.OnKey))]
  static bool Prefix1(GlfwWindow window, GlfwKey key, int scanCode, GlfwKeyAction action, GlfwModifier mods)
  {
    // Gate game key handling while a terminal is capturing input. The naive
    // "swallow press/repeat, always forward release" rule strands held movement
    // keys (camera/vehicle controls stick down) if it swallows a release too —
    // BUT unconditionally forwarding releases leaks KSA's release-triggered
    // toggle hotkeys: ToggleFps/ToggleUi/ToggleThreadProfiler/etc. fire in
    // Program.OnKey's `case GlfwKeyAction.Release` arm, so releasing an F-key
    // typed into a focused terminal toggled game UI even though the press was
    // correctly swallowed.
    //
    // Fix: the game may only see a key event for a key whose PRESS it received.
    // Forward a release/repeat only for a key in s_gameHeldKeys. That still
    // clears a genuinely-held key (its press WAS forwarded before focus moved to
    // the terminal) while never leaking a toggle whose press the terminal ate.
    switch (action)
    {
      case GlfwKeyAction.Press:
        if (TerminalOwnsKeyboard)
        {
          // Terminal owns the keyboard: swallow the press. The game never sees
          // the key go down, so its release stays swallowed too (not tracked).
          return false;
        }
        s_gameHeldKeys.Add(key);
        return true;

      case GlfwKeyAction.Repeat:
        // Only sustain a repeat the game already owns and only while no terminal
        // owns the keyboard; otherwise the terminal owns it.
        return !TerminalOwnsKeyboard && s_gameHeldKeys.Contains(key);

      case GlfwKeyAction.Release:
        // Forward iff the game believes this key is held; remove either way so
        // the held-key model drains as keys come back up.
        return s_gameHeldKeys.Remove(key);

      default:
        return true;
    }
  }
}

/// <summary>
/// Extends <see cref="Patch01"/>'s gate to mouse buttons the player has bound to game
/// actions. KSA 5482 (rev 5449) added mouse-button bindings: <c>Program.OnMouseButton</c>
/// now feeds a bound button straight into the private <c>Program.DispatchKeyEvent</c> —
/// the same action switch <c>Program.OnKey</c> dispatches into — bypassing both the
/// <c>OnKey</c> gate (Patch01) and the <c>OnKeyAll</c> guard (Patch03). Without this,
/// clicking a bound button while a terminal owns the keyboard fires the game action
/// (release-arm toggles, staging, vehicle controls). Keyboard events also flow through
/// <c>DispatchKeyEvent</c>, but Patch01 already gated them at <c>OnKey</c>, so they pass
/// straight through here.
/// <para>
/// Same invariant as Patch01 — the game never sees the release of a press it didn't see —
/// tracked from the other side. Patch01 sits at <c>OnKey</c>'s entry and sees every key
/// press, so it forwards a release iff it forwarded the press. This prefix only sees
/// presses that survived <c>OnMouseButton</c>'s own filters (popups, ImGui mouse
/// capture), so a release with no recorded press is ordinary KSA traffic and must pass.
/// It therefore records the presses it <b>swallowed</b> and swallows exactly their
/// releases: a toggle can't leak after the terminal ate its press (even if focus moves
/// before the button comes up), a button the game saw go down still gets its release (no
/// stuck hold actions), and behaviour is unchanged whenever no terminal owns the keyboard.
/// </para>
/// <para>
/// Swallowing reports "not handled" (<c>__result = false</c>), so <c>OnMouseButton</c>
/// carries on with its ordinary click/camera handling exactly as it did before mouse
/// bindings existed. Kept out of Patch01's class so a drift of this private target can't
/// take the keyboard gate down with it.
/// </para>
/// </summary>
[HarmonyPatch(typeof(KSA.Program), "DispatchKeyEvent")]
static class Patch04_MouseBindingGate
{
  // Mouse buttons whose PRESS this prefix swallowed; their release is swallowed too.
  // Accessed only from the GLFW poll thread (same as Patch01's s_gameHeldKeys).
  private static readonly HashSet<GlfwMouseButton> s_swallowedButtons = new();

  /// <summary>Drops the swallowed-press model (called on unload; statics survive a StarMap reload).</summary>
  internal static void Reset() => s_swallowedButtons.Clear();

  // The original takes `in GlfwKeyEvent keyEvent`; Harmony dereferences a by-ref
  // original argument into a by-value patch parameter (read-only use here).
  [HarmonyPrefix]
  static bool Prefix(GlfwKeyEvent keyEvent, ref bool __result)
  {
    if (!keyEvent.IsMouse)
    {
      return true;
    }

    switch (keyEvent.Action)
    {
      case GlfwKeyAction.Press:
        if (Patch01.TerminalOwnsKeyboard)
        {
          s_swallowedButtons.Add(keyEvent.Button);
          __result = false;
          return false;
        }
        // The game sees this press; drop any stale entry (a swallowed press whose release
        // never reached DispatchKeyEvent, e.g. it came up over an ImGui window) so it
        // can't eat this press's release.
        s_swallowedButtons.Remove(keyEvent.Button);
        return true;

      case GlfwKeyAction.Release:
        if (s_swallowedButtons.Remove(keyEvent.Button))
        {
          __result = false;
          return false;
        }
        return true;

      default:
        return true;
    }
  }
}
