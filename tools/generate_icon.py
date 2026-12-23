"""Generate the application icon. Requires Pillow; the generated .ico is committed."""

from pathlib import Path

from PIL import Image, ImageDraw, ImageFont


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

font = ImageFont.truetype(r"C:\Windows\Fonts\segoeuib.ttf", 535)
text = "¥"
bbox = draw.textbbox((0, 0), text, font=font)
text_width = bbox[2] - bbox[0]
text_height = bbox[3] - bbox[1]
position = ((SIZE - text_width) / 2 - bbox[0], (SIZE - text_height) / 2 - bbox[1] - 22)
draw.text(position, text, font=font, fill=(248, 250, 252, 255))

final = image.resize((256, 256), Image.Resampling.LANCZOS)
final.save(
    ASSETS / "App.ico",
    format="ICO",
    sizes=[(16, 16), (20, 20), (24, 24), (32, 32), (40, 40), (48, 48), (64, 64), (128, 128), (256, 256)],
)
final.save(ROOT / "tools" / "icon-preview.png")
print("Generated:", ASSETS / "App.ico")
