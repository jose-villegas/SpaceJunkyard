"""Makes the sky pictures and the stars of the flight. From the project root, with numpy, scipy and pillow:

    python "Assets/Art/Source~/skies.py"

Unity ignores this folder. start.png and yard.png are the painted skies, stars and halos included, in the encoding of
Sky.shader.

The flight can look anywhere, so its sky lies all around: SkyAround.shader draws the first picture's sky without its stars
from a small cube, and StarDust.shader draws stars of its own over it from one mesh, each as wide on the screen wherever it
is. The view a flight opens with has the stars of "flight stars.csv": places as the tangent of the angle from the middle of
that view, x to the right and y up. The others are strewn here.

In flight a star must never look like something to fly to. Zoomed out, a ship is 5.5 of 720 lines across, and nothing a
player can reach is a pale, dim point without a halo. FlightSkyTests holds the limits.
"""
import csv
import math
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
# What the opening view of a flight sees of the sky at most, as a tangent, and how far down it looks.
RIGHT, TOP = 402 / 260, 151 / 260
# As far to the side as the widest phones show. The stars beyond would stand crowded for a view that looks right at them.
WIDEST = 1.36
DOWN = math.radians(60)
# Lines and columns of each side of the cube. It holds nothing but soft colours.
SIDE = 64
# Light of the few stars marked bright, and the most and least of the others. This is star dust, where the few do not stand
# out. Two livelier skies were tried: 0.175, 0.1, 0.014 and 0.3, 0.17, 0.03. They need a higher limit in FlightSkyTests.
FEW, MOST, LEAST = 0.055, 0.055, 0.012
TINTS = np.array([(0.86, 0.93, 1), (1, 1, 1), (1, 0.97, 0.92), (0.93, 0.94, 1)])
# As in StarDust.shader: the light of a star whose colour is one.
BRIGHTEST = 0.06
# Stars on a unit of the sphere, from the emptiest places to the fullest, and how close two of them may be. The opening
# view has 115 in its middle and more towards its sides.
SPARSE, DENSE, APART = 110, 330, 0.035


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


def opening(x, y):
    """The direction of a place in the opening view, in the world of the flight."""
    ahead = np.stack([x, y * math.cos(DOWN) - math.sin(DOWN), y * math.sin(DOWN) + math.cos(DOWN)], -1)
    return ahead / np.linalg.norm(ahead, axis=-1, keepdims=True)


def seen(direction):
    """The other way around. Behind the view there is no place."""
    x, y, z = np.moveaxis(direction, -1, 0)
    ahead = z * math.cos(DOWN) - y * math.sin(DOWN)
    with np.errstate(divide="ignore", invalid="ignore"):
        place = np.stack([x, y * math.cos(DOWN) + z * math.sin(DOWN)], -1) / ahead[..., None]
    return np.where(ahead[..., None] > 0, place, np.inf)


def cube():
    """The directions of the six sides in a row, right, left, top, bottom, front and back, as Unity reads them."""
    u, v = np.meshgrid(*[(np.arange(SIDE) + 0.5) / SIDE * 2 - 1] * 2)
    one = np.ones_like(u)
    sides = [(one, -v, -u), (-one, -v, u), (u, one, v), (u, -one, -v), (u, -v, one), (-u, -v, -one)]
    row = np.concatenate([np.stack(side, -1) for side in sides], 1)
    return row / np.linalg.norm(row, axis=-1, keepdims=True)


def around(picture):
    """The sky in the opening view, again on the far side, and between the two what their edges fade into."""
    high, wide = picture.shape[:2]

    def at(x, y):
        return picture[((TOP - y) / (2 * TOP) * high).astype(int).clip(0, high - 1),
                       ((x + RIGHT) / (2 * RIGHT) * wide).astype(int).clip(0, wide - 1)]

    along, up = np.linspace(-RIGHT, RIGHT, 160), np.linspace(-TOP, TOP, 60)
    x = np.concatenate([along, along, np.full(60, -RIGHT), np.full(60, RIGHT)])
    y = np.concatenate([np.full(160, -TOP), np.full(160, TOP), up, up])
    edge, colours = opening(x, y), at(x, y)
    direction = cube()
    sky = np.zeros((*direction.shape[:2], 3))
    weight = np.zeros(direction.shape[:2])
    for side in (1, -1):
        near = 1 / (1e-5 + 2 - 2 * direction @ (side * edge).T) ** 1.5
        sky += near @ colours
        weight += near.sum(-1)
    sky /= weight[..., None]
    for side in (1, -1):
        place = seen(side * direction)
        inside = (np.abs(place[..., 0]) <= RIGHT) & (np.abs(place[..., 1]) <= TOP)
        sky[inside] = at(place[inside][:, 0], place[inside][:, 1])
    return sky


