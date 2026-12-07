#!/usr/bin/env python3
"""Generate Data/circle-mask.png: the crop cut-out for circle icon slots.

A deterministic, anti-aliased inscribed circle at the same 1024x1024 RGBA
resolution as Data/icon-mask.png: a 4x supersampled ellipse, box-
downsampled. The mask is an alpha mask only (white inside, transparent
outside), so alpha carries the shape; IconMask decoding reads any PNG.
"""

import pathlib

from PIL import Image, ImageDraw

SIZE = 1024
SUPERSAMPLE = 4
OUTPUT = pathlib.Path(__file__).resolve().parent.parent / "Data" / "circle-mask.png"


def main():
    large = SIZE * SUPERSAMPLE
    image = Image.new("RGBA", (large, large), (255, 255, 255, 0))
    draw = ImageDraw.Draw(image)
    draw.ellipse((0, 0, large - 1, large - 1), fill=(255, 255, 255, 255))
    mask = image.resize((SIZE, SIZE), Image.BOX)
    mask.save(OUTPUT, format="PNG")
    print(f"{OUTPUT}: {SIZE}x{SIZE}, {OUTPUT.stat().st_size} bytes")


if __name__ == "__main__":
    main()
