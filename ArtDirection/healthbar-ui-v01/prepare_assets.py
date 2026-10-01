"""Split the supplied artwork; create fill masks inside its existing wells."""
from collections import deque
from pathlib import Path
from PIL import Image

ROOT = Path(__file__).resolve().parents[2]
OUT = ROOT / 'Assets/Resources/RegrowthHealthBars'
OUT.mkdir(parents=True, exist_ok=True)
REF = Path(__file__).parent / 'reference'
player = Image.open(REF / 'player-reference.png').convert('RGBA')
enemy = Image.open(REF / 'enemy-reference.png').convert('RGBA')

def well(frame, seed):
    pixels = frame.load()
    pending, selected = deque([seed]), {seed}
    while pending:
        x, y = pending.popleft()
        for nx, ny in ((x+1,y),(x-1,y),(x,y+1),(x,y-1)):
            if not (108 <= nx < 390 and 0 <= ny < frame.height) or (nx,ny) in selected:
                continue
            r,g,b,a = pixels[nx,ny]
            if r < 15 and 20 <= g <= 44 and 40 <= b <= 65 and a > 240:
                selected.add((nx,ny))
                pending.append((nx,ny))
    return selected

def gradient_mask(name, points, colors):
    x0,y0 = min(x for x,y in points), min(y for x,y in points)
    x1,y1 = max(x for x,y in points)+1, max(y for x,y in points)+1
    fill = Image.new('RGBA', (x1-x0,y1-y0))
    for x,y in points:
        step = min(len(colors)-1, (y-y0)*len(colors)//(y1-y0))
        fill.putpixel((x-x0,y-y0), (*colors[step],255))
    fill.save(OUT / f'{name}-fill.png')
    print(name, 'frame fill bounds', (x0,y0,x1-x0,y1-y0))

for name, crop, seed, colors in (
    ('health', (0,0,455,145), (250,80), [(255,147,147),(248,90,104),(226,47,74),(187,28,58),(125,21,43)]),
    ('experience', (0,150,455,293), (250,80), [(151,247,255),(77,218,255),(20,167,238),(13,116,190),(13,67,126)]),
):
    frame = player.crop(crop)
    frame.save(OUT / f'{name}-frame.png')
    gradient_mask(name, well(frame, seed), colors)

# Crop the unused transparent padding, preserving the supplied enemy border.
enemy.crop((0,0,1088,160)).save(OUT / 'enemy-frame.png')
gradient_mask('enemy', {(x,y) for x in range(76,1011) for y in range(51,113)},
              [(255,155,177),(251,91,127),(226,51,93),(175,28,65),(105,19,43)])
