using System;
using System.IO;
using System.Linq;
using MeowSci.OutOfOptions.LaunchComplex.Complex.Core;

namespace MeowSci.OutOfOptions.LaunchComplex.Complex.Core.Tests;

/// <summary>
/// Runs every check, or those whose name contains the first argument. <c>--scene &lt;path&gt;</c> instead reads one
/// scene.json with the game's reader and prints what it holds or the first bad value, for the art export.
/// </summary>
internal static class Program
{
    private static readonly (string Name, Action Run)[] Checks =
    [
        (nameof(LayoutTests.Layout_loads_the_numbers_of_the_file), LayoutTests.Layout_loads_the_numbers_of_the_file),
        (nameof(FlameTrenchTests.Trench_intercepts_only_rays_entering_the_pad_opening), FlameTrenchTests.Trench_intercepts_only_rays_entering_the_pad_opening),
        (nameof(FlameTrenchTests.Trench_floor_follows_the_actual_deflector_and_east_mouth), FlameTrenchTests.Trench_floor_follows_the_actual_deflector_and_east_mouth),
        (nameof(FlameTrenchTests.Trench_flow_starts_locally_reaches_the_mouth_and_drains_after_shutdown), FlameTrenchTests.Trench_flow_starts_locally_reaches_the_mouth_and_drains_after_shutdown),
        (nameof(LayoutTests.Every_bad_value_names_its_path), LayoutTests.Every_bad_value_names_its_path),
        (nameof(HudNavigationTests.Local_spacecraft_excludes_high_and_distant_traffic), HudNavigationTests.Local_spacecraft_excludes_high_and_distant_traffic),
        (nameof(HudNavigationTests.Shed_clearance_depends_on_where_the_platform_stands), HudNavigationTests.Shed_clearance_depends_on_where_the_platform_stands),
        (nameof(HudNavigationTests.Destination_groups_include_existing_and_extension_places), HudNavigationTests.Destination_groups_include_existing_and_extension_places),
        (nameof(BuildChoiceTests.Default_build_choices_open_blank_at_type_specific_sites), BuildChoiceTests.Default_build_choices_open_blank_at_type_specific_sites),
        (nameof(BuildChoiceTests.Rover_design_and_proving_grounds_are_rover_choices), BuildChoiceTests.Rover_design_and_proving_grounds_are_rover_choices),
        (nameof(HudPreferencesTests.Hud_corners_follow_free_work_area_and_clamp), HudPreferencesTests.Hud_corners_follow_free_work_area_and_clamp),
        (nameof(HudPreferencesTests.Hud_preferences_round_trip_and_reset_layout), HudPreferencesTests.Hud_preferences_round_trip_and_reset_layout),
        (nameof(HudPreferencesTests.Hud_preferences_preserve_newer_schema_and_recover_invalid_data), HudPreferencesTests.Hud_preferences_preserve_newer_schema_and_recover_invalid_data),
        (nameof(RailTests.Path_length_is_that_of_the_plan), RailTests.Path_length_is_that_of_the_plan),
        (nameof(RailTests.Path_follows_the_plan_through_the_arc), RailTests.Path_follows_the_plan_through_the_arc),
        (nameof(RailTests.Position_and_heading_are_continuous), RailTests.Position_and_heading_are_continuous),
        (nameof(RailTests.End_poses_and_straight_beyond_both), RailTests.End_poses_and_straight_beyond_both),
        (nameof(RailTests.Platform_chord_heading_is_8_and_0_degrees_at_the_ends), RailTests.Platform_chord_heading_is_8_and_0_degrees_at_the_ends),
        (nameof(PlatformRunTests.One_long_step_equals_many_short_ones), PlatformRunTests.One_long_step_equals_many_short_ones),
        (nameof(PlatformRunTests.Arrives_exactly_and_within_three_minutes_or_so), PlatformRunTests.Arrives_exactly_and_within_three_minutes_or_so),
        (nameof(PlatformRunTests.Speed_and_acceleration_stay_within_limits), PlatformRunTests.Speed_and_acceleration_stay_within_limits),
        (nameof(PlatformRunTests.Reversal_while_rolling_brakes_then_returns), PlatformRunTests.Reversal_while_rolling_brakes_then_returns),
        (nameof(PlatformRunTests.Stop_brakes_to_a_halt_and_go_resumes), PlatformRunTests.Stop_brakes_to_a_halt_and_go_resumes),
        (nameof(PlatformRunTests.Place_and_targets_out_of_range), PlatformRunTests.Place_and_targets_out_of_range),
        (nameof(DishTests.Azimuth_goes_the_short_way), DishTests.Azimuth_goes_the_short_way),
        (nameof(DishTests.Zenith_stays_within_0_and_60), DishTests.Zenith_stays_within_0_and_60),
        (nameof(DishTests.One_long_step_equals_many_short_ones), DishTests.One_long_step_equals_many_short_ones),
        (nameof(DishTests.Tracking_reports_the_real_target_and_travel_limit), DishTests.Tracking_reports_the_real_target_and_travel_limit),
        (nameof(DishTests.Tracking_acquires_only_within_the_real_boresight_tolerance), DishTests.Tracking_acquires_only_within_the_real_boresight_tolerance),
        (nameof(BayTests.Twenty_six_bays_three_plaza_carts), BayTests.Twenty_six_bays_three_plaza_carts),
        (nameof(BayTests.Nearest_bay), BayTests.Nearest_bay),
        (nameof(SceneFileTests.Scene_loads_every_kind), SceneFileTests.Scene_loads_every_kind),
        (nameof(SceneFileTests.Every_bad_value_names_its_path), SceneFileTests.Every_bad_value_names_its_path),
        (nameof(SceneFileTests.Shipped_scene_loads_if_present), SceneFileTests.Shipped_scene_loads_if_present),
        (nameof(ExtensionAndSaveTests.Extension_adds_and_amends), ExtensionAndSaveTests.Extension_adds_and_amends),
        (nameof(ExtensionAndSaveTests.Clashing_extension_is_refused_by_name), ExtensionAndSaveTests.Clashing_extension_is_refused_by_name),
        (nameof(ExtensionAndSaveTests.Save_round_trip_keeps_other_sections), ExtensionAndSaveTests.Save_round_trip_keeps_other_sections),
        (nameof(ExtensionAndSaveTests.Newer_schema_is_left_untouched), ExtensionAndSaveTests.Newer_schema_is_left_untouched),
        (nameof(CullerTests.Culling_keeps_what_brute_force_keeps), CullerTests.Culling_keeps_what_brute_force_keeps),
        (nameof(CullerTests.Offscreen_shadow_requires_a_common_forward_interval), CullerTests.Offscreen_shadow_requires_a_common_forward_interval),
        (nameof(CullerTests.Offscreen_shadow_keeps_every_sampled_receiver), CullerTests.Offscreen_shadow_keeps_every_sampled_receiver),
        (nameof(CullerTests.Nothing_from_far_away), CullerTests.Nothing_from_far_away),
        (nameof(CullerTests.Prop_cells_kept_until_the_camera_moves_or_turns), CullerTests.Prop_cells_kept_until_the_camera_moves_or_turns),
        (nameof(CullerTests.Moving_piece_follows_its_centre), CullerTests.Moving_piece_follows_its_centre),
        (nameof(CullerTests.Culling_allocates_nothing), CullerTests.Culling_allocates_nothing),
        (nameof(MovingPoseTests.Platform_pieces_stay_put_at_rest_and_reach_the_pad), MovingPoseTests.Platform_pieces_stay_put_at_rest_and_reach_the_pad),
        (nameof(MovingPoseTests.Rendered_platform_pose_preserves_the_captured_vehicle_offset_and_rotates_its_pieces), MovingPoseTests.Rendered_platform_pose_preserves_the_captured_vehicle_offset_and_rotates_its_pieces),
        (nameof(MovingPoseTests.Platform_pose_allocates_nothing), MovingPoseTests.Platform_pose_allocates_nothing),
        (nameof(MovingPoseTests.Carried_points_ride_the_deck_and_come_back), MovingPoseTests.Carried_points_ride_the_deck_and_come_back),
        (nameof(DeckLaunchTests.Deck_launch_uses_the_actual_chord_heading_and_mass_clearance), DeckLaunchTests.Deck_launch_uses_the_actual_chord_heading_and_mass_clearance),
        (nameof(RayTests.Turned_box), RayTests.Turned_box),
        (nameof(RayTests.Cylinder_side_and_cap), RayTests.Cylinder_side_and_cap),
        (nameof(RayTests.Nearest_target_unless_blocked), RayTests.Nearest_target_unless_blocked),
        (nameof(RayTests.Random_rays_agree_with_marching), RayTests.Random_rays_agree_with_marching),
        (nameof(ZoneChoiceTests.Nearest_six_of_eight_in_list_order), ZoneChoiceTests.Nearest_six_of_eight_in_list_order),
        (nameof(ZoneChoiceTests.Fewer_than_six_are_all_chosen), ZoneChoiceTests.Fewer_than_six_are_all_chosen),
        (nameof(ZoneChoiceTests.Ties_and_unknown_distances_keep_the_list_order), ZoneChoiceTests.Ties_and_unknown_distances_keep_the_list_order),
        (nameof(ZoneChoiceTests.Choosing_allocates_nothing), ZoneChoiceTests.Choosing_allocates_nothing),
    ];

