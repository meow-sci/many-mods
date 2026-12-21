"""The material table of the launch complex: every tiling material and atlas, the named cells of the shared atlases,
the net glass triangle, the UV helpers that put faces on cells, the placeholder textures and
assets/PreGameComplex_Materials.xml.

    python materials.py [--force]      (any Python; no packages)

## Materials (TABLE)

name: kind, texture size, metres per tile (tiling only), flat colour (sRGB hex), roughness, metal, extras.

* kind 'tile': tiling material laid out in metres by kit.finish (u, v = site metres / tile), continuous across pieces.
  Made by surfaces/tiles.py at full size; a module only picks the name.
* kind 'atlas': its pieces carry their own UVs. Shared atlases (SHARED_ATLASES: Props, Screens, Signs, Foliage) are
  drawn by surfaces/atlases.py and cut into named CELLS (below); faces go on a cell with `s.cell(...)` (kit.py). Module
  atlases (the others, except NetGlass) are baked by bake.py from named surfaces (`s.surface(...)`, see bake.py), or
  bring their own UVs and maps.
* NetGlass: one triangular pane of the bubbles with its bars (NET_UV below), drawn by surfaces/netglass.py.
* STOCK atlases use a Core PbrMaterial directly. Their TABLE values give Blender a portable preview, with no local maps.
* extras: 'alpha' (Blended bucket, an Alpha map), 'glass' (also a <ThinFilm> marker naming the alpha map: drawn as glass
  by our static shader, integration.md "Glass and glow"), 'emissive' (an Emissive map; its alpha says when it glows: 1
  always, 0 only after dusk; glass with an alpha map of 0 and an emissive map is a glow decal that adds only its
  glow: LampPool), 'terrain' (Terrain bucket: samples the ground colour), 'open' (meshes brought from another
  of our mods as they are, with open, one-sided faces where nothing looks: check.py skips the closed-shell test),
  'cutout' (alpha as a cut-out: an _Alpha map named by a <ThinFilm> and no <Alpha>: opaque bucket, texels under 0.5
  discarded, back faces culled, so cards are doubled with flipped normals; art.md "What the game asks"). Every plant
  of the complex is on the one Foliage material.

Texture files (masters, shipped as .ktx2 by basis.py): art/textures/Complex_<Name>_{Diffuse,Normal,ORM[,Emissive][,Alpha]}.png; material ids
PreGameComplex_<Name>. Placeholders are 64 px flat colours, written only where no file exists yet (--force overwrites).
Normal maps are OpenGL style (+Y up the image), ORM is occlusion, roughness, metal; Diffuse and Emissive are sRGB.

## Cells (CELLS)

CELLS[atlas][cell] = Cell(rect, metres, glow, note): rect (u0, v0, u1, v1) in Blender UVs (v up, as kit writes them;
glTF export flips v). metres = the size of the square of material the cell holds (a 'material' cell: wood, fabric,
plastic; faces keep that density), or None (a 'picture' cell: a screen, a sign, a keyboard; faces are stretched to fill
it). glow: 'always', 'night' (after dusk) or None. Cell names are unique over all atlases, so a name alone says the atlas:
CELL_ATLAS[name]. Content runs GUTTER px past each cell edge and UVs keep INSET px inside, so mips bleed only far away.

    with M.prop('Monitor', 'Props', cell='BlackPlastic') as s:   # faces made outside any s.cell(...) go on BlackPlastic
        s.box(...)                                               # the case, 1 m of plastic per cell, box mapped
        with s.cell('ScreenOff'):                                # a picture cell: the block's faces fill it
            s.box(...)
    with M.piece('WallScreens', 'Screens') as s:                 # a piece has one material, so its cells share one atlas
        with s.cell('OrbitMap'):                  s.box(...)
        with s.cell('TickerGo', sub=(1, 2)):      s.box(...)     # band 1 of 2 (from the top) of the cell
        with s.cell('Countdown', rect=(0, .5, .5, 1)):  ...      # a part of the cell, fractions of it (v up)
        with s.cell('Oak', mode='fit', rot=90):   ...            # force a mode; turn the picture a quarter
    s.cell_faces(faces, 'Paper')                                 # bmesh faces you already have

Modes: 'box' (default for material cells): each face projected along its own normal in metres at the cell's density,
put at a random spot inside the cell when it fits, shrunk to fit when larger. 'fit' (default for picture cells): all faces
of the block projected along their summed normal (or `axis`), the block's bounds stretched over the cell, readable from
the front (u to the viewer's right, v up; on floors and ceilings v points north unless `up` says otherwise). Faces of an
atlas piece without a cell go on the piece's `cell=` or the atlas's DEFAULT_CELL.

## Net glass (NET_UV)

Every pane of the bubbles maps its corners 0, 1, 2 onto NET_UV (any order: the picture is symmetric). Half a bar runs
along each edge, a sixth of a steel star sits in each corner, faint glass inside; outside the triangle is bar. Bars and
stars are drawn from the pane's barycentric coordinates, so they keep their width on any triangle near NET_SIDE metres.
NET_BAR_UV is a texel on a bar, for the pane's thin edge faces.
"""
import math
import random
import struct
import sys
import zlib
from collections import namedtuple
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
import layout  # noqa: E402

MAPS = ('Diffuse', 'Normal', 'ORM')

