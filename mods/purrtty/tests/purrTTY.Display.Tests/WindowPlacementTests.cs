using Brutal.Numerics;
using NUnit.Framework;
using purrTTY.Display.Ghostty;

namespace purrTTY.Display.Tests;

/// <summary>
/// Pins where purrTTY puts a 2D terminal window: always inside the game window's work area, so
/// ImGui never moves it into a platform window of its own (the ImGui-bound caller is
/// <see cref="TerminalWindow"/>; the in-game check is the harness's <c>purrtty.state</c>
/// <c>inMainViewport</c>).
/// </summary>
[TestFixture]
public sealed class WindowPlacementTests
{
    private static readonly float2 Origin = new(0f, 0f);

    private static void AssertInside((float2 Pos, float2 Size) r, float2 workPos, float2 workSize)
    {
        Assert.That(r.Pos.X, Is.GreaterThanOrEqualTo(workPos.X));
        Assert.That(r.Pos.Y, Is.GreaterThanOrEqualTo(workPos.Y));
        Assert.That(r.Pos.X + r.Size.X, Is.LessThanOrEqualTo(workPos.X + workSize.X));
        Assert.That(r.Pos.Y + r.Size.Y, Is.LessThanOrEqualTo(workPos.Y + workSize.Y));
    }

    [Test]
    public void Default_Is_880x520_At_60_60_In_A_Large_Game_Window()
    {
        var r = WindowPlacement.Default(Origin, new float2(1920f, 1080f));
        Assert.That(r.Pos, Is.EqualTo(new float2(60f, 60f)));
        Assert.That(r.Size, Is.EqualTo(new float2(880f, 520f)));
    }

    [Test]
    public void Default_Stays_Inside_A_960x540_Game_Window()
    {
        // The harness's low profile: 880 × 520 at (60, 60) would end at y 580 and pop out.
        var work = new float2(960f, 540f);
        var r = WindowPlacement.Default(Origin, work);
        AssertInside(r, Origin, work);
        Assert.That(r.Size, Is.EqualTo(new float2(880f, 520f)), "it moves before it shrinks");
        Assert.That(r.Pos, Is.EqualTo(new float2(60f, 20f)));
    }

    [Test]
    public void Default_Shrinks_In_A_Game_Window_Smaller_Than_It()
    {
        var work = new float2(640f, 360f);
        var r = WindowPlacement.Default(Origin, work);
        AssertInside(r, Origin, work);
        Assert.That(r.Size, Is.EqualTo(work));
    }

    [Test]
    public void Centred_Takes_The_Fraction_Of_The_Work_Area()
    {
        var workPos = new float2(0f, 26f);
        var work = new float2(1920f, 1054f);
        var r = WindowPlacement.Centred(0.8f, workPos, work);
        Assert.That(r.Size, Is.EqualTo(new float2(1536f, 843f)));
        Assert.That(r.Pos, Is.EqualTo(new float2(192f, 131f)));
        AssertInside(r, workPos, work);
    }

    [Test]
    public void Centred_Follows_The_Game_Window_Down_To_Small_Sizes()
    {
        foreach (var work in new[] { new float2(960f, 540f), new float2(640f, 360f), new float2(80f, 40f) })
        {
            var r = WindowPlacement.Centred(0.8f, Origin, work);
            AssertInside(r, Origin, work);
        }
    }

    [Test]
    public void Centred_Clamps_The_Fraction()
    {
        var work = new float2(1000f, 500f);
        Assert.That(WindowPlacement.Centred(3f, Origin, work).Size, Is.EqualTo(work));
        Assert.That(WindowPlacement.Centred(0f, Origin, work).Size, Is.EqualTo(new float2(200f, 100f)));
    }

    [Test]
    public void Clamp_Pulls_A_Cascaded_Window_Back_Inside()
    {
        // A copy of a full-size window, 40 px down and right of it.
        var work = new float2(960f, 540f);
        var r = WindowPlacement.Clamp(new float2(40f, 40f), work, Origin, work);
        Assert.That(r, Is.EqualTo((Origin, work)));
    }

    [Test]
    public void Unknown_Work_Area_Leaves_Geometry_Alone()
    {
        var pos = new float2(5000f, 5000f);
        var size = new float2(10f, 10f);
        Assert.That(WindowPlacement.Clamp(pos, size, Origin, new float2(0f, 0f)), Is.EqualTo((pos, size)));
    }
}
