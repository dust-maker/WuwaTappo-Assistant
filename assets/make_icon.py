"""Draw the original Tappo helper icon. Run with Python 3 and Pillow."""

from io import BytesIO
from pathlib import Path
from struct import pack

from PIL import Image, ImageColor, ImageDraw


SIZES = (16, 20, 24, 32, 40, 48, 64, 128, 256)
INK = "#112540"


def artwork(size):
    # 64-unit drawing grid. Simplify the silhouette for small taskbar icons.
    k = 16
    side = 64 * k
    small = size < 32
    canvas = Image.new("RGBA", (side, side))
    pen = ImageDraw.Draw(canvas)

    def box(coords, radius, fill):
        left, top, right, bottom = [round(x * k) for x in coords]
        pen.rounded_rectangle((left, top, right - 1, bottom - 1),
                              round(radius * k), fill=fill)

    def glow(coords, radius, upper, lower):
        left, top, right, bottom = [round(x * k) for x in coords]
        width, height = right - left, bottom - top
        band = Image.new("RGB", (1, 2))
        band.putdata([ImageColor.getrgb(upper), ImageColor.getrgb(lower)])
        mask = Image.new("L", (width, height))
        ImageDraw.Draw(mask).rounded_rectangle((0, 0, width - 1, height - 1),
                                               round(radius * k), fill=255)
        canvas.paste(band.resize((width, height), Image.Resampling.BILINEAR),
                     (left, top), mask)

    def poly(coords, fill):
        pen.polygon([(round(x * k), round(y * k)) for x, y in coords], fill)

    def coin_star(x, y, r, color):
        a = r * .32
        poly([(x, y - r), (x + a, y - a), (x + r, y), (x + a, y + a),
              (x, y + r), (x - a, y + a), (x - r, y), (x - a, y - a)], color)

    # Lower cabinet, lid and the dark seam between them.
    box((2, 24, 62, 59), 8, INK)
    box((0, 6, 64, 36), 14, INK)
    box((0, 21, 64, 35), 3, INK)
    glow((4, 10, 60, 30), 10, "#FFF592", "#FFB62E")
    box((4, 21, 60, 30), 1, "#FFBB34")
    if not small:
        box((6, 28, 58, 30), .8, "#FFDA56")
        box((13, 11, 45, 13), 1, "#FFF9C0")
        box((4.8, 23, 59.2, 25.5), .7, "#F6A025")
    glow((6, 35, 58, 55), 4, "#FFC94B", "#EF8024")
    box((6, 35, 58, 42), 0, "#FFBA30")
    box((6, 35, 58, 37 if not small else 38), 0, "#CD641B")
    if not small:
        box((7, 51, 57, 54), 1.5, "#FFCA47")
    # Vertical brass straps with broad highlights, kept legible at 16 px.
    for x in (12, 46):
        box((x - 1, 13, x + 6, 30), 0, "#CC6A24")
        box((x - 1, 35, x + 6, 55), 0, "#C56222")
        glow((x, 10, x + 5, 30), 0, "#FFFBC6", "#FFE66C")
        glow((x, 35, x + 5, 55), 0, "#FFF188", "#FFCD44")
        if not small:
            box((x + 1.3, 46, x + 3.7, 48.4), 1.2, "#B56220")
    if small:
        box((20, 21, 44, 47), 6, INK)
        box((24, 25, 40, 43), 3, "#FFF6A2")
        box((29, 29, 35, 39), 3, INK)
    else:
        box((21, 22, 43, 46), 5, INK)
        glow((24.5, 25.5, 39.5, 42.5), 2.5, "#FFFCD5", "#FFD854")
        box((28.4, 29, 35.6, 36.2), 3.6, INK)
        poly([(30.4, 34), (33.6, 34), (34.6, 39), (29.4, 39)], INK)
        coin_star(52, 11, 11, INK)
        coin_star(52, 11, 7.5, "#FFF9B9")
    return canvas.resize((size, size), Image.Resampling.LANCZOS)


def frame(icon):
    n = icon.width
    if n == 256:
        data = BytesIO()
        icon.save(data, "PNG", optimize=True)
        return data.getvalue()
    # Native bottom-up 32-bit icon DIB followed by a DWORD-padded AND mask.
    bitmap = icon.transpose(Image.Transpose.FLIP_TOP_BOTTOM)
    pixels = bitmap.tobytes("raw", "BGRA")
    stride = (n + 31) // 32 * 4
    mask = bytearray(stride * n)
    for i, alpha in enumerate(bitmap.getchannel("A").tobytes()):
        if alpha == 0:
            y, x = divmod(i, n)
            mask[y * stride + x // 8] |= 128 >> (x % 8)
    header = pack("<IiiHHIIiiII", 40, n, n * 2, 1, 32, 0, len(pixels), 0, 0, 0, 0)
    return header + pixels + mask


def main():
    directory = bytearray(pack("<HHH", 0, 1, len(SIZES)))
    data = bytearray()
    for n in SIZES:
        block = frame(artwork(n))
        offset = 6 + 16 * len(SIZES) + len(data)
        directory += pack("<BBBBHHII", n % 256, n % 256, 0, 0,
                          1, 32, len(block), offset)
        data += block
    output = Path(__file__).with_name("TappoChest.ico")
    output.write_bytes(directory + data)
    with Image.open(output) as ico:
        assert ico.ico.sizes() == {(n, n) for n in SIZES}
        for n in SIZES:
            ico.ico.getimage((n, n)).load()
    print(output, output.stat().st_size, "bytes", SIZES)


if __name__ == "__main__":
    main()