TABLE = {
    # Tiling, laid out in metres (art.md "Materials").
    'CastConcrete':  ('tile', 2048, 4, '#a8a49c', .85, 0, ()),          # walls, plinths, trench: board marks, pores, streaks
    'FloorConcrete': ('tile', 2048, 6, '#9d9a94', .55, 0, ()),          # polished, saw-cut joints every 3 m, stains
    'PadConcrete':   ('tile', 2048, 8, '#8f8b84', .9, 0, ()),           # pad deck: slabs, scorch, rust bleed, stains
    'Firebrick':     ('tile', 1024, 2, '#9a6a4c', .9, 0, ()),           # trench lining, stretcher bond, soot
    'Paver':         ('tile', 2048, 3, '#b2aca2', .8, 0, ()),           # plaza: 0.6 x 0.3 m slabs, two tones
    'Asphalt':       ('tile', 2048, 5, '#3c3d3f', .9, 0, ()),           # paths and roads: aggregate, faint hairline cracks
    'Kerb':          ('tile', 1024, 2, '#bdb9b1', .8, 0, ()),           # precast kerb units of 1 m
    'Terrazzo':      ('tile', 2048, 3, '#d8d2c6', .35, 0, ()),          # atrium: chips in white cement, brass strip each 1.5 m
    'CarpetTile':    ('tile', 1024, 2, '#4a5560', .95, 0, ()),          # offices: 0.5 m tiles laid quarter turned
    'AdminCarpet':   ('tile', 1024, 2, '#2c3a52', .95, 0, ()),          # admin: Mission Control's navy carpet (admin_art.py recolours CarpetTile)
    'PaintedWall':   ('tile', 1024, 4, '#e6e3dc', .8, 0, ()),           # plaster and paint, roller marks, scuffs low
    'WhiteSteel':    ('tile', 1024, 3, '#eeeeea', .45, .1, ()),         # bubble structure, portal: white paint on steel
    'GreySteel':     ('tile', 2048, 2, '#7d8287', .5, .6, ()),          # decks, stairs, tower: grey paint worn to steel
    'Grating':       ('tile', 1024, 1, '#9a9c98', .6, .8, ()),          # galvanised bar grating 30 x 100 mm
    'HazardStripe':  ('tile', 512, 1, '#e0b020', .6, 0, ()),           # yellow and black 45 degree bands, 0.25 m pitch
    'OakSlats':      ('tile', 2048, 2, '#a97a4c', .6, 0, ()),           # reception desk, benches, wall cladding
    'CeilingPanel':  ('tile', 1024, 2.4, '#e9e9e6', .8, 0, ()),         # 0.6 m mineral tiles in a white grid
    'RedSand':       ('tile', 2048, 4, '#a5583a', .95, 0, ()),          # test yard: Mars-like sand, pebbles, tracks
    'EpoxyFloor':    ('tile', 2048, 4, '#e3e6e5', .22, 0, ()),          # clean room: glossy white epoxy, faint scuffs, tape residue
    'Ballast':       ('tile', 1024, 3, '#77736d', .95, 0, ()),          # crushed granite 30 to 60 mm
    'RailSteel':     ('tile', 2048, 2, '#6c625a', .4, .9, ()),          # rusty web and mill scale; no running band (UV direction is free)
    'RailHead':      ('tile', 512, 1, '#a6a49f', .25, .9, ()),         # polished running surface: give the rail head's top faces this
    'Glass':         ('tile', 512, 4, '#b8d4dc', .05, 0, ('alpha', 'glass')),   # plain glass: tint, smudges
    'NetGlass':      ('atlas', 2048, None, '#b8d4dc', .05, 0, ('alpha', 'glass')),   # one pane with its bars (NET_UV)
    'Lawn':          ('tile', 2048, 4, '#5f7d3e', .95, 0, ('terrain',)),
    # Shared atlases with named cells.
    'Props':         ('atlas', 2048, None, '#8a8a8a', .6, 0, ('emissive',)),
    'Screens':       ('atlas', 2048, None, '#20303c', .3, 0, ('emissive',)),
    'Signs':         ('atlas', 2048, None, '#2c5f8a', .5, 0, ('emissive',)),
    'Catman':        ('atlas', 256, None, '#253039', .55, 0, ('open',)),  # small shared opaque manufacturer plate
    'RoverLab':      ('atlas', 512, None, '#253039', .55, 0, ('emissive',)),  # backlit marquee and three exhibit labels
    'Foliage':       ('atlas', 2048, None, '#476b2e', .9, 0, ('cutout',)),
    'LampPool':      ('atlas', 128, None, '#000000', 1., 0, ('alpha', 'glass', 'emissive')),   # glow decal: lamp light pools (grounds_lights.py)
    # Module atlases, baked by bake.py from named surfaces (or brought by the module).
    'Builds':        ('atlas', 2048, None, '#c9c2b4', .5, .3, ('emissive',)),     # science: rovers, probe, lander, chamber, lab machines
    'Machines':      ('atlas', 2048, None, '#d6a23a', .5, .3, ('emissive',)),
    'Cart':          ('atlas', 2048, None, '#e8e6e0', .4, .1, ()),
    'McDeans':       ('atlas', 2048, None, '#339e98', .6, 0, ('emissive',)),   # hand-laid siding, counter and channel letters
    'Grounds':       ('atlas', 2048, None, '#e4e2da', .6, 0, ()),                # grounds: road paint, landmark rocket, flags, sign posts (baked)
    'Dish':          ('atlas', 2048, None, '#d9d9d4', .5, .2, ()),                # dish: fence, hut, cabinets (baked)
    'Proving':       ('atlas', 2048, None, '#b59c72', .7, .1, ('emissive',)),     # proving: boulders, tyres, posts, tent, gantry (baked)
    'CoreFoil':      ('atlas', 2048, None, '#e8b366', .16, 1, ()),               # proving: wrinkled gold on the gateway
    # dish: The Dish's own baked atlases (mods/the-dish/assets/Textures, our own art), copied at 2048 by dish_textures.py
    'DishTower':     ('atlas', 1024, None, '#c9c5bb', .7, 0, ('open',)),
    'DishMachinery': ('atlas', 1024, None, '#b9bbb8', .5, .4, ('open',)),
    'DishReflector': ('atlas', 1024, None, '#dcdcd8', .4, .3, ('open',)),
    'DishSteel':     ('atlas', 1024, None, '#d6d6d2', .5, .3, ('open',)),               # tiling strips: UVs run past 0..1
    'DishCabin':     ('atlas', 1024, None, '#e2e2de', .5, .2, ('open',)),
    'Pad':           ('atlas', 2048, None, '#9c968c', .6, .2, ('emissive',)),
    'PadDecals':     ('atlas', 2048, None, '#3a3632', .8, 0, ('alpha',)),
    'Platform':      ('atlas', 2048, None, '#b9a57e', .6, .2, ('emissive',)),   # railway: the launch platform (own UVs, railway_bake.py)
    'Railway':       ('atlas', 2048, None, '#33475a', .5, .3, ('emissive',)),   # railway: locomotives, rails, track equipment
    'VabMachines':   ('atlas', 2048, None, '#c9a227', .5, .3, ('emissive',)),   # vab: shop floor machines, rocket hardware, station
    'VabCranes':     ('atlas', 2048, None, '#c9a227', .5, .3, ('emissive',)),   # vab: cranes, ring girder, hooks, door leaves, masts
    'VabDecals':     ('atlas', 2048, None, '#3a3632', .8, 0, ('alpha',)),       # vab: floor paint, numbers, tyre marks, drains (vab_textures.py)
    'VabWalkway':    ('atlas', 2048, None, '#3f7a4a', .55, 0, ()),              # opaque paint; shares VabDecals maps
    'CrewMachines':  ('atlas', 2048, None, '#d8d8d2', .5, .3, ('emissive',)),   # crew: centrifuge, capsule simulator, gimbal trainer
    'AdminArt':      ('atlas', 2048, None, '#2c4a6a', .5, 0, ('emissive',)),     # admin: mission patches, exhibition panels (admin_art.py; cells below)
    'CrewArt':       ('atlas', 2048, None, '#d8d0c0', .55, 0, ('emissive',)),    # crew: portraits, crew pictures, posters, murals, station numbers (crew_art.py)
    'CrewWater':     ('tile', 512, 3.0, '#86c8dc', .04, 0, ('alpha',)),         # crew: the buoyancy tank's water, calm ripples (crew_art.py)
}
SHARED_ATLASES = ('Props', 'Screens', 'Signs', 'Foliage')
STOCK = {'CoreFoil': 'CoreSurfacesB_Material'}
EXTERNAL = {'Cart': 'OutOfOptions_Rover_Cart'}
# Interior of CoreSurfacesB_Subpart_TrussFFoilA, in Blender UVs. glTF flips V to .39–.49.
CORE_FOIL_UV = (.495, .51, .605, .61)

