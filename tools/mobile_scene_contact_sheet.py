"""Collect isolated Unity captures for visual layout review (no APK build)."""
from pathlib import Path
from PIL import Image, ImageDraw, ImageFont

root = Path(__file__).resolve().parents[1] / "artifacts/mobile-layout"
states = ("title", "loading", "song", "gameplay", "pause", "result", "overlay")
sizes = ("1920x1080", "2376x968", "1440x1080", "1080x1080", "2560x720")
cell_width, cell_height = 420, 300
canvas = Image.new("RGB", (cell_width * len(sizes), cell_height * len(states)), "#151724")
draw = ImageDraw.Draw(canvas)
font = ImageFont.truetype("C:/Windows/Fonts/arial.ttf", 18)
for row, state in enumerate(states):
    for column, size in enumerate(sizes):
        source = root / "all-scenes" / f"{state}-{size}.png"
        with Image.open(source) as capture:
            capture = capture.convert("RGB")
            capture.thumbnail((cell_width - 12, cell_height - 36), Image.Resampling.LANCZOS)
            x = column * cell_width + (cell_width - capture.width) // 2
            y = row * cell_height + 30 + (cell_height - 36 - capture.height) // 2
            canvas.paste(capture, (x, y))
        draw.text((column * cell_width + 8, row * cell_height + 6), f"{state} / {size}", font=font, fill="white")
output = root / "all-scenes-overview.png"
canvas.save(output)
print(output)
