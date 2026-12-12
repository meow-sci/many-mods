"""Key dimensions of the Parkes 64 m telescope (metres). See dimensions.md in the research notes: A/B figures."""
import math

F = 26.24                 # focal length
R_DISH = 32.0             # rim radius
R_SOLID = 27.0            # outer edge of the perforated aluminium (2003 ring)
R_2003 = 22.5             # inner edge of the 2003 ring
R_PLATE = 8.5             # inner solid precision panels
VERTEX_Z = 27.4           # dish vertex above ground at zenith
AXIS_Z = 21.4             # elevation axis above ground (6.0 m below the vertex)
TOWER_H = 10.7            # top of the concrete tower ledge
TRACK_Z = 10.95           # top of the azimuth rail
TRACK_R = 5.6896          # azimuth track radius
HUB_R = 3.45
HUB_TOP = VERTEX_Z - 0.35
HUB_BOT = VERTEX_Z - 5.45
RACK_R = 8.3              # elevation rack pitch radius about the elevation axis
CW_HALF = math.radians(47)    # counterweight half angle about the axis
N_RIBS = 30
FOOT_R = 23.0             # tripod feet
LEG_AZ = [math.radians(-90), math.radians(30), math.radians(150)]     # lift leg first (low-rim side, -Y)
CABIN_Z0 = VERTEX_Z + 24.4
CABIN_Z1 = VERTEX_Z + 28.9
DERRICK_TIP = VERTEX_Z + 31.2
# rib bottom-chord nodes (r, z above vertex)
RIB_BOT = [(HUB_R, -5.45), (13.2, -3.9), (19.8, -1.0), (25.0, 2.5), (29.3, 6.0)]
RING_R = [13.2, 19.8, 25.0, 29.3]


def zsurf(r):
    """World height of the reflecting surface at radius r (dish at zenith)."""
    return VERTEX_Z + r * r / (4 * F)


def slope(r):
    return r / (2 * F)


def surf(r, a, off=0.0):
    """Point on the paraboloid at radius r, azimuth a, offset 'off' along the outward (front) normal."""
    s = slope(r)
    k = 1 / math.hypot(1, s)
    nr, nz = -s * k, k
    rr = r + nr * off
    return (rr * math.cos(a), rr * math.sin(a), zsurf(r) + nz * off)