PLACEHOLDER = 64

# Net glass: every triangular pane of the bubbles maps its corners 0, 1, 2 onto these UVs; NET_BAR_UV is a texel on a bar
# (the pane's thin edge faces use it); NET_SIDE the pane side (m) the bars are drawn for: bar 0.07 m, star 0.28 m across.
NET_UV = ((0.0, 0.0), (1.0, 0.0), (0.5, 1.0))
NET_BAR_UV = (0.5, 0.004)
NET_SIDE = 2.8

# -- cells --------------------------------------------------------------------------------------------------------------------------
Cell = namedtuple('Cell', 'rect metres glow note')
GUTTER = 8          # px of content drawn past each cell edge
INSET = 4           # px kept between a UV and the cell edge


def _grid(cells, size, x0, y0, w, h, rows):
    """rows of (name, metres, glow, note) placed in w x h px cells from pixel (x0, y0) (image rows from the top)."""
    for r, row in enumerate(rows):
        for c, entry in enumerate(row):
            if entry is None:
                continue
            name, metres, glow, note = entry
            px0, py0 = x0 + c * w, y0 + r * h
            cells[name] = Cell((px0 / size, 1 - (py0 + h) / size, (px0 + w) / size, 1 - py0 / size), metres, glow, note)


def _m(name, metres, note, glow=None):
    return (name, metres, glow, note)


def _p(name, note, glow=None):
    return (name, None, glow, note)


# Props (2048 since the art pass; drawn on a 4096 grid of 8 x 8 cells of 512, so 256 px each): 8 x 8 cells. Material cells hold `metres` of the material.
_PROPS = [
    [_m('Oak', 1.0, 'light oak veneer, grain along u'), _m('DarkWood', 1.0, 'walnut-dark stained wood, grain along u'),
     _m('Plywood', 1.0, 'birch plywood face, crates and benches'), _m('WhitePlastic', 1.0, 'white moulded plastic'),
     _m('GreyPlastic', 1.0, 'mid grey ABS, office equipment'), _m('BlackPlastic', 1.0, 'black satin plastic, monitors'),
     _m('BeigePlastic', 1.0, 'beige plastic, old consoles and phones'), _m('Laminate', 1.0, 'pale grey desk laminate')],
    [_m('FabricBlue', .5, 'woven blue upholstery'), _m('FabricGrey', .5, 'grey felt, cubicle panels'),
     _m('FabricRed', .5, 'red upholstery, theatre seats'), _m('FabricGreen', .5, 'sage green upholstery, lounge'),
     _m('FabricMustard', .5, 'mustard yellow upholstery, lounge'), _m('FabricCharcoal', .5, 'charcoal mesh, office chairs'),
     _m('Leather', .5, 'black leather, sofas'), _m('CarpetEdge', .5, 'carpet with a dark bound edge along v=0')],
    [_p('Paper', 'blank white paper, a little warm'), _p('PrintedPaper', 'printed page: heading, text, a chart'),
     _p('StickyNotes', 'four sticky notes, yellow, pink, green, blue, scribbled'), _m('Cardboard', .5, 'brown corrugated board, tape'),
     _p('BookSpines', 'a row of book and binder spines'), _p('PhotoFrame', 'framed picture of a kitten in a helmet'),
     _m('Corkboard', .5, 'cork with pinned notes'), _p('Whiteboard', 'whiteboard with an orbit sketch and a list')],
    [_m('BrushedSteel', .5, 'brushed stainless, along u'), _m('BrushedAluminium', .5, 'brushed aluminium, along u'),
     _m('PaintedWhiteMetal', 1.0, 'white powder coat'), _m('PaintedGreyMetal', 1.0, 'grey powder coat, racks, lockers'),
     _m('PaintedBlueMetal', 1.0, 'navy blue enamel, tool chests'), _m('PaintedGreenMetal', 1.0, 'machine green enamel'),
     _m('Chrome', .5, 'polished chrome'), _m('Brass', .5, 'brushed brass')],
    [_m('SafetyYellow', 1.0, 'safety yellow paint, a little worn'), _m('SafetyRed', 1.0, 'signal red paint, extinguishers'),
     _m('SafetyOrange', 1.0, 'safety orange, cones'), _m('SafetyBlue', 1.0, 'signal blue paint'),
     _m('HazardBands', .5, 'yellow and black 45 degree bands'), _m('Rubber', .5, 'black rubber, a little dusty'),
     _m('RubberTread', .5, 'tyre tread blocks across v'), _p('ScreenOff', 'switched off screen, dark glossy glass')],
    [_p('Keyboard', 'keyboard from above, keys along u'), _p('ControlPanel', 'console panel: buttons, switches, small lamps', 'always'),
     _p('Buttons', 'grid of lit square buttons', 'always'), _p('Vents', 'louvred vent grille, slots along u'),
     _p('Labels', 'four stencil label plates: PWR, DATA, COOL, LOX'), _p('Gauges', 'three round dials and a bar meter'),
     _p('Cables', 'bundle of cables along u'), _p('Connectors', 'patch panel: rows of sockets and plugs')],
    [_m('Ceramic', .5, 'white glazed ceramic, mugs'), _p('MugPrint', 'mug wrap with the emblem'),
     _m('Terracotta', .5, 'terracotta plant pot'), _m('Soil', .5, 'potting soil with bark chips'),
     _m('PropConcrete', 1.0, 'fine grey concrete, planters and blocks'), _m('AcousticFoam', .5, 'grey pyramid foam'),
     _p('WarningStickers', 'four stickers: caution, hot, high voltage, no step'),
     _p('LampGlow', 'lamp diffuser: white, glows after dusk', 'night')],
    [_m('SuitWhite', .5, 'white suit fabric, ripstop weave'), _m('SuitOrange', .5, 'orange launch suit fabric'),
     _p('SuitDetails', 'suit details: emblem patch, mission patch, name tape, zip'), _p('Visor', 'gold visor reflection'),
     _m('NetMesh', .25, 'black open mesh'), _m('Mattress', .5, 'quilted blue mattress'),
     _m('Towel', .5, 'white terry towel'), _p('EmblemPatch', 'round OWW emblem patch')],
]

