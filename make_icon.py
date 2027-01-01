"""Build LegionDim's original icon; requires Pillow only when regenerating assets."""
from io import BytesIO
from pathlib import Path
import struct

from PIL import Image, ImageDraw

ROOT = Path(__file__).resolve().parent
SIZES = (16, 20, 24, 32, 40, 48, 64, 128, 256)


def render(size):
    """A luminous keyboard with five broad beams above the keys."""
    small = size <= 32
    scale = size * 8 / 64
    edge = size * 8
    image = Image.new("RGBA", (edge, edge))
    draw = ImageDraw.Draw(image)

    def rect(coords, radius, color):
        x, y, right, bottom = (round(v * scale) for v in coords)
        draw.rounded_rectangle((x, y, right - 1, bottom - 1),
                               round(radius * scale), fill=color)

    ink = "#101038"
    colors = ("#00DCFF", "#22FFB8", "#FFF746", "#FF618C", "#FF34DC")
    beams = [(5, 16, 12, 20), (16, 7, 20, 15), (32, 4, 32, 14),
             (48, 7, 44, 15), (59, 16, 52, 20)]
    for (x, y, u, v), color in zip(beams, colors):
        for radius, fill in ((4, ink), (3 if small else 2.8, color)):
            draw.line(tuple(round(n * scale) for n in (x, y, u, v)),
                      fill=fill, width=round(2 * radius * scale))
            for a, b in ((x, y), (u, v)):
                rect((a-radius, b-radius, a+radius, b+radius), radius, fill)

    rect((0, 24, 64, 64), 10, ink)
    rect((1, 25, 63, 62), 9, "#6462FF")
    rect((1, 24, 63, 60), 9, "#F4FCFF")
    rect((4, 27, 60, 57), 6, ink)
    if small:
        for x, color in zip((8, 25, 42), colors[::2]):
            rect((x, 32, x+14, 43), 2, color)
        rect((16, 47, 48, 53), 3, "#FFFFFF")
    else:
        for i, color in enumerate(colors):
            x = 8 + 10 * i
            rect((x, 31, x+8, 40), 2, color)
        rect((8, 44, 16, 52), 2, "#459AFF")
        rect((18, 44, 46, 52), 2, "#FFFFFF")
        rect((48, 44, 56, 52), 2, "#B97AFF")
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
    for theme, background in (("light", "#F5F7FA"), ("dark", "#182028")):
        strip = Image.new("RGB", (432, 160), background)
        for x, size in zip((16, 168, 256, 312, 360, 400), (128, 64, 32, 24, 20, 16)):
            strip.paste(images[size], (x, (160-size)//2), images[size])
        strip.save(ROOT / "docs" / f"icon-{theme}.png")
    print("Created LegionDim.ico with sizes: " + ", ".join(map(str, SIZES)))


if __name__ == "__main__":
    main()
