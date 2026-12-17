#!/usr/bin/env python3
"""Generates src/MultiPrint/Resources/MultiPrint.ico (and a PNG preview).

Usage: python3 tools/make-icon.py [output.ico] [preview.png] [--docs docs/images]
Needs Pillow. Frames: 16-128 px as 32-bit BMP (works everywhere), 256 px as PNG.
--docs also writes the README pictures: icone.png (512 px) and icone-tamanhos.png.
"""
import io
import os
import struct
import sys

from PIL import Image, ImageDraw, ImageFont

SS = 4  # supersampling factor
FONT = "/usr/share/fonts/truetype/dejavu/DejaVuSans-Bold.ttf"


def lerp(a, b, t):
    return tuple(int(round(a[i] + (b[i] - a[i]) * t)) for i in range(len(a)))


def draw_icon(size):
    """Draws the icon at `size` px using a 256-unit design grid."""
    c = size * SS
    k = c / 256.0
    simple = size <= 24

    img = Image.new("RGBA", (c, c), (0, 0, 0, 0))

    def R(x0, y0, x1, y1):
        return [x0 * k, y0 * k, x1 * k - 1, y1 * k - 1]

    # Background: rounded square with a vertical gradient.
    margin = 6 if simple else 12
    radius = 44 if simple else 52
    grad = Image.new("RGBA", (c, c))
    top, bottom = (59, 130, 246, 255), (29, 78, 216, 255)
    gd = ImageDraw.Draw(grad)
    for y in range(c):
        gd.line([(0, y), (c, y)], fill=lerp(top, bottom, y / max(1, c - 1)))
    mask = Image.new("L", (c, c), 0)
    ImageDraw.Draw(mask).rounded_rectangle(R(margin, margin, 256 - margin, 256 - margin), radius=radius * k, fill=255)
    img.paste(grad, (0, 0), mask)

    d = ImageDraw.Draw(img)
    white = (255, 255, 255, 255)
    red = (220, 38, 38, 255)
    navy = (23, 37, 84, 255)

    if simple:
        # One sheet with a red band coming out of a printer.
        d.rounded_rectangle(R(72, 26, 184, 150), radius=8 * k, fill=white)
        d.rectangle(R(72, 26, 184, 74), fill=red)
        d.rounded_rectangle(R(26, 118, 230, 226), radius=26 * k, fill=white)
        d.rounded_rectangle(R(58, 146, 198, 170), radius=6 * k, fill=navy)
        d.ellipse(R(184, 186, 210, 212), fill=(34, 197, 94, 255))
        return img.resize((size, size), Image.LANCZOS)

    # Stack of sheets (back to front).
    shadow = (15, 40, 110, 70)
    sheets = [((106, 24, 202, 150), (205, 220, 247, 255)), ((88, 36, 184, 160), (232, 239, 252, 255)), ((70, 48, 166, 170), white)]
    for (x0, y0, x1, y1), color in sheets:
        d.rounded_rectangle(R(x0 + 3, y0 + 4, x1 + 3, y1 + 4), radius=7 * k, fill=shadow)
        d.rounded_rectangle(R(x0, y0, x1, y1), radius=7 * k, fill=color)

    # Red "PDF" band and text lines on the front sheet.
    d.rectangle(R(70, 60, 166, 96), fill=red)
    font = ImageFont.truetype(FONT, int(25 * k))
    text = "PDF"
    box = d.textbbox((0, 0), text, font=font)
    tw, th = box[2] - box[0], box[3] - box[1]
    d.text((118 * k - tw / 2 - box[0], 78 * k - th / 2 - box[1]), text, font=font, fill=white)
    for y in (106, 118):
        d.rounded_rectangle(R(84, y, 152, y + 6), radius=3 * k, fill=(196, 207, 222, 255))

    # Printer body in front of the sheets.
    d.rounded_rectangle(R(26, 130 + 4, 230, 226 + 5), radius=24 * k, fill=(10, 30, 90, 90))
    d.rounded_rectangle(R(26, 130, 230, 226), radius=24 * k, fill=white)
    d.rounded_rectangle(R(26, 196, 230, 226), radius=24 * k, fill=(226, 232, 242, 255))
    d.rectangle(R(26, 196, 230, 206), fill=(226, 232, 242, 255))
    d.rounded_rectangle(R(56, 150, 200, 166), radius=6 * k, fill=navy)
    d.ellipse(R(190, 176, 206, 192), fill=(34, 197, 94, 255))
    return img.resize((size, size), Image.LANCZOS)