# Screens (2048): 4 x 6 screens of 512 x 320 px (16:10), then four tickers of 512 x 128. All glow always.
_SCREENS = [
    [_p('LaunchTelemetry', 'ascent telemetry: altitude and speed plots, readouts'), _p('OrbitMap', 'planet, orbit ellipse, apsides'),
     _p('Countdown', 'big T- countdown clock, hold and go lights'), _p('Weather', 'weather radar map, wind, cloud, temperature')],
    [_p('TextConsole', 'green text console, a log'), _p('PadCamera', 'camera view of the pad, tower and a rocket'),
     _p('KittenMedical', 'kitten medical data: heart rate, breathing, temperature'), _p('IdleLogo', 'emblem on dark blue')],
    [_p('GroundTrack', 'world map with a sine ground track'), _p('Propellant', 'propellant loading: tank levels, valves'),
     _p('CommsLink', 'dish link: signal strength, azimuth, elevation'), _p('Trajectory', 'ascent trajectory against the plan')],
    [_p('GoNoGo', 'go / no-go poll: stations and lights'), _p('VabCamera', 'camera view inside the VAB, a stage on the platform'),
     _p('CadRover', 'CAD wireframe of a rover in three views'), _p('Spectrum', 'spectrometer trace and peaks')],
    [_p('Clocks', 'UTC, MET and local clocks'), _p('Manifest', 'launch schedule table'),
     _p('PowerGrid', 'site power: busbars and loads'), _p('CrewFeed', 'cabin camera: a kitten in a helmet')],
    [_p('Radar', 'range radar sweep and a track'), _p('CodeEditor', 'code in an editor, dark theme'),
     _p('Checklist', 'checklist with ticks'), _p('ScreenDark', 'screen on, showing nothing: very dark blue')],
]
_TICKERS = [[_p('TickerGo', 'OWW - ALL STATIONS GO'), _p('TickerWeather', 'weather, wind, launch window'),
             _p('TickerStatus', 'platform position and status'), _p('TickerWelcome', 'WELCOME TO OWW')]]

# Signs (2048): emblem 1024 square at top left; wordmark 1024 x 256 and eleven 256 px squares at top right;
# the unused level-one sign slot holds a 256 x 128 wordmark-only cell. 32 plates of
# 512 x 128 below. Direction plates: To<Place>L points left, To<Place>R right. Signs are back-lit: they glow always.
_SIGN_SQUARES = [
    [_p('Exit', 'green exit sign, a running kitten and an arrow'), _p('Danger', 'DANGER, red and black'),
     _p('HighVoltage', 'yellow triangle, lightning bolt'), _p('HardHat', 'blue circle, hard hat')],
    [_p('HearingProtection', 'blue circle, ear defenders'), _p('FireExtinguisher', 'red square, extinguisher'),
     _p('FirstAid', 'green square, white cross'), _p('Parking', 'blue square, white P')],
    [_p('NoStep', 'NO STEP stencil'), _p('Cryogenic', 'yellow triangle, snowflake'),
     None, _p('BlankPlate', 'blank brushed plate')],
]
_PLATES = [
    [_p('MissionControl', 'MISSION CONTROL'), _p('FlightControl', 'FLIGHT CONTROL'), _p('ViewingGallery', 'VIEWING GALLERY'),
     _p('Reception', 'RECEPTION')],
    [_p('Offices', 'OFFICES'), _p('MeetingRoom', 'MEETING ROOM'), _p('CoffeeCorner', 'COFFEE'), _p('VehicleAssembly', 'SIMON’S SHED')],
    [_p('DesignStation', 'DESIGN STATION'), _p('ScienceCenter', 'SCIENCE CENTER'), _p('CleanRoom', 'CLEAN ROOM'),
     _p('InstrumentLab', 'INSTRUMENT LAB')],
    [_p('TestYard', 'TEST YARD'), _p('LectureCorner', 'LECTURE'), _p('AstronautHall', 'ASTRONAUT HALL'), _p('Training', 'TRAINING')],
    [_p('Centrifuge', 'CENTRIFUGE'), _p('Pool', 'POOL'), _p('SuitUp', 'SUIT UP'), _p('CrewQuarters', 'CREW QUARTERS')],
    [_p('Kitchen', 'KITCHEN'), _p('LaunchPad', 'LAUNCH PAD LC-1'), _p('GroundStation', 'GROUND STATION'), _p('Railway', 'RAILWAY')],
    [_p('ToVabL', '< SIMON’S SHED'), _p('ToVabR', 'SIMON’S SHED >'), _p('ToMissionControlL', '< MISSION CONTROL'), _p('ToMissionControlR', 'MISSION CONTROL >')],
    [_p('ToScienceL', '< SCIENCE CENTER'), _p('ToScienceR', 'SCIENCE CENTER >'), _p('ProvingGrounds', 'JAZZY PROVING GROUNDS'),
     _p('EngineTest', 'ENGINE TEST')],
]

