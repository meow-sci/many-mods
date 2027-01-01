"""Pressure-suit boots pressed into foil, in the local ankle frame."""
import numpy as np


def press_boot(foot, side, pressure):
    x,z = foot

    def panel(cx,cz,rx,rz):
        # Superellipses keep the boot sides fairly straight and soften the corners.
        return (((x-cx)/rx)**4+((z-cz)/rz)**4)**.25

    def soft(d):
        return np.sqrt(np.clip(1-d*d,0,1))

    def seam(d):
        return np.exp(-((d-1)/.135)**2)

    shaft = panel(-side*.009,.066,.071,.097)
    cuff = panel(-side*.009,.102,.087,.025)
    toe = panel(side*.009,-.006,.097,.068)
    sole = panel(side*.009,-.067,.104,.021)
    body = pressure*np.maximum.reduce([.76*soft(shaft),.84*soft(cuff),soft(toe),.86*soft(sole)])
    outline = np.minimum.reduce([shaft,cuff,toe,sole])
    trim = seam(cuff)+seam(sole)+.65*seam(toe)
    cap = np.exp(-((z-.016+1.2*x*x)/.005)**2-(x/.083)**8)
    tread = np.exp(-((z+.069)/.012)**2)*np.clip(1-(abs(x)/.1)**8,0,1)*np.cos(x*211)
    return (body,.009*seam(outline)+.008*trim+.005*tread-.006*cap,
            .30*seam(outline)+.25*trim+.33*cap-.12*tread)
