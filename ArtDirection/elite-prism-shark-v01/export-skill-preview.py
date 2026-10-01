"""Package unmodified Unity camera frames into the skill preview GIF."""
from pathlib import Path
from PIL import Image

folder = Path(__file__).resolve().parent
frames = [Image.open(path).convert("RGB") for path in sorted((folder / "skill-frames").glob("frame-*.png"))]
durations = [40 if i % 3 == 2 else 30 for i in range(len(frames))]
durations[-1] += 600
frames[0].save(folder / "prism-cross-cut.gif", save_all=True, append_images=frames[1:],
               duration=durations, loop=0, disposal=2, optimize=False)
for frame in frames:
    frame.close()
