"""Draws the signs of the symmetry: the ship from behind with each copy around it, and the chain, whole and open.

Run it with Python and Pillow from the project root: python Assets/UI/Icons/Source~/copies.py Assets/UI/Icons
"""
import math
import pathlib
import sys

from PIL import Image, ImageDraw

SIZE = 96
FINE = 8
UNIT = SIZE * FINE / 24
STROKE = 1.85
# Where the copies are, in degrees from the right and against the clock.
COPIES = {1: [], 2: [0, 180], 3: [-90, 30, 150], 4: [45, 135, 225, 315], 6: [0, 60, 120, 180, 240, 300]}


def disc(draw, x, y, radius, fill):
    draw.ellipse([(v * UNIT) for v in (x - radius, y - radius, x + radius, y + radius)], fill=fill)


def copies(angles):
    image = Image.new("L", (SIZE * FINE,) * 2, 0)
    draw = ImageDraw.Draw(image)
    disc(draw, 12, 12, 4.6 if angles else 8.4, 255)
    disc(draw, 12, 12, (4.6 if angles else 8.4) - STROKE, 0)
    if not angles:
        disc(draw, 12, 12, 2.7, 255)
    for angle in angles:
        turn = math.radians(angle)
        disc(draw, 12 + 8.9 * math.cos(turn), 12 - 8.9 * math.sin(turn), 2.5, 255)
    return image


def chain(apart):
    image = Image.new("L", (SIZE * FINE,) * 2, 0)
    for side in (-1, 1):
        link = Image.new("L", image.size, 0)
        draw = ImageDraw.Draw(link)
        middle = 12 + side * (5.6 if apart else 4.1)
        for inset, fill in ((0, 255), (STROKE, 0)):
            box = (middle - 5.4 + inset, 8.2 + inset, middle + 5.4 - inset, 15.8 - inset)
            draw.rounded_rectangle([v * UNIT for v in box], (3.8 - inset) * UNIT, fill=fill)
        if apart:
            # Open where the other one was.
            low, high = sorted((12 + side * 2.6, 12 - side * 3))
            draw.rectangle([low * UNIT, 0, high * UNIT, 24 * UNIT], fill=0)
        image = Image.composite(Image.new("L", image.size, 255), image, link)
    return image.rotate(45, Image.BICUBIC)


def save(image, path):
    alpha = image.resize((SIZE, SIZE), Image.LANCZOS)
    white = Image.new("RGBA", alpha.size, (255, 255, 255, 0))
    white.putalpha(alpha)
    white.save(path, optimize=True)


def main():
    folder = pathlib.Path(sys.argv[1])
    for count, angles in COPIES.items():
        save(copies(angles), folder / f"copies-{count}.png")
    save(chain(False), folder / "chain.png")
    save(chain(True), folder / "chain-open.png")


if __name__ == "__main__":
    main()