# Foliage (2048): 4 x 4 cells of 512 px, cut-out cards (alpha) except the last row (opaque).
_FOLIAGE = [
    [_p('PalmFrond', 'cabbage palm fan, seen flat'), _p('BroadLeaves', 'cluster of glossy broad leaves'),
     _p('OakLeaves', 'live oak twig, small dark leaves'), _p('PineNeedles', 'slash pine tuft')],
    [_p('Fern', 'fern frond'), _p('Monstera', 'monstera leaf'), _p('Ivy', 'hanging philodendron strand'),
     _p('GrassTuft', 'grass tuft, seen from the side')],
    [_p('Flowers', 'flower bed: small red, yellow, white blooms'), _p('Boxwood', 'dense small leaves'),
     _p('Bromeliad', 'bromeliad rosette, red heart'), _p('SpanishMoss', 'Spanish moss: grey-green strands hanging from the top edge')],
    [_m('Bark', 1.0, 'oak bark, ridges along v'), _m('PalmTrunk', 1.0, 'palm trunk, leaf scars across v'),
     _p('Moss', 'moss and groundcover'), _p('Hedge', 'clipped hedge face')],
]


# AdminArt (2048, module admin's own, drawn by admin_art.py): 4 x 4 pictures of 512 px. Patches are round, on a
# transparent-looking dark field (map them on discs); story panels are portrait exhibition panels.
_ADMIN_ART = [
    [_p('PatchWhiskerOne', 'WHISKER 1: first orbit, a kitten face over a ringed planet'),
     _p('PatchPounce', 'POUNCE: the first landing, a paw print on a grey moon'),
     _p('PatchNineLives', 'NINE LIVES: the crew rescue, nine stars round a capsule'),
     _p('PatchYarnball', 'YARNBALL: the comms relay, a ball of yarn with radio rings')],
    [_p('PatchTabby', 'TABBY: the weather satellite, striped orange planet'),
     _p('PatchCatnip', 'CATNIP: the greenhouse probe, a leaf on a red planet'),
     _p('PatchHighJump', 'HIGH JUMP: the heavy lifter, a rocket over a crescent'),
     _p('PatchMoonbeam', 'MOONBEAM: the long night, a cat silhouette on a crescent moon')],
    [_p('StoryPanel1', 'exhibition panel 1: the first launch, timeline'),
     _p('StoryPanel2', 'exhibition panel 2: building the domes'),
     _p('StoryPanel3', 'exhibition panel 3: the crews'),
     _p('StoryPanel4', 'exhibition panel 4: the missions, patch row')],
    [_p('WallCalendar', 'wall calendar: a cat photo over a month grid'),
     _p('NamePlates', 'four desk name plates, one per quarter band'),
     _p('KioskScreen', 'information kiosk screen: map of the center', glow='always'),
     _p('SafetyPoster', 'office poster: KEEP YOUR WHISKERS CLEAR')],
]

# CrewArt (2048, module crew's own, drawn by crew_art.py): pictures only. Portraits 256 px square, crew pictures and the
# schedule 512 x 256, posters 256 x 512 (portrait), station numbers and bands 256 px, murals 1024 x 256.
_CREW_PORTRAITS = [[_p(f'Portrait{8 * r + c + 1:02d}', 'crew portrait of an invented kitten, name on the frame') for c in range(8)] for r in range(2)]
_CREW_WIDE = [[_p('CrewGroup1', 'crew picture'), _p('CrewGroup2', 'crew picture'), _p('CrewGroup3', 'crew picture'), _p('CrewGroup4', 'crew picture')],
              [_p('CrewGroup5', 'crew picture'), _p('CrewGroup6', 'crew picture'), _p('TrainingSchedule', 'week training schedule'),
               _p('PlanBoard', 'whiteboard with a drawn plan of a dive')]]
_CREW_POSTERS = [[_p('PosterNap', 'poster: REST IS TRAINING'), _p('PosterFloat', 'poster: FLOAT LIKE A FEATHER'),
                  _p('PosterHydrate', 'poster: DRINK YOUR WATER'), _p('PosterTogether', 'poster: NINE LIVES, ONE CREW')]]
_CREW_SQUARES = [[_p('Station1', 'station number 1'), _p('Station2', 'station number 2'), _p('Station3', 'station number 3'), _p('Station4', 'station number 4')],
                 [_p('Station5', 'station number 5'), _p('Station6', 'station number 6'), _p('HazardBand', 'yellow and black stripes'),
                  _p('BlueBand', 'blue and white wall stripes')]]
_CREW_MURALS = [[_p('MuralTraining', 'training hall mural: big title, stripes, a kitten in a suit')], [_p('MuralCorps', 'corps mural: crews and capsules')]]
_CREW_MISC = [[_p('MissionClock', 'mission clock face', glow='always'), _p('PoolCaustics', 'tank bottom: tiles under light')],
              [_p('WaterWindow', 'water seen through a porthole'), _p('DiveBoard', 'dive log board')]]


def _crew_art(c):
    _grid(c, 2048, 0, 0, 256, 256, _CREW_PORTRAITS)
    _grid(c, 2048, 0, 512, 512, 256, _CREW_WIDE)
    _grid(c, 2048, 0, 1024, 256, 512, _CREW_POSTERS)
    _grid(c, 2048, 1024, 1024, 256, 256, _CREW_SQUARES)
    _grid(c, 2048, 0, 1536, 1024, 256, _CREW_MURALS)
    _grid(c, 2048, 1024, 1536, 512, 256, _CREW_MISC)


