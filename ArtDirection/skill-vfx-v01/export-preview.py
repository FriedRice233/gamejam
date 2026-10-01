"""Label and package frames rendered by the real Unity skill controllers."""
from pathlib import Path
from PIL import Image, ImageDraw, ImageFont

folder = Path(__file__).resolve().parent
font_path = "C:/Windows/Fonts/msyh.ttc"
title_font = ImageFont.truetype(font_path, 22)
detail_font = ImageFont.truetype(font_path, 15)
labels = [
    ("H  触腕横扫", "水弧向前掠过 · 命中击退", "active-0.png", "#78e7f3"),
    ("J  喷射推进", "后喷水流与位移拖尾", "active-1.png", "#78e7f3"),
    ("被动  更长的触腕", "横扫水弧随实际攻击距离扩大", "passive-2.png", "#78e7f3"),
    ("被动  快速游动", "游动时留下轻盈的水迹", "passive-3.png", "#78e7f3"),
    ("K  墨雾", "墨云逐团扩散 · 留在释放位置", "active-2.png", "#c7a3f0"),
    ("被动  具黏性的触腕", "命中附着黏液 · 减速 2 秒", "passive-5.png", "#8ce9ae"),
    ("L  伪装", "渐隐与水光 · 攻击后解除", "active-3.png", "#c7b8f4"),
    ("被动  高效消化", "绿色吸收粒子与额外回血提示", "passive-7.png", "#8ce9ae"),
]

def caption(image, label, x, y):
    title, detail, _, accent = label
    draw = ImageDraw.Draw(image)
    draw.text((x + 22, y + 17), title, font=title_font, fill=accent)
    draw.text((x + 22, y + 333), detail, font=detail_font, fill="#83a6b6")

gallery = Image.new("RGB", (1120, 1440), "#04141e")
for index, label in enumerate(labels):
    with Image.open(folder / label[2]) as tile:
        x, y = (index % 2) * 560, (index // 2) * 360
        gallery.paste(tile.convert("RGB"), (x, y))
        caption(gallery, label, x, y)
gallery.save(folder / "all-skills.png")

active_labels = [labels[index] for index in (0, 1, 4, 6)]
frames = []
for path in sorted((folder / "frames").glob("frame-*.png")):
    with Image.open(path) as source:
        frame = source.convert("RGB")
    for index, label in enumerate(active_labels):
        caption(frame, label, (index % 2) * 560, (index // 2) * 360)
    frames.append(frame)
# One palette throughout the clip prevents the character palette from flickering.
palette_source = Image.new("RGB", (1120, 720 * 5))
for row, index in enumerate((0, 12, 35, 70, 110)):
    palette_source.paste(frames[index], (0, row * 720))
palette = palette_source.quantize(colors=256, dither=Image.Dither.NONE)
encoded = [frame.quantize(palette=palette, dither=Image.Dither.NONE) for frame in frames]
durations = [34 if index % 3 == 1 else 33 for index in range(len(encoded))]
durations[-1] += 650
encoded[0].save(folder / "skills-preview.gif", save_all=True, append_images=encoded[1:],
                duration=durations, loop=0, disposal=2, optimize=False)
print(folder / "skills-preview.gif")
print(folder / "all-skills.png")
