"""Shared eye and mouth impressions for the five carbonite studies."""
import numpy as np


def press_eye(eye, brow, detail, shade):
    rim = np.exp(-((eye-1)/.215)**2)
    detail += .030*np.exp(-eye**2) - .010*rim + .013*np.exp(-brow**2)
    shade += .41*rim


def press_mouth(mouth, detail, shade):
    # A shallow depression with a rolled edge. Let the actual slope catch light
    # across the centre instead of painting a dark hole in the metal.
    bowl = np.exp(-(mouth*1.21)**2)
    edge = np.exp(-((mouth-1)/.24)**2)
    detail += .009*edge - .035*bowl
    shade += .28*np.exp(-(mouth**4)*1.55) + .075*edge