def _cells():
    out = {a: {} for a in SHARED_ATLASES}
    _grid(out['Props'], 4096, 0, 0, 512, 512, _PROPS)
    _grid(out['Screens'], 2048, 0, 0, 512, 320, _SCREENS)
    _grid(out['Screens'], 2048, 0, 1920, 512, 128, _TICKERS)
    s = out['Signs']
    _grid(s, 2048, 0, 0, 1024, 1024, [[_p('Emblem', 'OWW official FAREWELL seal')]])
    _grid(s, 2048, 1024, 0, 1024, 256, [[_p('Wordmark', 'One Way Works Spaceport wordmark with the seal')]])
    _grid(s, 2048, 1024, 256, 256, 256, _SIGN_SQUARES)
    _grid(s, 2048, 1536, 832, 256, 128, [[_p('OWWOnly', 'One Way Works Spaceport wordmark on navy')]])
    _grid(s, 2048, 0, 1024, 512, 128, _PLATES)
    for atlas in ('Screens', 'Signs'):
        for k, c in out[atlas].items():
            out[atlas][k] = c._replace(glow='always')
    _grid(out['Foliage'], 2048, 0, 0, 512, 512, _FOLIAGE)
    out['Catman'] = {}
    _grid(out['Catman'], 256, 0, 0, 256, 88, [[_p('CatmanBadge', 'dark metal catman maker plate with amber stripe')]])
    out['RoverLab'] = {}
    _grid(out['RoverLab'], 512, 0, 0, 512, 140, [[_p('LabMarquee', 'catman horizontal mark', 'always')]])
    _grid(out['RoverLab'], 512, 0, 140, 512, 124, [[_p('LabWheel', 'chevron wheel', 'always')],
                                                    [_p('LabSuspension', 'long-travel suspension', 'always')],
                                                    [_p('LabCore', 'rover core', 'always')]])
    out['LampPool'] = {}
    _grid(out['LampPool'], 128, 0, 0, 128, 128, [[_p('LightPool', 'warm light pool, night only, nothing by day', 'night')]])
    out['AdminArt'] = {}
    _grid(out['AdminArt'], 2048, 0, 0, 512, 512, _ADMIN_ART)
    out['CrewArt'] = {}
    _crew_art(out['CrewArt'])
    return out


CELLS = _cells()
CELL_ATLAS = {name: atlas for atlas, cs in CELLS.items() for name in cs}
assert len(CELL_ATLAS) == sum(len(c) for c in CELLS.values()), 'cell names must be unique over all atlases'
DEFAULT_CELL = {'Props': 'GreyPlastic', 'Screens': 'ScreenDark', 'Signs': 'BlankPlate', 'Foliage': 'Moss', 'Catman': 'CatmanBadge', 'RoverLab': 'LabMarquee', 'AdminArt': 'StoryPanel1', 'LampPool': 'LightPool', 'CrewArt': 'Portrait01'}


# -- map sizes and shared files (art.md "Texture budget") -------------------------------------------------------------------------
# TABLE's size is the Diffuse's. ORM is half of it, Emissive and Alpha at most 512, except where SIZE says otherwise (text,
# sharp masks). surfaces/compact.py (run last) brings every map to its size, points flat maps (no content) at one tiny shared
# file and maps equal to another material's at that file (SHARE, and any found equal), and writes the list to
# surfaces/shared.json, which xml() reads: a shared file is one Texture that several materials name.
SIZE = {('Screens', 'Emissive'): 2048, ('Signs', 'Emissive'): 2048, ('AdminArt', 'Emissive'): 1024, ('CrewArt', 'Emissive'): 1024,
        ('McDeans', 'Emissive'): 128, ('McDeans', 'Normal'): 1024,
        ('Foliage', 'Alpha'): 1024, ('NetGlass', 'Alpha'): 1024, ('NetGlass', 'ORM'): 1024, ('VabDecals', 'Alpha'): 1024,
        ('PadDecals', 'Alpha'): 1024, ('Signs', 'ORM'): 512, ('Screens', 'ORM'): 256,
        # The decal finishes are constant within each rectangle. Keep the cart's fine tyre and vinyl roughness.
        ('PadDecals', 'ORM'): 256, ('VabDecals', 'ORM'): 256, ('Cart', 'ORM'): 2048,
        # Low relief only. Keep the full colour density, every UV and the strong normals on edges and fittings.
        ('FloorConcrete', 'Normal'): 1024, ('EpoxyFloor', 'Normal'): 1024, ('Terrazzo', 'Normal'): 1024,
        ('CarpetTile', 'Normal'): 512, ('AdminCarpet', 'Normal'): 512, ('DishMachinery', 'Normal'): 512}
SHARE = {('AdminCarpet', 'Normal'): 'CarpetTile', ('AdminCarpet', 'ORM'): 'CarpetTile',
         **{('VabWalkway', which): 'VabDecals' for which in MAPS}}   # recoloured copies (admin_art.carpet)
SHARED_JSON = Path(__file__).resolve().parent / 'surfaces' / 'shared.json'