    private static int Main(string[] args)
    {
        if (args.Length == 2 && args[0] == "--scene") return CheckScene(args[1]);
        string? filter = args.FirstOrDefault();
        var selected = Checks.Where(c => filter == null || c.Name.Contains(filter, StringComparison.OrdinalIgnoreCase)).ToArray();
        int failed = 0;
        foreach (var (name, run) in selected)
        {
            try
            {
                run();
                Console.WriteLine($"ok   {name}");
            }
            catch (Exception ex)
            {
                failed++;
                Console.WriteLine($"FAIL {name}: {ex.GetType().Name}: {ex.Message}");
            }
        }
        Console.WriteLine($"{selected.Length - failed}/{selected.Length} passed");
        return failed == 0 && selected.Length > 0 ? 0 : 1;
    }

    private static int CheckScene(string path)
    {
        try
        {
            var scene = SceneFile.Load(File.ReadAllText(path));
            Console.WriteLine($"{path}: {scene.Pieces.Count} pieces, {scene.Props.Count} prop groups with "
                + $"{scene.Props.Sum(p => p.Places.Length)} places, {scene.Lights.Count} lights, {scene.Interactables.Count} interactables, "
                + $"{scene.Places.Count} places, {scene.Colliders.Count} colliders");
            return 0;
        }
        catch (SiteDataException ex)
        {
            Console.WriteLine(ex.Message);
            return 1;
        }
    }
}

