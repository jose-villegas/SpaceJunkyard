"""Makes the three sky pictures. From the project root, with numpy, scipy and pillow:

    python "Assets/Art/Source~/skies.py"

Unity ignores this folder. start.png and yard.png are the painted skies, stars and halos included, in the encoding of
Sky.shader. The flight has the first one's sky without its stars, and stars of its own from "flight stars.csv": places as
the tangent of the angle from the middle of the view, x to the right and y up.

In flight a star must never look like something to fly to. Zoomed out, a ship is 5.5 of 720 lines across, and nothing a
player can reach is a pale, dim point without a halo. SkyTests holds the limits.
"""
import csv
import pathlib

import numpy as np
from PIL import Image
from scipy import ndimage

SOURCE = pathlib.Path(__file__).resolve().parent
CLAY = SOURCE.parent / "Clay"
# Powers of two: Unity leaves other sizes with mip levels uncompressed on the desktop.
WIDE, HIGH = 2048, 1024
# As in Sky.shader.
DARKNESS, DOUBLINGS = 0.2, 6
# The sky in flight is 402 by 151 at a distance of 130.
RIGHT, TOP = 402 / 260, 151 / 260
# Light of the few stars marked bright, and the most and least of the others. This is star dust, where the few do not stand
# out. Two livelier skies were tried: 0.175, 0.1, 0.014 and 0.3, 0.17, 0.03. They need a higher limit in SkyTests.
FEW, MOST, LEAST = 0.055, 0.055, 0.012
# Standard deviation of a star. 1.7 pixels across at half its light on a phone with 720 lines, so that it does not flicker.
SIZE = 0.95 * 2 * RIGHT / WIDE
TINTS = np.array([(0.86, 0.93, 1), (1, 1, 1), (1, 0.97, 0.92), (0.93, 0.94, 1)])


def light(path):
    """The light the shader makes of a picture."""
    pixels = np.asarray(Image.open(path).convert("RGBA")) / 255.0
    colour = pixels[..., :3]
    linear = np.where(colour <= 0.04045, colour / 12.92, ((colour + 0.055) / 1.055) ** 2.4)
    return linear * DARKNESS * 2 ** (DOUBLINGS * pixels[..., 3:])


def save(sky, name):
    """As colour up to 0.9, and alpha for how much brighter it is."""
    colour = np.clip(sky, 0, None) / DARKNESS
    most = colour.max(-1, keepdims=True)
    alpha = np.ceil(np.log2(np.maximum(most / 0.9, 1)) / DOUBLINGS * 255)
    linear = colour / 2 ** (DOUBLINGS * alpha / 255)
    gamma = np.where(linear <= 0.0031308, linear * 12.92, 1.055 * linear ** (1 / 2.4) - 0.055)
    pixels = np.dstack([np.round(gamma * 255), alpha]).clip(0, 255).astype("u1")
    Image.fromarray(pixels, "RGBA").save(CLAY / name, optimize=True)


def resize(sky):
    bands = [Image.fromarray(sky[..., band].astype("f4")).resize((WIDE, HIGH), Image.BICUBIC) for band in range(3)]
    return np.dstack([np.asarray(band, "f8") for band in bands])


def without_stars(sky):
    small = [ndimage.median_filter(sky[::4, ::4, band], size=25) for band in range(3)]
    return np.dstack([ndimage.zoom(ndimage.gaussian_filter(band, 12, mode="nearest"), 4, order=1) for band in small])


def flight(name="DeepField flight.png"):
    sky = resize(without_stars(light(SOURCE / "start.png"))[256:1024])
    random = np.random.default_rng(1)
    across, up = 2 * RIGHT / WIDE, 2 * TOP / HIGH
    with open(SOURCE / "flight stars.csv", encoding="utf-8") as stars:
        for star in csv.DictReader(stars):
            x, y = float(star["x"]), float(star["y"])
            strength = FEW if star["bright"] == "1" else LEAST * (MOST / LEAST) ** (random.random() ** 2.2)
            if abs(x) < 0.4 and abs(y) < 0.3:
                strength = min(strength, 0.6 * MOST)  # Calm around the ship.
            tint = TINTS[random.integers(len(TINTS))]
            column, row = int((x + RIGHT) / across), int((TOP - y) / up)
            rows = np.arange(max(row - 8, 0), min(row + 9, HIGH))
            columns = np.arange(max(column - 6, 0), min(column + 7, WIDE))
            beside = (columns + 0.5) * across - RIGHT - x
            above = TOP - (rows + 0.5) * up - y
            spot = np.exp(-(beside[None] ** 2 + above[:, None] ** 2) / (2 * SIZE ** 2))
            sky[rows[0]:rows[-1] + 1, columns[0]:columns[-1] + 1] += strength * spot[..., None] * tint
    save(sky, name)


if __name__ == "__main__":
    save(resize(light(SOURCE / "start.png")), "DeepField.png")
    save(resize(light(SOURCE / "yard.png")), "DeepField yard.png")
    flight()
