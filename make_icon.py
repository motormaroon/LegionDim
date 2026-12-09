"""Build LegionDim's original icon; requires Pillow only when regenerating assets."""
from io import BytesIO
from pathlib import Path
import math
import struct

from PIL import Image, ImageDraw, ImageFilter

ROOT = Path(__file__).resolve().parent
SIZES = (16, 20, 24, 32, 40, 48, 64, 128, 256)


def render(size):
    scale = size * 4 / 64
    edge = size * 4

    def box(coords):
        return tuple(round(v * scale) for v in coords)

    image = Image.new("RGBA", (edge, edge))
    mask = Image.new("L", (edge, edge))
    ImageDraw.Draw(mask).rounded_rectangle(box((2, 2, 62, 62)), radius=round(15 * scale), fill=255)
    backdrop = Image.new("RGBA", (edge, edge))
    pixels = backdrop.load()
    for y in range(edge):
        for x in range(edge):
            t = (x + y) / (2 * edge)
            pixels[x, y] = (round(41 - 27 * t), round(35 - 12 * t), round(83 - 40 * t), 255)
    image.paste(backdrop, (0, 0), mask)
    draw = ImageDraw.Draw(image)
    draw.rounded_rectangle(box((2.5, 2.5, 61.5, 61.5)), radius=round(14.5 * scale), outline="#8474CD", width=max(1, round(.8 * scale)))

    # A restrained turquoise underglow, visible at Explorer sizes.
    if size >= 32:
        glow = Image.new("RGBA", (edge, edge))
        ImageDraw.Draw(glow).rounded_rectangle(box((12, 31, 52, 51)), radius=round(5 * scale), outline=(45, 225, 207, 65), width=round(3 * scale))
        image = Image.alpha_composite(image, glow.filter(ImageFilter.GaussianBlur(3 * scale)))
        draw = ImageDraw.Draw(image)

    # Half-lit sun: brightness control, with a dark right half for dimming.
    amber = "#FFC75C"
    sun = box((26.5, 12.5, 37.5, 23.5))
    draw.ellipse(sun, fill="#855777", outline=amber, width=max(1, round(1.8 * scale)))
    draw.pieslice(sun, 90, 270, fill=amber)
    for degrees in (200, 240, 270, 300, 340):
        angle = math.radians(degrees)
        points = [(32 + math.cos(angle) * r, 18 + math.sin(angle) * r) for r in (9.3, 11.5)]
        points = [tuple(round(v * scale) for v in point) for point in points]
        width = max(1, round((2.2 if size <= 24 else 1.8) * scale))
        draw.line(points, fill=amber, width=width)
        for px, py in points:
            radius = width / 2
            draw.ellipse((px - radius, py - radius, px + radius, py + radius), fill=amber)

    cyan = "#82F2DD"
    draw.rounded_rectangle(box((10, 29, 54, 52)), radius=round(5 * scale), fill="#102F3B", outline=cyan, width=max(1, round(2.3 * scale)))
    if size <= 24:
        for x, color in zip((17, 29, 41), ("#5ECFFF", "#C29AFF", "#FF8EBB")):
            draw.rounded_rectangle(box((x, 35, x + 6, 41)), radius=max(1, round(1 * scale)), fill=color)
        draw.rounded_rectangle(box((24, 45, 40, 47)), radius=max(1, round(1 * scale)), fill="#FFD478")
    else:
        for x, color in zip((16, 25, 34, 43), ("#5ECFFF", "#82F2DD", "#C29AFF", "#FF8EBB")):
            draw.rounded_rectangle(box((x, 35, x + 5, 40)), radius=round(1.2 * scale), fill=color)
        for x, end, color in ((16, 20, "#5ECFFF"), (24, 40, "#FFD478"), (44, 48, "#FF8EBB")):
            draw.rounded_rectangle(box((x, 44, end, 47)), radius=round(1.1 * scale), fill=color)
    return image.resize((size, size), Image.Resampling.LANCZOS)


def main():
    images = {size: render(size) for size in SIZES}
    payloads = []
    for size, image in images.items():
        buffer = BytesIO()
        image.save(buffer, format="PNG")
        payloads.append((size, buffer.getvalue()))
    offset = 6 + 16 * len(payloads)
    entries = []
    for size, payload in payloads:
        entries.append(struct.pack("<BBBBHHII", size % 256, size % 256, 0, 0, 1, 32, len(payload), offset))
        offset += len(payload)
    (ROOT / "LegionDim.ico").write_bytes(struct.pack("<HHH", 0, 1, len(payloads)) + b"".join(entries) + b"".join(payload for _, payload in payloads))
    images[256].save(ROOT / "LegionDim.png")
    render(96).save(ROOT / "LegionDim-preview.png")

    # Inspect the actual tray frames on both common Windows taskbar colours.
    sheet = Image.new("RGB", (360, 144), "#F5F7FA")
    draw = ImageDraw.Draw(sheet)
    draw.rectangle((0, 72, 360, 144), fill="#182028")
    for row in range(2):
        for i, size in enumerate((16, 20, 24, 32, 48)):
            image = images[size]
            sheet.paste(image, (24 + i * 68, row * 72 + (72 - size) // 2), image)
    sheet.save(ROOT / "icon-sizes.png")
    print("Created LegionDim.ico with sizes: " + ", ".join(map(str, SIZES)))


if __name__ == "__main__":
    main()
