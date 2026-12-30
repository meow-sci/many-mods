"""Derive the KSA intensity map from the Blender RGB emission master.
The native part shader reads red as white intensity. Use only the lamp cores
there, leaving the underlying red-orange wash to the XML lights.
"""
from pathlib import Path
from PIL import Image,ImageDraw
def bake(source,destination):
    image=Image.open(source).convert("RGB")
    assert image.size==(4096,4096)
    # Projected front lens has radius 332 atlas pixels, plus a mip guard.
    bounds=(2494,2084,3187,2777)
    patch=image.crop(bounds)
    aperture=Image.new("L",patch.size)
    ImageDraw.Draw(aperture).ellipse((0,0,692,692),fill=255)
    intensity=patch.getchannel("G").point(lambda x:round(x*.70))
    image.paste(Image.merge("RGB",(intensity,)*3),bounds,aperture)
    destination.parent.mkdir(exist_ok=True,parents=True)
    image.save(destination)
if __name__=='__main__':
    import sys
    bake(Path(sys.argv[1]),Path(sys.argv[2]))
