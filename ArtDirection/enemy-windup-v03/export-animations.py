from pathlib import Path
from PIL import Image

root = Path(__file__).resolve().parent
for folder in sorted((root / "frames").iterdir()):
    if not folder.is_dir():
        continue
    frames = []
    for source in sorted(folder.glob("frame-*.png")):
        with Image.open(source) as image:
            frames.append(image.convert("RGB").quantize(colors=256, dither=Image.Dither.NONE))
    if frames:
        frames[0].save(root / f"{folder.name}.gif", save_all=True,
                       append_images=frames[1:], duration=42, loop=0, disposal=2)
        print(f"{folder.name}: {len(frames)} frames, {frames[0].size}")
