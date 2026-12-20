"""Build the static, multi-resolution Windows icon. Requires Pillow at build time."""
import io
import struct
from pathlib import Path
from PIL import Image, ImageDraw


def frame(size):
    scale = 8
    canvas = Image.new("RGBA", (size * scale, size * scale))
    draw = ImageDraw.Draw(canvas)

    def px(x):
        return round(x * size * scale / 16)

    def polygon(points, color):
        draw.polygon([(px(x), px(y)) for x, y in points], fill=color)

    def rounded(box, radius, color):
        draw.rounded_rectangle(tuple(px(x) for x in box), radius=px(radius), fill=color)

    red = "#CA2925"
    white = "#FFF7EE"
    polygon([(4.5, 0.5), (11.5, 0.5), (15.5, 4.5), (15.5, 11.5),
             (11.5, 15.5), (4.5, 15.5), (0.5, 11.5), (0.5, 4.5)], red)
    rounded((4.9, 6.1, 11.9, 12.6), 2, white)
    for x, y in [(5.4, 4.4), (7.1, 3.0), (8.8, 3.7), (10.5, 4.7)]:
        rounded((x, y, x + 1.4, 9.2), .68, white)
    polygon([(4.4, 6.8), (6.3, 8.4), (6.3, 11.8), (4.8, 10.2), (3.55, 7.9)], white)
    rounded((3.45, 6.6, 5.05, 8.25), .74, white)
    for x in (7.2, 9.15):
        rounded((x, 8.55, x + 1.02, 11.1), .46, red)

    out = io.BytesIO()
    canvas.resize((size, size), Image.Resampling.LANCZOS).save(out, "PNG", optimize=True)
    return out.getvalue()


sizes = (16, 20, 24, 32, 40, 48, 64, 128, 256)
images = [frame(size) for size in sizes]
table = bytearray(struct.pack("<HHH", 0, 1, len(sizes)))
offset = 6 + 16 * len(sizes)
for size, image in zip(sizes, images):
    table += struct.pack("<BBBBHHII", size % 256, size % 256, 0, 0, 1, 32, len(image), offset)
    offset += len(image)
(Path(__file__).resolve().parents[1] / "assets" / "notnow.ico").write_bytes(table + b"".join(images))
