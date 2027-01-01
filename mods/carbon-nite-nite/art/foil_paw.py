"""Emboss a single paw contour without separate pad impressions."""
import numpy as np


def press_paw(px, pz, scale, push, shape, detail, shade):
    x, z = px/scale, pz/scale
    # Widen the overlap at the base of each digit so no inner seam is visible.
    contour = np.hypot(x/.099,(z+.008)/.087)
    for tx,tz,rx,rz in ((-.061,.055,.037,.061),(-.002,.072,.036,.067),(.059,.06,.036,.06)):
        np.minimum(contour,np.hypot((x-tx)/rx,(z-tz)/rz),out=contour)

    # Smooth all three fingertips into a single crown, bevel only the edge.
    inside = np.clip((1-contour)/.22,0,1)
    bevel = inside*inside*(3-2*inside)
    crown = np.sqrt(np.clip(1-(x/.155)**2-((z-.016)/.18)**2,0,1))
    np.maximum(shape,push*bevel*crown,out=shape)
    keep = np.clip((contour-.78)/.28,0,1)
    rim = np.exp(-((contour-1)/.14)**2)
    detail *= keep
    detail += .008*rim
    shade *= keep
    shade += .46*rim
