using System.Numerics;
using MeowSci.OutOfOptions.Contracts;

namespace MeowSci.OutOfOptions.Rovers.Game.Tests;

internal static class CameraLayoutTests
{
    public static readonly (string, Action)[] All =
    [
        (nameof(CameraLayoutTests.Shared_layout_opens_cameras_without_moving_existing_windows), CameraLayoutTests.Shared_layout_opens_cameras_without_moving_existing_windows),
        (nameof(CameraLayoutTests.Arrange_preserves_manual_size_and_reset_restores_defaults), CameraLayoutTests.Arrange_preserves_manual_size_and_reset_restores_defaults),
        (nameof(CameraLayoutTests.Tight_work_area_prefers_separate_camera_windows), CameraLayoutTests.Tight_work_area_prefers_separate_camera_windows),
        (nameof(CameraLayoutTests.Reopening_camera_reuses_the_available_local_slot_position), CameraLayoutTests.Reopening_camera_reuses_the_available_local_slot_position),
    ];

    private static readonly CameraRect Work = new(new Vector2(30, 50), new Vector2(960, 500));
    private static readonly Vector2 Size = new(300, 200);

    public static void Shared_layout_opens_cameras_without_moving_existing_windows()
    {
        var layout = new CameraLayout();
        var owners = new[] { new object(), new object(), new object(), new object() };
        layout.Avoid(CameraGroup.Rover, new CameraRect(new Vector2(40, 300), new Vector2(300, 80)));
        for (int i = 0; i < owners.Length; i++)
        {
            CameraGroup group = i % 2 == 0 ? CameraGroup.Site : CameraGroup.Rover;
            var placement = layout.Prepare(owners[i], group, i / 2, Size, Work, 5)!.Value;
            Check.True(placement.Resize, "new window uses its initial size");
            Check.True(placement.Bounds.Position.X >= Work.Position.X && placement.Bounds.End.X <= Work.End.X
                && placement.Bounds.Position.Y >= Work.Position.Y && placement.Bounds.End.Y <= Work.End.Y, "window within work area");
            layout.Observe(owners[i], placement.Bounds);
        }
        Check.Equal(4, layout.Count, "only these cameras are registered");
        Check.Equal(0, layout.OverlappingPairs, "site and rover windows are disjoint");
        Check.Equal<CameraPlacement?>(null, layout.Prepare(owners[0], CameraGroup.Site, 0, Size, Work, 5), "existing window remains untouched");
        layout.Release(new object());
        Check.Equal(4, layout.Count, "unregistered owner has no effect");
        layout.Release(owners[1]);
        Check.Equal(3, layout.Count, "releasing one camera preserves the others");
    }

    public static void Arrange_preserves_manual_size_and_reset_restores_defaults()
    {
        var layout = new CameraLayout();
        object site = new(), rover = new();
        layout.Prepare(site, CameraGroup.Site, 0, Size, Work, 5);
        layout.Prepare(rover, CameraGroup.Rover, 0, Size, Work, 5);
        var manual = new CameraRect(new Vector2(380, 90), new Vector2(370, 220));
        layout.Observe(site, manual);
        layout.Observe(rover, manual);
        Check.Equal(1, layout.OverlappingPairs, "manual overlap retained");
        Check.Equal<CameraPlacement?>(null, layout.Prepare(site, CameraGroup.Site, 0, Size, Work, 5), "manual placement persists");
        layout.Arrange(Work, 5, reset: false);
        Check.Equal(0, layout.OverlappingPairs, "arrange resolves overlap");
        var arranged = layout.Prepare(site, CameraGroup.Site, 0, Size, Work, 5)!.Value;
        Check.Equal(manual.Size, arranged.Bounds.Size, "arrange preserves a resized camera");
        Check.True(!arranged.Resize, "arrange moves without resizing");
        layout.Observe(site, arranged.Bounds);
        layout.Arrange(Work, 5, reset: true);
        foreach (object owner in new[] { site, rover })
        {
            var placement = layout.Prepare(owner, owner == site ? CameraGroup.Site : CameraGroup.Rover, 0, Size, Work, 5)!.Value;
            Check.Equal(Size, placement.Bounds.Size, "reset restores default size");
            Check.True(placement.Resize, "reset requests resizing");
        }
        Check.Equal(0, layout.OverlappingPairs, "reset resolves overlap");
    }

    public static void Tight_work_area_prefers_separate_camera_windows()
    {
        var layout = new CameraLayout();
        var work = new CameraRect(Vector2.Zero, new Vector2(600, 230));
        object rover = new(), site = new();
        var initial = layout.Prepare(rover, CameraGroup.Rover, 0, Size, work, 0)!.Value;
        layout.Observe(rover, initial.Bounds);
        // The HUD takes up almost all of the otherwise free right half. Camera windows can still fit side by side.
        layout.Avoid(CameraGroup.Site, new CameraRect(new Vector2(310, 0), new Vector2(290, 230)));
        layout.Prepare(site, CameraGroup.Site, 0, Size, work, 0);
        Check.Equal(0, layout.OverlappingPairs, "the occupied HUD does not cause the cameras to cover one another");
    }

    public static void Reopening_camera_reuses_the_available_local_slot_position()
    {
        var layout = new CameraLayout();
        object left = new(), right = new();
        var first = layout.Prepare(left, CameraGroup.Rover, 0, Size, Work, 5)!.Value;
        var second = layout.Prepare(right, CameraGroup.Rover, 1, Size, Work, 5)!.Value;
        layout.Observe(left, first.Bounds);
        layout.Observe(right, second.Bounds);
        layout.Release(left);
        var reopened = layout.Prepare(new object(), CameraGroup.Rover, 0, Size, Work, 5)!.Value;
        Check.Equal(first.Bounds, reopened.Bounds, "the vacant first slot keeps its initial location");
        Check.Equal<CameraPlacement?>(null, layout.Prepare(right, CameraGroup.Rover, 1, Size, Work, 5), "the other camera stays put");
        Check.Equal(0, layout.OverlappingPairs, "reopening leaves both cameras disjoint");
    }
}