/// <summary>A failed expectation.</summary>
internal sealed class CheckFailed(string message) : Exception(message);

internal static class Check
{
    public static void That(bool condition, string message)
    {
        if (!condition) throw new CheckFailed(message);
    }

    public static void Equal<T>(T expected, T actual, string what)
    {
        if (!Equals(expected, actual)) throw new CheckFailed($"{what}: expected {expected?.ToString() ?? "null"}, got {actual?.ToString() ?? "null"}");
    }

    public static void Near(double expected, double actual, double tolerance, string what)
    {
        if (!(Math.Abs(expected - actual) <= tolerance))
            throw new CheckFailed($"{what}: expected {expected:R} within {tolerance:R}, got {actual:R}");
    }

    public static T Throws<T>(Action action, string what) where T : Exception
    {
        try { action(); }
        catch (T ex) { return ex; }
        throw new CheckFailed($"{what}: expected {typeof(T).Name}, nothing was thrown");
    }
}

/// <summary>The mod's own files, found above the test program.</summary>
internal static class ModFiles
{
    private static readonly Lazy<string> Root = new(() =>
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "OutOfOptions.LaunchComplex.slnx"))) return dir.FullName;
        throw new CheckFailed("mods/ooo-launch-complex (OutOfOptions.LaunchComplex.slnx) not found above " + AppContext.BaseDirectory);
    });

    public static string Content(string name) => Path.Combine(Root.Value, "complex", "game", "Content", name);

    public static string LayoutJson => File.ReadAllText(Content("layout.json"));

    public static SiteLayout Layout => SiteLayout.Load(LayoutJson);
}
