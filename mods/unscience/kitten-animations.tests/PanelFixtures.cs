using System.Collections.Generic;
using System.Reflection;
using KSA;

namespace MeowSci.KsaAbstractions
{
    public interface ISubmod { }
    public static class ReflectionHelpers
    {
        public static object? GetFieldValue(object target, string name) => target.GetType()
            .GetField(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)?.GetValue(target);
    }
}
namespace MeowSci.KittenAnimationsLib
{
    public sealed class AnimationEntry
    {
        public required string Label { get; init; }
        public required string Source { get; init; }
        public required IAnimation Animation { get; init; }
    }
    public sealed class AnimationGroup { public List<AnimationEntry> Entries = new(); }
    public sealed class KittenAnimationCatalog
    {
        public List<AnimationGroup> Groups = new();
        public List<string> UnresolvedFields = new();
        public static KittenAnimationCatalog Build(CharacterAvatar avatar, KittenRenderable renderable) => new()
        {
            Groups = new() { new() { Entries = new() { new()
                { Label = "Walk", Source = "walk", Animation = renderable.Clip } } } },
        };
    }
}