def map_size(name, which):
    base = TABLE[name][1]
    if (name, which) in SIZE:
        return min(base, SIZE[name, which]) if which != 'Emissive' else SIZE[name, which]
    if which == 'ORM':
        return max(64, base // 2)
    if which in ('Emissive', 'Alpha'):
        return min(base, 512)
    return base


def shared():
    """{'Name/Which': file stem} of the maps that use a shared file (surfaces/shared.json, written by compact.py)."""
    import json
    return json.loads(SHARED_JSON.read_text(encoding='utf-8')) if SHARED_JSON.exists() else {}


def tex_file(name, which, table=None):
    """The file stem a material's map is read from: its own, or a shared one."""
    table = shared() if table is None else table
    source = SHARE.get((name, which), name)
    return table.get(f'{name}/{which}', table.get(f'{source}/{which}', tex_name(source, which)))


def tex_id(stem):
    """Texture id of a file stem: Complex_X_Map -> PreGameComplex_X_Map (so a material's own file keeps its id)."""
    return stem if stem.startswith('OutOfOptions_Rover_') else 'PreGame' + stem


# -- names --------------------------------------------------------------------------------------------------------------------------
def mat_id(name):
    return EXTERNAL.get(name) or STOCK.get(name, f'PreGameComplex_{name}')


def tex_name(name, which):
    if name in EXTERNAL:
        return f'{EXTERNAL[name]}_{which}'
    return f'Complex_{name}_{which}'


def maps(name):
    if name in STOCK or name in EXTERNAL:
        return ()
    extra = TABLE[name][6]
    return MAPS + (('Emissive',) if 'emissive' in extra else ()) + (('Alpha',) if 'alpha' in extra or 'cutout' in extra else ())


def is_tiling(name):
    return TABLE[name][0] == 'tile'


def tile(name):
    return TABLE[name][2]


def terrain(name):
    return 'terrain' in TABLE[name][6]


def cutout(name):
    return 'cutout' in TABLE[name][6]


def blended(name):
    return 'alpha' in TABLE[name][6]


def glass(name):
    return 'glass' in TABLE[name][6]


def linear(hexcode):
    c = [int(hexcode[i:i + 2], 16) / 255 for i in (1, 3, 5)]
    return tuple(x / 12.92 if x <= .04045 else ((x + .055) / 1.055) ** 2.4 for x in c)


def srgb(hexcode):
    return tuple(int(hexcode[i:i + 2], 16) / 255 for i in (1, 3, 5))


# -- UV helpers (kit.py calls them inside Blender; plain maths here) ---------------------------------------------------------------
def cell_rect(name, sub=None, rect=None, inset=True):
    """The UV rect (u0, v0, u1, v1) of a cell, or of band `sub`=(i, n) of it (i from the top), or of a part `rect` given
    as fractions of the cell (u0, v0, u1, v1, v up). Inset by INSET px."""
    atlas = CELL_ATLAS[name]
    u0, v0, u1, v1 = CELLS[atlas][name].rect
    if sub is not None:
        i, n = sub
        h = (v1 - v0) / n
        v1, v0 = v1 - i * h, v1 - (i + 1) * h
    if rect is not None:
        w, h = u1 - u0, v1 - v0
        u0, v0, u1, v1 = u0 + rect[0] * w, v0 + rect[1] * h, u0 + rect[2] * w, v0 + rect[3] * h
    if inset:
        e = INSET / TABLE[atlas][1]
        u0, v0, u1, v1 = u0 + e, v0 + e, u1 - e, v1 - e
    return u0, v0, u1, v1


def face_basis(n, up=None):
    """(u, v) unit axes on a plane of normal n, readable from the front: u to the right, v up (north on flat faces)."""
    n = layout.norm(n)
    if up is None:
        up = (0, 0, 1) if abs(n[2]) < .9 else (0, 1, 0)
    u = layout.cross(up, n)
    if layout.length(u) < 1e-6:
        u = layout.cross((1, 0, 0), n)
    u = layout.norm(u)
    return u, layout.cross(n, u)


def _rot(uv, rot):
    u, v = uv
    for _ in range((rot // 90) % 4):
        u, v = 1 - v, u
    return u, v


def _normal(pts):
    n = [0.0, 0.0, 0.0]
    for i, a in enumerate(pts):
        b = pts[(i + 1) % len(pts)]
        n[0] += (a[1] - b[1]) * (a[2] + b[2])
        n[1] += (a[2] - b[2]) * (a[0] + b[0])
        n[2] += (a[0] - b[0]) * (a[1] + b[1])
    ln = math.sqrt(sum(x * x for x in n))
    return tuple(x / ln for x in n) if ln > 1e-12 else (0, 0, 1)


def map_faces(faces, name, mode=None, sub=None, rect=None, rot=0, up=None, axis=None, seed=0):
    """UVs for faces given as lists of vertex positions: one list of (u, v) per face (see the module doc)."""
    u0, v0, u1, v1 = cell_rect(name, sub, rect)
    cell = CELLS[CELL_ATLAS[name]][name]
    mode = mode or ('box' if cell.metres else 'fit')
    out = []
    if mode == 'fit':
        if axis is None:
            acc = [0.0, 0.0, 0.0]
            for pts in faces:
                acc = [a + b for a, b in zip(acc, _normal(pts))]
            axis = acc if layout.length(acc) > 1e-9 else (0, 0, 1)
        bu, bv = face_basis(axis, up)
        proj = [[(layout.dot(p, bu), layout.dot(p, bv)) for p in pts] for pts in faces]
        flat = [q for f in proj for q in f]
        a0, a1 = min(q[0] for q in flat), max(q[0] for q in flat)
        b0, b1 = min(q[1] for q in flat), max(q[1] for q in flat)
        axis_normal = layout.norm(axis)
        for pts, f in zip(faces, proj):
            # The reverse face of a printed sign reads from the other direction.
            readable_back = (CELL_ATLAS[name] == 'Signs' and abs(axis_normal[2]) < .9
                             and layout.dot(_normal(pts), axis_normal) < -.9)
            uvs = []
            for a, b in f:
                horizontal = (a - a0) / max(a1 - a0, 1e-9)
                if readable_back:
                    horizontal = 1 - horizontal
                s, t = _rot((horizontal, (b - b0) / max(b1 - b0, 1e-9)), rot)
                uvs.append((u0 + s * (u1 - u0), v0 + t * (v1 - v0)))
            out.append(uvs)
        return out
    rng = random.Random(seed)
    span = (u1 - u0, v1 - v0)
    m = cell.metres or 1.0
    for pts in faces:
        bu, bv = face_basis(_normal(pts), up)
        q = [(layout.dot(p, bu) / m, layout.dot(p, bv) / m) for p in pts]
        for _ in range((rot // 90) % 4):
            q = [(-y, x) for x, y in q]
        a0, b0 = min(x[0] for x in q), min(x[1] for x in q)
        w, h = max(x[0] for x in q) - a0, max(x[1] for x in q) - b0
        k = min(1.0, 1 / max(w, h, 1e-9))
        ou, ov = rng.uniform(0, max(0, 1 - w * k)), rng.uniform(0, max(0, 1 - h * k))
        out.append([(u0 + (ou + (a - a0) * k) * span[0], v0 + (ov + (b - b0) * k) * span[1]) for a, b in q])
    return out


def net_uv(k):
    """UV of corner k (0, 1, 2) of a glass pane of NetGlass."""
    return NET_UV[k % 3]


# -- the same inside Blender, on a kit Shape's bmesh (kit.py: s.cell, s.cell_faces, piece/prop cell=) ------------------------------
MAPPED = 'cell'           # bmesh face int layer: 1 where a face got its UVs from a cell (or brought its own)


def ensure_layers(bm):
    """The UV layer and the MAPPED face layer (made before any face is remembered: a new layer makes references stale)."""
    uv = bm.loops.layers.uv.verify()
    mark = bm.faces.layers.int.get(MAPPED) or bm.faces.layers.int.new(MAPPED)
    return uv, mark


def cell_faces(bm, faces, name, **kw):
    """Put bmesh faces on cell `name` (keywords as map_faces); marks them so kit.finish keeps their UVs."""
    bm.faces.index_update()
    idx = [f.index for f in faces if f.is_valid]
    if not idx:
        return
    uv, mark = ensure_layers(bm)                      # adding a layer makes earlier face references stale
    bm.faces.ensure_lookup_table()
    faces = [bm.faces[i] for i in idx]
    kw.setdefault('seed', len(bm.faces))
    uvs = map_faces([[tuple(v.co) for v in f.verts] for f in faces], name, **kw)
    for f, fuv in zip(faces, uvs):
        for lp, x in zip(f.loops, fuv):
            lp[uv].uv = x
        f[mark] = 1


class cell:
    """`with materials.cell(s, 'Oak', ...):` maps every face the block adds to shape s (kit: `with s.cell('Oak'):`)."""

    def __init__(self, shape, name, **kw):
        assert name in CELL_ATLAS, f'unknown cell {name}'
        self.s, self.name, self.kw = shape, name, kw

    def __enter__(self):
        ensure_layers(self.s.bm)
        self.before = set(self.s.bm.faces)
        return self.s

    def __exit__(self, *exc):
        if exc[0] is None:
            cell_faces(self.s.bm, [f for f in self.s.bm.faces if f not in self.before], self.name, **self.kw)
        return False


def fill_unmapped(bm, material, default=None):
    """kit.finish for a piece on a shared atlas: faces without a cell go on `default` or the atlas's DEFAULT_CELL. A piece
    that set UVs itself without cells keeps them (returns False then, as for every other material)."""
    if material not in CELLS:
        return False
    mark = bm.faces.layers.int.get(MAPPED)
    if mark is None and bm.loops.layers.uv.active is not None:
        return False
    name = default or DEFAULT_CELL[material]
    assert CELL_ATLAS[name] == material, f'cell {name} is on {CELL_ATLAS[name]}, not on the piece material {material}'
    cell_faces(bm, [f for f in bm.faces if mark is None or not f[mark]], name)
    return True


# -- placeholder textures and the xml -----------------------------------------------------------------------------------------------
def write_png(path, size, rgb):
    """A flat size x size RGB PNG (rgb 0..1)."""
    px = bytes(int(max(0, min(1, c)) * 255 + .5) for c in rgb)
    raw = b''.join(b'\x00' + px * size for _ in range(size))

    def chunk(tag, body):
        return struct.pack('>I', len(body)) + tag + body + struct.pack('>I', zlib.crc32(tag + body))

    path.write_bytes(b'\x89PNG\r\n\x1a\n' + chunk(b'IHDR', struct.pack('>IIBBBBB', size, size, 8, 2, 0, 0, 0))
                     + chunk(b'IDAT', zlib.compress(raw, 9)) + chunk(b'IEND', b''))


def placeholder(name, which):
    kind, size, t, colour, rough, metal, extra = TABLE[name]
    if which == 'Diffuse':
        return srgb(colour)
    if which == 'Normal':
        return (.5, .5, 1.)
    if which == 'ORM':
        return (1., rough, metal)
    if which == 'Emissive':
        return (0., 0., 0.)
    return (.35, .35, .35) if glass(name) else (1., 1., 1.)            # Alpha


def textures(force=False):
    layout.TEXTURES.mkdir(parents=True, exist_ok=True)
    made = 0
    sh = shared()
    for name in TABLE:
        for which in maps(name):
            if f'{name}/{which}' in sh or (name, which) in SHARE:
                continue
            path = layout.TEXTURES / f'{tex_name(name, which)}.png'
            if force or not path.exists():
                write_png(path, PLACEHOLDER, placeholder(name, which))
                made += 1
    print('FLAT', made, 'placeholder textures')


def xml():
    """assets/PreGameComplex_Materials.xml: one Texture per map and one PbrMaterial per material."""
    out = ['<Assets>',
           '  <!-- ooo-launch-complex launch complex: the shared materials (art/complex/materials.py writes this file).',
           '       Tiling materials are laid out in metres; atlases carry their own UVs. Glass names its alpha map',
           '       again as ThinFilm: our static shader then draws it as glass. Cut-outs name their mask as ThinFilm and',
           '       have no Alpha. -->']
    tags = {'Diffuse': 'Diffuse', 'Normal': 'Normal', 'ORM': 'AoRoughMetal', 'Emissive': 'Emissive', 'Alpha': 'Alpha'}
    sh, written = shared(), set()
    for name in TABLE:
        if name in STOCK or name in EXTERNAL:
            continue
        for which in maps(name):
            stem = tex_file(name, which, sh)
            if stem not in written:                                # a shared file is one Texture, named by every user
                written.add(stem)
                out.append(f'  <Texture Id="{tex_id(stem)}" Path="Textures/{stem}.ktx2" Category="Vessel" />')
        out.append(f'  <PbrMaterial Id="{mat_id(name)}">')
        for which in maps(name):
            if which == 'Alpha' and cutout(name):
                continue                                           # a cut-out names its mask as ThinFilm only
            out.append(f'    <{tags[which]} Ref="{tex_id(tex_file(name, which, sh))}" />')
        if glass(name) or cutout(name):
            out.append(f'    <ThinFilm Ref="{tex_id(tex_file(name, "Alpha", sh))}" />')
        out.append('  </PbrMaterial>')
    out.append('</Assets>')
    path = layout.ASSETS / 'PreGameComplex_Materials.xml'
    path.write_text('\n'.join(out) + '\n', encoding='utf-8')
    print('XML', path.name)


if __name__ == '__main__':
    textures('--force' in sys.argv)
    xml()