def bmp_frame(img):
    """32-bit BMP DIB (bottom-up BGRA) followed by the 1-bit AND mask."""
    w, h = img.size
    header = struct.pack("<IiiHHIIiiII", 40, w, h * 2, 1, 32, 0, 0, 0, 0, 0, 0)
    pixels = bytearray()
    px = img.load()
    for y in range(h - 1, -1, -1):
        for x in range(w):
            r, g, b, a = px[x, y]
            pixels += bytes((b, g, r, a))
    row = ((w + 31) // 32) * 4
    mask = bytearray()
    for y in range(h - 1, -1, -1):
        bits = bytearray(row)
        for x in range(w):
            if px[x, y][3] == 0:
                bits[x // 8] |= 0x80 >> (x % 8)
        mask += bits
    return header + bytes(pixels) + bytes(mask)


def png_frame(img):
    out = io.BytesIO()
    img.save(out, format="PNG", optimize=True)
    return out.getvalue()


LABEL_FONTS = [
    "/usr/share/fonts/opentype/inter/Inter-Medium.otf",
    "C:/Windows/Fonts/segoeui.ttf",
    "/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf",
]


def label_font(size):
    for path in LABEL_FONTS:
        try:
            return ImageFont.truetype(path, size)
        except OSError:
            pass
    return ImageFont.load_default()


def docs_images(folder):
    """README pictures: the icon at 512 px, and the sizes of the .ico side by side with their labels."""
    os.makedirs(folder, exist_ok=True)
    draw_icon(512).save(os.path.join(folder, "icone.png"), optimize=True)

    sizes = [128, 64, 48, 32, 24, 16]
    margin, gap, base = 16, 48, 144  # base: bottom line of the icons
    sheet = Image.new("RGBA", (2 * margin + sum(sizes) + gap * (len(sizes) - 1), 188), (0, 0, 0, 0))
    text_mask = Image.new("L", sheet.size, 0)
    draw = ImageDraw.Draw(text_mask)
    font = label_font(14)
    x = margin
    for s in sizes:
        sheet.alpha_composite(draw_icon(s), (x, base - s))
        text = "%d px" % s
        draw.text((x + s / 2.0 - draw.textlength(text, font=font) / 2.0, base + 14), text, font=font, fill=255)
        x += s + gap

    # Gray labels drawn through a mask, so their edges stay clean on a transparent background.
    labels = Image.new("RGBA", sheet.size, (139, 148, 158, 255))
    labels.putalpha(text_mask)
    sheet.alpha_composite(labels)
    sheet.save(os.path.join(folder, "icone-tamanhos.png"), optimize=True)


def main():
    args = sys.argv[1:]
    docs = None
    if "--docs" in args:
        i = args.index("--docs")
        docs = args[i + 1]
        del args[i:i + 2]
    ico_path = args[0] if len(args) > 0 else "src/MultiPrint/Resources/MultiPrint.ico"
    preview = args[1] if len(args) > 1 else None
    sizes = [16, 20, 24, 32, 40, 48, 64, 128, 256]
    frames = []
    for s in sizes:
        img = draw_icon(s)
        data = png_frame(img) if s >= 256 else bmp_frame(img)
        frames.append((s, img, data))

    out = bytearray(struct.pack("<HHH", 0, 1, len(frames)))
    offset = 6 + 16 * len(frames)
    for s, _, data in frames:
        dim = 0 if s >= 256 else s
        out += struct.pack("<BBBBHHII", dim, dim, 0, 0, 1, 32, len(data), offset)
        offset += len(data)
    for _, _, data in frames:
        out += data
    with open(ico_path, "wb") as f:
        f.write(out)

    if preview:
        width = sum(s for s, _, _ in frames) + 10 * (len(frames) + 1)
        sheet = Image.new("RGBA", (width, 276), (240, 240, 240, 255))
        x = 10
        for s, img, _ in frames:
            sheet.alpha_composite(img, (x, 10))
            x += s + 10
        sheet.save(preview)
    if docs:
        docs_images(docs)
    print("wrote", ico_path, len(out), "bytes")


if __name__ == "__main__":
    main()
