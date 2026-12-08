// Source-shared into a mod by harness/sdk/AgentHooks.props; compiled as an internal type of that mod, so the mod
// references neither the harness nor any harness DLL and ships nothing extra. Players without the harness never
// see it run.
using System;

namespace AgentHooks;

/// <summary>
/// Marks a static method as a command of the in-game test harness (harness/docs/BRIDGE.md, "Commands from other
/// mods"). The harness's bridge finds these by the attribute's simple name, <c>AgentCommandAttribute</c>, in every
/// loaded assembly, and calls them on the game's main thread.
/// </summary>
/// <remarks>
/// The method is static, takes nothing or one <see cref="string"/> (the call's parameters as JSON text), and returns
/// anything: a string holding JSON is passed through as JSON, any other value is serialised. Throw an
/// <see cref="ArgumentException"/> for bad parameters (the caller sees <c>invalid_params</c>); any other exception
/// is reported as <c>failed</c>. Name commands <c>&lt;mod&gt;.&lt;verb&gt;</c>, e.g. <c>skyfawkes.state</c>.
/// </remarks>
[AttributeUsage(AttributeTargets.Method)]
internal sealed class AgentCommandAttribute(string name) : Attribute
{
    /// <summary>Dotted name, the mod's prefix first.</summary>
    public string Name { get; } = name;

    /// <summary>One or two sentences: what the command does and what it returns.</summary>
    public string Summary { get; set; } = string.Empty;

    /// <summary>One entry per parameter: <c>name:type - meaning</c> (append <c>!</c> to the type when required).</summary>
    public string[] Params { get; set; } = [];
}
