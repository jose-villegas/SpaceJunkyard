"""Rebuild the tileable clay: hollows pressed by fingers, a print in most of them, little holes and grain."""
from pathlib import Path
import sys

import numpy as np
from PIL import Image

SIZE = 1024  # texels along the tile
GRAIN = .78  # how strongly the clay materials use the slopes
HOLLOWS = 95
SOFT = .14 / HOLLOWS  # how round the ridges between them are, in squared tile lengths
PRINTS = 70
PATCH = 256  # texels around one print
WAYS = 16  # directions the ridge filter knows


def smooth(low, high, value):
    share = np.clip((value - low) / (high - low), 0, 1)
    return share * share * (3 - 2 * share)


def clouds(random, size, width):
    """Tileable noise of spread 1; the wider, the softer."""
    way = np.fft.fftfreq(size)
    spectrum = np.fft.rfft2(random.standard_normal((size, size)))
    spectrum *= np.exp(-(way[:, None]**2 + np.fft.rfftfreq(size)**2) * (width * 2.2)**2)
    spectrum[0, 0] = 0
    field = np.fft.irfft2(spectrum, s=(size, size))
    return field / field.std()


def around(row, column, size):
    """Texels of a square around a place, over the edges of the tile."""
    return np.ix_(*[(np.arange(size) + int(at) - size // 2) % SIZE for at in (row, column)])


def apart(ways):
    """How far these ways are, the short way over the edges of the tile."""
    ways = np.abs(ways)
    return np.hypot(*np.moveaxis(np.minimum(ways, 1 - ways), -1, 0))


def hollows(random):
    """Higher with the squared distance to the nearest of some points, in texels. Also whose each place is, and 1 on the ridges."""
    points = []
    while len(points) < HOLLOWS:
        place = random.random(2)
        if not points or apart(np.array(points) - place).min() > .62 / HOLLOWS**.5:
            points.append(place)
    bend = [clouds(random, SIZE, 36) * .002 for _ in range(2)]
    y, x = np.mgrid[:SIZE, :SIZE] / SIZE
    away = np.array([((x + bend[0] - at + .5) % 1 - .5)**2 + ((y + bend[1] - down + .5) % 1 - .5)**2 for down, at in points])
    near = away.min(0)
    share = np.exp((near - away) / SOFT)
    total = share.sum(0)
    return (near - SOFT * np.log(total)) * 1.0615 * SIZE, share / total, smooth(.03, .5, near * HOLLOWS)


def holes(random, high):
    """In groups: many and deep on the ridges, few and faint in the hollows, where the finger wiped them."""
    field = np.zeros((SIZE, SIZE))
    group = smooth(.1, 1.9, clouds(random, SIZE, 120))
    y, x = np.mgrid[-16:17, -16:17]
    for row, column in random.integers(0, SIZE, (3600, 2)):
        up = high[row, column]
        if random.random() < .02 * (.25 + 5 * group[row, column]) * (.12 + .88 * up):
            wide = (.0017 + .0025 * random.random()**3) * SIZE
            deep = wide / 2 * random.uniform(.45, 1) * (.3 + .85 * up)
            field[around(row, column, 33)] -= np.exp(-(x**2 + y**2) / wide**2) * deep
    return field


def grain(random, high):
    """Mostly fine, rougher in patches, a little smoother in the hollows."""
    field = np.zeros((SIZE, SIZE))
    for width, share, creased in ((11, .25, .5), (5, .5, .3), (2.8, .9, 0), (1.5, .9, 0)):
        bumps = clouds(random, SIZE, width)
        bumps = bumps * (1 - creased) - np.abs(bumps + .3) * creased
        slope = (np.roll(bumps, -1, 1) - np.roll(bumps, 1, 1)) / 2
        field += bumps / slope.std() * share * (.65 + .7 * smooth(-1.2, 1.2, clouds(random, SIZE, 60)))
    return field * (.7 + .3 * high)


def flow(kind, side, x, y, long):
    """Direction along the ridges of a finger, from the places where they turn back and where they part."""
    def about(a, b):
        return np.arctan2(y - b * long, x - a * long)

    if kind == "arch":
        return np.arctan(.95 * smooth(-.55, .1, y / long) * smooth(.75, .1, y / long) * -np.sin(x / long * 4.4))
    if kind == "loop":
        # Round about the tip, and behind it two arms side by side.
        tip = about(0, .12)
        return .85 * (np.maximum(tip, 0) - np.pi / 4) + .15 * tip / 2 - about(side * .36, -.36) / 2
    return (about(side * .03, .15) + about(-side * .03, -.05) - about(.36, -.33) - about(-.36, -.35)) / 2


def ridges(random, direction, gap):
    """Grows ridges out of noise along the directions. Where they do not fit they end or fork, as on a finger."""
    fy, fx = np.fft.fftfreq(PATCH)[:, None], np.fft.rfftfreq(PATCH)
    filters = []
    for turn in np.arange(WAYS) * np.pi / WAYS:
        across, along = -fx * np.sin(turn) + fy * np.cos(turn), fx * np.cos(turn) + fy * np.sin(turn)
        filters.append(np.exp(-((np.abs(across) - 1 / gap)**2 + along**2) / (2 * (.16 / gap)**2)))
    place = direction / np.pi * WAYS % WAYS
    first = place.astype(int) % WAYS
    share = place - np.floor(place)
    rows, columns = np.indices(direction.shape)
    field = random.standard_normal(direction.shape)
    for _ in range(14):
        turned = np.fft.irfft2(np.fft.rfft2(field) * np.array(filters), s=direction.shape)
        field = turned[first, rows, columns] * (1 - share) + turned[(first + 1) % WAYS, rows, columns] * share
        field = np.tanh(field / field.std() * 1.1)
    return field


def fingerprints(random, shares, high):
    """Ovals deep in the hollows, where the finger was; what reaches over a ridge gets lost."""
    field = np.zeros((SIZE, SIZE))
    whose, clear = shares.argmax(0), shares.max(0)
    found = []
    for number in range(PRINTS):
        tries = random.integers(0, SIZE, (60, 2))
        room = clear[tuple(tries.T)]**2 * (1.05 - high[tuple(tries.T)])
        if found:
            room = room * np.min([apart((tries - at) / SIZE) for at in found[-30:]], axis=0)
        row, column = tries[room.argmax()]
        found.append((row, column))
        here = around(row, column, PATCH)
        dy, dx = np.mgrid[:PATCH, :PATCH] - PATCH / 2
        turn, side = random.uniform(0, 2 * np.pi), random.choice([-1, 1])
        x, y = dx * np.cos(turn) + dy * np.sin(turn), dy * np.cos(turn) - dx * np.sin(turn)

        # Every third finger left a strong print, the others hardly one.
        strong = random.uniform(.8, 1.15) if number % 3 == 0 else random.uniform(.06, .4)
        kind = random.choice(["loop", "loop", "loop", "whorl", "whorl", "arch"])
        long, half = random.uniform(120, 140.8), random.uniform(.34, .385)
        direction = flow(kind, side, x, y, long) + turn + clouds(random, PATCH, 60) * .09
        lines = ridges(random, direction, random.uniform(6.12, 7.02))
        inside = (1 - np.hypot(x / half, y * 2) / long) * long / 2 + clouds(random, PATCH, 26) * 2.5
        worn = smooth(-1.6, -.5, clouds(random, PATCH, 24) + strong) * smooth(-2.2, .2, clouds(random, PATCH, 5) + strong * .5)
        # The next finger wiped some of them half away.
        wiped = smooth(-34, 22, x + random.uniform(-10, 30)) if random.random() < .35 else 1
        mark = smooth(0, 8, inside) * (.1 + .9 * smooth(.25, .8, shares[whose[row, column]][here])) * wiped
        field[here] = field[here] * (1 - mark * min(strong * 1.5, 1)) + lines * strong * worn * mark
    return field


def impressions():
    """Slopes in red and green; in blue, how far a place stands out from the clay around it."""
    random = np.random.default_rng(18)
    ground, shares, high = hollows(random)
    pits = holes(random, high)
    prints = fingerprints(random, shares, high)
    pits *= 1 - .8 * np.clip(np.abs(prints), 0, 1)
    soft = clouds(random, SIZE, 3) * .004 + clouds(random, SIZE, 20) * .012
    rough = grain(np.random.default_rng(7), high) * .022
    height = (ground + soft + rough + pits + prints * .26) / GRAIN
    dx, dy = [(np.roll(height, -1, axis) - np.roll(height, 1, axis)) * .5 for axis in (1, 0)]
    stands = np.tanh(prints * .338 + (rough - rough.mean()) * 1.3 + pits * .5 + (ground - ground.mean()) / ground.std() * .26) * .34
    picture = np.dstack([.5 + dx, .5 - dy, .5 + stands - stands.mean()])
    return Image.fromarray(np.uint8(np.clip(picture * 255 + .5, 0, 255)))


if __name__ == "__main__":
    target = Path(sys.argv[1]) if len(sys.argv) > 1 else Path(__file__).resolve().parents[1] / "Clay/Impressions.png"
    impressions().save(target)
