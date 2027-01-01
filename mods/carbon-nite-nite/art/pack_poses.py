"""Promote the five approved studies. Keep the original UVs for Classic."""
from pathlib import Path
from shutil import copyfile
from PIL import Image

art = Path(__file__).resolve().parent
source = art.parents[2]/'artifacts'/'cryoposes'
names = ('Reach','Brace','Catnap','Flip')
copyfile(source/'Classic'/'relief.txt',art/'relief.txt')
for name in names:
    copyfile(source/name/'relief.txt',art/f'relief_{name}.txt')
for channel in ('Diffuse','Normal','ORM','Emissive'):
    copyfile(source/'Classic'/f'CNN_{channel}.png',art/f'CNN_{channel}.png')
    atlas = Image.new('RGB',(2048,2048))
    for i,name in enumerate(names):
        with Image.open(source/name/f'{name}_{channel}.png') as image:
            tile = image.resize((1024,1024),Image.Resampling.LANCZOS)
        atlas.paste(tile,((i%2)*1024,(i//2)*1024))
    atlas.save(art/f'CNN_Poses_{channel}.png')
