# Spacecat Spiff

Turn an EVA kitten into a tiny rocket: a hidden tummy tank and two little rockets in its heels, flown with
ordinary vessel physics, the throttle and WASD. Mod id `spacecat-spiff`; releases are tagged
`spacecat-spiff-1.N.0`. Requires StarMap 0.5 or later.

## Use

1. Go on EVA and fly the kitten. Open **Mods → Spacecat Spiff**.
2. Press **Transmogrify Now!** The kitten gets a tank inside its tummy and a rocket in
   each heel, right where it stands, with a full tank and the engines armed.
   Or press **Transmogrify in Editor** to get the same parts and move or swap them in the vehicle
   editor first (parts tagged **Spacecat Spiff**); it flies when you leave the editor.
   Both buttons only work for the EVA kitten you are flying; a short line under them says why when not.
3. **Ignite** (or Z), throttle with the Up/Down arrows, steer with **WASD** and roll with **Q/E**. The
   engines gimbal, so the kitten tips and turns like a rocket.
4. **Stability Assist**: **Hold** (default) keeps the kitten at the tilt you leave it at when you let go of
   the steering keys, **Upright** stands it back up, **Off** is stock manual flight.
5. **Back to EVA** takes the parts off and returns the kitten to walking.
6. **Thug Life** slides a pair of pixel sunglasses onto the kitten's face (press again to slide them away). It
   works for any flown EVA kitten, transmogrified or not; the glasses are not saved.

On Earth the rockets lift about three times the kitten's weight at full throttle and about 0.6 at minimum;
hovering takes about a third of the throttle and the tank lasts about 50 s of hovering (17 s flat out). On
smaller worlds the rockets are fitted smaller, so it handles the same: about 5 minutes of hover on the Moon.
Details and the numbers for other bodies: [docs/parts-and-tuning.md](docs/parts-and-tuning.md).

## Good to know

- Normal vessel rules apply while transmogrified: collisions, G-loads and structural failure, the vessel
  HUD and Autopilot Settings. Kitten radiation still applies.
- Saves keep the parts, the nodes and Spacecat Spiff mode (engines disarmed after a load).
- **Keep the mod installed for saves with a Spacecat Spiff in them.** Uninstalling while the game runs
  converts attached parts to ordinary links first, but a file saved with the nodes needs the mod to load
  them.
- The nodes inside the kitten: **Neck**, **Torso**, **LeftFoot** and **RightFoot** (the feet point down). The
  parts are rigid: they do not follow the feet when the kitten walks or poses.

Developer docs: [docs/index.md](docs/index.md).