def strew(random, taken):
    """Stars for all of the sky but the opening view, in thin and in full regions that blend."""
    waves = random.normal(size=(6, 3)) * 1.6
    turns = random.random(6) * 2 * math.pi
    stars = list(taken)
    # As many throws as would fill the sphere with the fullest region.
    throws = random.normal(size=(int(DENSE * 4 * math.pi), 3))
    for star in throws / np.linalg.norm(throws, axis=1, keepdims=True):
        fullness = 0.5 + 0.5 * math.tanh(np.sin(waves @ star + turns).sum() / 1.7)
        x, y = seen(star)
        if random.random() * DENSE > SPARSE + (DENSE - SPARSE) * fullness or abs(x) <= WIDEST and abs(y) <= TOP:
            continue
        if np.min(np.linalg.norm(np.array(stars) - star, axis=1)) > APART:
            stars.append(star)
    return np.array(stars[len(taken):])


def strength_of(random, bright):
    return FEW if bright else LEAST * (MOST / LEAST) ** (random.random() ** 2.2)


def flight():
    sky = resize(without_stars(light(SOURCE / "start.png"))[256:1024])
    pixels = np.asarray(around(sky)) / DARKNESS
    gamma = np.where(pixels <= 0.0031308, pixels * 12.92, 1.055 * pixels ** (1 / 2.4) - 0.055)
    Image.fromarray(np.round(gamma * 255).clip(0, 255).astype("u1"), "RGB").save(CLAY / "DeepField flight.png", optimize=True)

    random = np.random.default_rng(1)
    places, colours = [], []
    with open(SOURCE / "flight stars.csv", encoding="utf-8") as stars:
        for star in csv.DictReader(stars):
            x, y = float(star["x"]), float(star["y"])
            strength = strength_of(random, star["bright"] == "1")
            if abs(x) < 0.4 and abs(y) < 0.3:
                strength = min(strength, 0.6 * MOST)  # Calm around the ship.
            tint = TINTS[random.integers(len(TINTS))]
            if abs(x) <= WIDEST:
                places.append(opening(x, y))
                colours.append(strength * tint)
    bright = sum(max(colour) >= FEW for colour in colours) / len(colours)
    for star in strew(random, places):
        places.append(star)
        colours.append(strength_of(random, random.random() < bright) * TINTS[random.integers(len(TINTS))])
    write(np.array(places, "<f4"), np.array(colours) / BRIGHTEST)


def write(places, colours, name="Star dust.asset"):
    """A square for each star: where it is, its colour, and which corner."""
    corners = np.array([(-1, -1), (-1, 1), (1, 1), (1, -1)], "<f4")
    data = np.zeros((len(places), 4), [("place", "<f4", 3), ("colour", "u1", 4), ("corner", "<f4", 2)])
    data["place"] = places[:, None]
    data["colour"][..., :3] = np.round(colours * 255)[:, None]
    data["colour"][..., 3] = 255
    data["corner"] = corners
    order = (np.arange(len(places))[:, None] * 4 + [0, 1, 2, 0, 2, 3]).astype("<u2")
    text = (SOURCE / "mesh.yaml").read_text(encoding="utf-8")
    for key, value in {"NAME": name.split(".")[0], "INDICES": order.size, "VERTICES": data.size, "BYTES": data.nbytes,
                       "ORDER": order.tobytes().hex(), "DATA": data.tobytes().hex()}.items():
        text = text.replace(f"<{key}>", str(value))
    (CLAY / name).write_text(text, encoding="utf-8", newline="\n")


if __name__ == "__main__":
    save(resize(light(SOURCE / "start.png")), "DeepField.png")
    save(resize(light(SOURCE / "yard.png")), "DeepField yard.png")
    flight()
