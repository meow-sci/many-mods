"""Source materials: flat colours so previews read well. One final baked material per Set comes later."""
# name: (sRGB hex, roughness, metallic)
MATERIALS = {
    'Tower_Render': ('8E694F', .95, 0), 'Tower_WindowReveal': ('E4E1D8', .8, 0), 'Tower_Glass': ('4C6660', .12, 0),
    'Tower_Blind': ('C9C6B8', .9, 0), 'Tower_RedPaint': ('8E1C28', .55, 0), 'Tower_Concrete': ('8C8C88', .9, 0),
    'Tower_GreySteel': ('6E7078', .6, .4), 'Tower_Door': ('6C1620', .5, 0), 'Tower_DarkInterior': ('1C1E20', .9, 0),
    'Tower_Lamp': ('F2E8C0', .3, 0), 'Tower_Track': ('54565C', .45, .8),
    'Machinery_GreyPlate': ('8B8D9C', .7, .1), 'Machinery_RedPaint': ('8E1C28', .55, 0),
    'Machinery_WhiteDoor': ('DAD8D0', .6, 0), 'Machinery_DarkRubber': ('1E1E20', .9, 0),
    'Machinery_GearSteel': ('5A5C62', .4, .8), 'Machinery_DarkGrey': ('4A4C54', .7, .2),
    'Machinery_Deck': ('3C3E42', .85, .1), 'Machinery_Lamp': ('F2E8C0', .3, 0),
    'Reflector_SolidPanel': ('B6B4AF', .6, .1), 'Reflector_Perforated70s': ('CDC7BD', .7, .1),
    'Reflector_Perforated2003': ('D4D1CE', .7, .1), 'Reflector_Stiffener': ('A9A8A2', .7, .2),
    'Reflector_Back70s': ('BDB7AC', .75, .1), 'Reflector_Back2003': ('C6C3C0', .75, .1),
    'Reflector_BackSolid': ('77797F', .75, .2), 'Reflector_Mat': ('1B1B1C', .95, 0),
    'Reflector_Equipment': ('9A9C9E', .6, .3), 'Reflector_Hatch': ('8F8E8A', .6, .2),
    'Steel_Tube': ('8EA3B0', .55, .5), 'Steel_Mesh': ('B8B6B7', .6, .5), 'Steel_Plate': ('8498A4', .6, .5),
    'Steel_Grating': ('5E6468', .8, .4), 'Steel_Lamp': ('F2E8C0', .3, 0), 'Machinery_CreamPlate': ('CFC6AE', .6, 0), 'Machinery_SlotDark': ('4A4D52', .8, 0),
    'Steel_DarkCable': ('26282C', .8, 0), 'Steel_WhiteTray': ('D8D5CC', .6, 0),
    'Cabin_WhitePaint': ('D9D6CE', .6, 0), 'Cabin_DarkTray': ('2A2C30', .8, 0), 'Cabin_FeedWindow': ('9C9A96', .35, .2),
    'Cabin_RedLight': ('C8181C', .3, 0), 'Cabin_GreySteel': ('7C7E84', .6, .4), 'Cabin_Grating': ('60646A', .8, .4),
    'Cabin_Lattice': ('E2E0DA', .55, 0), 'Cabin_Seam': ('A8A59C', .7, 0), 'Cabin_DarkGlass': ('20262C', .15, 0),
}


def rgb(hexs):
    def lin(c):
        c /= 255
        return c / 12.92 if c <= .04045 else ((c + .055) / 1.055) ** 2.4
    return tuple(lin(int(hexs[i:i + 2], 16)) for i in (0, 2, 4)) + (1.0,)
