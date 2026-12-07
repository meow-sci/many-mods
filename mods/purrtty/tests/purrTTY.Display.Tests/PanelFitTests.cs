using NUnit.Framework;
using purrTTY.Display.Rendering;

namespace purrTTY.Display.Tests;

/// <summary>
/// Pins how a fixed cols x rows grid sits on an in-world panel: proportions kept, centred, bars on the
/// spare sides, and the mouse mapping through the same fit.
/// </summary>
[TestFixture]
public sealed class PanelFitTests
{
    [Test]
    public void TallerGrid_IsPillarboxed()
    {
        // 80x60 cells of 10x20 px (800x1200) on a 0.28 x 0.23 m panel.
        var fit = PanelFit.Compute(800f, 1200f, 0.28f, 0.23f);
        Assert.That(fit.ScaleY, Is.EqualTo(1f));
        Assert.That(fit.ScaleX, Is.EqualTo((800f / 1200f) / (0.28f / 0.23f)).Within(1e-6));
        Assert.That(fit.PaddingY, Is.EqualTo(0f));
        // The panel spans 800 / ScaleX grid pixels; the bars split the rest.
        Assert.That(fit.PaddingX, Is.EqualTo(0.5f * (800f / fit.ScaleX - 800f)).Within(1e-3));
    }

    [Test]
    public void WiderGrid_IsLetterboxed()
    {
        var fit = PanelFit.Compute(1000f, 200f, 2f, 2f);
        Assert.That(fit.ScaleX, Is.EqualTo(1f));
        Assert.That(fit.ScaleY, Is.EqualTo(0.2f).Within(1e-6));
        Assert.That(fit.PaddingY, Is.EqualTo(400f).Within(1e-3));
    }

    [Test]
    public void SameShape_FillsThePanel()
    {
        var fit = PanelFit.Compute(800f, 400f, 0.4f, 0.2f);
        Assert.That(fit.ScaleX, Is.EqualTo(1f).Within(1e-6));
        Assert.That(fit.ScaleY, Is.EqualTo(1f).Within(1e-6));
        Assert.That(fit.PaddingX, Is.EqualTo(0f).Within(1e-3));
        Assert.That(fit.PaddingY, Is.EqualTo(0f).Within(1e-3));
    }

    [Test]
    public void Degenerate_IsTheFullPanel()
    {
        Assert.That(PanelFit.Compute(0f, 10f, 1f, 1f), Is.EqualTo(PanelFit.Full));
        Assert.That(PanelFit.Compute(10f, 10f, 1f, 0f), Is.EqualTo(PanelFit.Full));
    }

    [Test]
    public void PanelUv_MapsIntoTheGrid_AndMissesOnTheBars()
    {
        var fit = PanelFit.Compute(500f, 1000f, 1f, 1f); // ScaleX 0.5: the grid spans u 0.25..0.75
        Assert.That(fit.TryPanelToGrid(0.1f, 0.5f, out _, out _), Is.False);
        Assert.That(fit.TryPanelToGrid(0.9f, 0.5f, out _, out _), Is.False);
        Assert.That(fit.TryPanelToGrid(0.5f, 0.5f, out float u, out float v), Is.True);
        Assert.That(u, Is.EqualTo(0.5f).Within(1e-6));
        Assert.That(v, Is.EqualTo(0.5f).Within(1e-6));
        Assert.That(fit.TryPanelToGrid(0.25f, 0f, out u, out v), Is.True);
        Assert.That(u, Is.EqualTo(0f).Within(1e-6));
        Assert.That(v, Is.EqualTo(0f).Within(1e-6));
    }

    [Test]
    public void RowsToFill_GivesTheGridThePanelsShape()
    {
        // 80 columns of 10 x 20 px cells on the 0.252 x 0.200 m Flat Terminal screen.
        int rows = PanelFit.RowsToFill(80, 10f, 20f, 0.252f, 0.200f);
        Assert.That(rows, Is.EqualTo(32));

        var fit = PanelFit.Compute(80 * 10f, rows * 20f, 0.252f, 0.200f);
        Assert.That(fit.ScaleX, Is.EqualTo(1f).Within(0.02f));
        Assert.That(fit.ScaleY, Is.EqualTo(1f).Within(0.02f));
    }

    [Test]
    public void RowsToFill_Degenerate_IsOne()
    {
        Assert.That(PanelFit.RowsToFill(0, 10f, 20f, 1f, 1f), Is.EqualTo(1));
        Assert.That(PanelFit.RowsToFill(80, 10f, 0f, 1f, 1f), Is.EqualTo(1));
        Assert.That(PanelFit.RowsToFill(80, 10f, 20f, 1f, 0f), Is.EqualTo(1));
    }
}
