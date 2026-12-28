"""Draws the app icon: a dock with three apps, the middle one raised, on a colourful screen.
Usage: py tools/make-icon.py [preview.png]   (needs Pillow)"""
import sys
from pathlib import Path
from PIL import Image, ImageDraw, ImageFilter

def rounded(size, box, r):
    m = Image.new("L", (size, size), 0)
    ImageDraw.Draw(m).rounded_rectangle(box, r, fill=255)
    return m

def draw(px):
    k = 8 if px <= 64 else 4
    s, small = px * k, px <= 32
    pad = s * (0.02 if small else 0.045)
    tile = rounded(s, (pad, pad, s - pad, s - pad), s * 0.225)
    stops = [(0.0, (38, 198, 218)), (0.5, (62, 110, 250)), (1.0, (150, 84, 240))]
    grad = Image.new("RGB", (64, 64))
    for y in range(64):
        for x in range(64):
            t = (x * 0.45 + y) / (63 * 1.45)
            for (a, ca), (b, cb) in zip(stops, stops[1:]):
                if t <= b:
                    f = (t - a) / (b - a)
                    grad.putpixel((x, y), tuple(round(p + (q - p) * f) for p, q in zip(ca, cb)))
                    break
    img = grad.resize((s, s), Image.BICUBIC).convert("RGBA")
    bar = rounded(s, (s * 0.12, s * 0.56, s * 0.88, s * 0.84), s * 0.09)
    if not small:
        img.paste((20, 10, 50), (0, 0, s, s), bar.filter(ImageFilter.GaussianBlur(s * 0.03)).point(lambda v: v * 0.45))
    img.paste((10, 10, 13), (0, 0, s, s), bar)
    base = s * 0.785
    for cx, size, colour in ((0.27, 0.165, (255, 159, 10)), (0.5, 0.33, (255, 255, 255)), (0.73, 0.165, (48, 209, 88))):
        w = s * size
        img.paste(colour, (0, 0, s, s), rounded(s, (s * cx - w / 2, base - w, s * cx + w / 2, base), w * 0.27))
    img.putalpha(tile)
    return img.resize((px, px), Image.LANCZOS)

sizes = [16, 20, 24, 32, 40, 48, 64, 128, 256]
images = [draw(p) for p in sizes]
images[-1].save(Path(__file__).parent.parent / "src" / "FluidDock" / "app.ico", format="ICO", sizes=[(p, p) for p in sizes], append_images=images[:-1])
if len(sys.argv) > 1:
    images[-1].save(sys.argv[1])
