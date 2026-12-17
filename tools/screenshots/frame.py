#!/usr/bin/env python3
"""Finishes the screenshots taken by capture.ps1: rounded corners and a soft shadow on a
transparent background, as they appear in the README (needs Pillow).

Usage: python tools/screenshots/frame.py <captures-folder> <output-folder>
Files whose names start with "debug-" are skipped.
"""
import os
import sys

from PIL import Image, ImageDraw, ImageFilter

RADIUS = 8        # Windows 11 window corners
TRIM = 1          # the outer pixels of the window bounds show the desktop through the window border
OUTLINE = 36      # opacity of the thin gray outline that takes the place of the window border
MARGIN = 36       # room for the shadow
BLUR = 14
OFFSET = (0, 8)
SHADOW = 80       # shadow opacity (0-255)


def frame(src, dst):
    shot = Image.open(src).convert("RGBA")
    shot = shot.crop((TRIM, TRIM, shot.width - TRIM, shot.height - TRIM))
    w, h = shot.size
    outline = Image.new("RGBA", (w, h), (0, 0, 0, 0))
    ImageDraw.Draw(outline).rounded_rectangle([0, 0, w - 1, h - 1], radius=RADIUS, outline=(0, 0, 0, OUTLINE))
    shot.alpha_composite(outline)
    mask = Image.new("L", (w, h), 0)
    ImageDraw.Draw(mask).rounded_rectangle([0, 0, w - 1, h - 1], radius=RADIUS, fill=255)
    shot.putalpha(mask)

    out = Image.new("RGBA", (w + 2 * MARGIN, h + 2 * MARGIN), (0, 0, 0, 0))
    shadow_mask = Image.new("L", out.size, 0)
    ImageDraw.Draw(shadow_mask).rounded_rectangle(
        [MARGIN + OFFSET[0], MARGIN + OFFSET[1], MARGIN + OFFSET[0] + w - 1, MARGIN + OFFSET[1] + h - 1],
        radius=RADIUS, fill=SHADOW)
    shadow_mask = shadow_mask.filter(ImageFilter.GaussianBlur(BLUR))
    shadow = Image.new("RGBA", out.size, (0, 0, 0, 255))
    shadow.putalpha(shadow_mask)
    out.alpha_composite(shadow)
    out.alpha_composite(shot, (MARGIN, MARGIN))
    out.save(dst, optimize=True)


def main():
    src_dir, dst_dir = sys.argv[1], sys.argv[2]
    os.makedirs(dst_dir, exist_ok=True)
    for name in sorted(os.listdir(src_dir)):
        if name.lower().endswith(".png") and not name.startswith("debug-"):
            frame(os.path.join(src_dir, name), os.path.join(dst_dir, name))
            print(name)


if __name__ == "__main__":
    main()
