"""Package unmodified Unity camera frames as an animated GIF."""
from pathlib import Path
from PIL import Image

folder = Path(__file__).resolve().parent
frames = [Image.open(path).convert("RGB") for path in sorted((folder / "frames").glob("frame-*.png"))]
durations = [20 if index % 3 != 1 else 10 for index in range(len(frames))]
durations[-1] += 500
frames[0].save(folder / "whip-preview.gif", save_all=True, append_images=frames[1:],
               duration=durations, loop=0, disposal=2, optimize=False)
for frame in frames:
    frame.close()
print(folder / "whip-preview.gif")
