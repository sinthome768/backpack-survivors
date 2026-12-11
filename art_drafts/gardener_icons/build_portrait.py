"""Gardener portrait: original 18px grid, 2x nearest-neighbor export."""
from pathlib import Path
from PIL import Image

rows = [
    '..................',
    '......######......',
    '.....########.....',
    '....##########....',
    '....####gg####....',
    '.################.',
    '..##############..',
    '....##......##....',
    '....##.#..#.##....',
    '.....#......#.....',
    '.....##....##.....',
    '......######......',
    '....###....###....',
    '..####.####.####..',
    '.#####.####.#####.',
    '.#####......#####.',
    '.################.',
    '..................',
]
assert len(rows) == 18 and all(len(row) == 18 for row in rows)
image = Image.new('RGBA', (18,18))
for y,row in enumerate(rows):
    for x,pixel in enumerate(row):
        if pixel != '.': image.putpixel((x,y), (166,201,154,255) if pixel == 'g' else (242,239,233,255))
root = Path(__file__).resolve().parents[2]
image.resize((36,36),Image.Resampling.NEAREST).save(root/'assets/ui/portraits/gardener.png')
