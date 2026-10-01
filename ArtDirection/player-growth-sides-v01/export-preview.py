"""Encode unmodified Unity camera frames as a looping growth preview."""
from pathlib import Path
from PIL import Image

folder = Path(__file__).resolve().parent
frames = [Image.open(path).convert("RGB") for path in sorted((folder / "frames").glob("frame-*.png"))]
durations = [40 if i % 3 == 2 else 30 for i in range(len(frames))]
durations[-1] += 500
frames[0].save(folder / "side-growth.gif", save_all=True, append_images=frames[1:],
               duration=durations, loop=0, disposal=2, optimize=False)
for frame in frames:
    frame.close()
