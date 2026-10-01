"""Package two revised effects from unmodified Unity replay frames."""
from pathlib import Path
from PIL import Image, ImageDraw, ImageFont

folder = Path(__file__).resolve().parent
font = ImageFont.truetype("C:/Windows/Fonts/msyh.ttc", 23)
small = ImageFont.truetype("C:/Windows/Fonts/msyh.ttc", 16)

def label(image):
    draw = ImageDraw.Draw(image)
    draw.text((22, 16), "H  触腕横扫", font=font, fill="#7ee6ee")
    draw.text((582, 16), "K  墨蓝粒子喷射", font=font, fill="#7ab3d5")
    draw.text((22, 333), "一根触手放大伸出 · 扁 C 形挥击", font=small, fill="#9db6c1")
    draw.text((582, 333), "墨滴喷溅 · 细碎粒子 · 水中扩散", font=small, fill="#9db6c1")

frames = []
for path in sorted((folder / "frames").glob("frame-*.png")):
    with Image.open(path) as source:
        frame = Image.new("RGB", (1120, 360), "#04141e")
        frame.paste(source.crop((0, 0, 560, 360)), (0, 0))
        frame.paste(source.crop((0, 360, 560, 720)), (560, 0))
    label(frame)
    frames.append(frame)
palette_source = Image.new("RGB", (1120, 360 * 5))
for row, index in enumerate((0, 12, 20, 35, 60)):
    palette_source.paste(frames[index], (0, row * 360))
palette = palette_source.quantize(colors=256, dither=Image.Dither.NONE)
encoded = [frame.quantize(palette=palette, dither=Image.Dither.NONE) for frame in frames]
durations = [34 if i % 3 == 1 else 33 for i in range(len(encoded))]
durations[-1] += 550
encoded[0].save(folder / "sweep-ink-preview.gif", save_all=True, append_images=encoded[1:],
                duration=durations, loop=0, disposal=2, optimize=False)
overview = Image.new("RGB", (1120, 360), "#04141e")
with Image.open(folder / "active-0.png") as source:
    overview.paste(source.convert("RGB"), (0, 0))
with Image.open(folder / "active-2.png") as source:
    overview.paste(source.convert("RGB"), (560, 0))
label(overview)
overview.save(folder / "sweep-ink-overview.png")
for index in (10, 12, 14, 17, 21, 28, 39, 58):
    frames[index].save(folder / ("sample-" + str(index) + ".png"))
print(folder / "sweep-ink-preview.gif")
print(folder / "sweep-ink-overview.png")
