"""Generate the application icon. Requires Pillow; the generated .ico is committed."""

from pathlib import Path

from PIL import Image, ImageDraw


ROOT = Path(__file__).resolve().parents[1]
ASSETS = ROOT / "TokenMonitor" / "Assets"
ASSETS.mkdir(parents=True, exist_ok=True)

SIZE = 1024


def lerp(a, b, t):
    return tuple(round(x + (y - x) * t) for x, y in zip(a, b))


image = Image.new("RGBA", (SIZE, SIZE), (0, 0, 0, 0))
gradient = Image.new("RGBA", (SIZE, SIZE))
pixels = gradient.load()
start = (13, 25, 45)
end = (22, 54, 78)
for y in range(SIZE):
    for x in range(SIZE):
        t = (x * 0.34 + y * 0.66) / SIZE
        r, g, b = lerp(start, end, t)
        pixels[x, y] = (r, g, b, 255)

mask = Image.new("L", (SIZE, SIZE), 0)
ImageDraw.Draw(mask).rounded_rectangle((36, 36, SIZE - 36, SIZE - 36), radius=238, fill=255)
image.paste(gradient, (0, 0), mask)

draw = ImageDraw.Draw(image)
# Subtle inner border
draw.rounded_rectangle((48, 48, SIZE - 48, SIZE - 48), radius=228, outline=(120, 190, 220, 70), width=10)
# Accent ring
ring_box = (160, 160, SIZE - 160, SIZE - 160)
draw.ellipse(ring_box, outline=(45, 212, 191, 255), width=58)
# Small bright dot at the ring's lower-right, like a live indicator
dot_center = (825, 782)
draw.ellipse(
    (dot_center[0] - 58, dot_center[1] - 58, dot_center[0] + 58, dot_center[1] + 58),
    fill=(13, 25, 45, 255),
)
draw.ellipse(
    (dot_center[0] - 34, dot_center[1] - 34, dot_center[0] + 34, dot_center[1] + 34),
    fill=(190, 242, 100, 255),
)

# Three ascending usage bars: a currency-neutral meter instead of a currency sign.
bars = [
    ((364, 580, 442, 700), (226, 232, 240, 255)),
    ((473, 500, 551, 700), (226, 232, 240, 255)),
    ((582, 410, 660, 700), (190, 242, 100, 255)),
]
for box, color in bars:
    draw.rounded_rectangle(box, radius=30, fill=color)

final = image.resize((256, 256), Image.Resampling.LANCZOS)
final.save(
    ASSETS / "App.ico",
    format="ICO",
    sizes=[(16, 16), (20, 20), (24, 24), (32, 32), (40, 40), (48, 48), (64, 64), (128, 128), (256, 256)],
)
final.save(ROOT / "tools" / "icon-preview.png")
print("Generated:", ASSETS / "App.ico")
