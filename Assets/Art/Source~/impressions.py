"""Rebuild the tileable brush from the original procedural height field."""
from math import cos, sin, tau
from pathlib import Path
from random import Random
import sys

import numpy as np
from PIL import Image


def resized(field, size, resample):
    """Resizes a tile with its neighbours around it, so that opposite edges still meet."""
    margin = 8
    tile = Image.fromarray(np.pad(field, margin, mode="wrap"))
    return np.asarray(tile.resize((size, size), resample, box=(margin, margin, margin + field.shape[1], margin + field.shape[0])))


def impressions():
    random = Random(827)
    # Preserve the seed sequence from the original scene, where sky stars were drawn first.
    for _ in range(610):
        x, y = random.randrange(3200), random.randrange(2000)
        if not (800 < x < 2400 and 500 < y < 1500):
            random.random()
            random.randrange(4)

    size = 1536
    noise = np.random.default_rng(18)

    def bumps(count):
        return (resized(noise.random((count, count)).astype("f"), size, Image.Resampling.BICUBIC) - .5) * 2

    x, y = np.mgrid[0:size, 0:size].astype("f")
    height = sum(bumps(count) * weight for count, weight in
                 [(18, .20), (42, .084), (125, .058), (300, .047), (810, .035), (1536, .015)])
    warp = bumps(13) * 2.1 + bumps(50) * .65 + bumps(175) * .23
    for _ in range(26):
        dx = (x - random.uniform(0, size) + size / 2) % size - size / 2
        dy = (y - random.uniform(0, size) + size / 2) % size - size / 2
        angle = random.uniform(0, tau)
        u, v = dx * sin(angle) + dy * cos(angle), dx * cos(angle) - dy * sin(angle)
        radius = random.uniform(85, 226)
        mask = np.clip(1 - (u / radius)**2 - (v / (radius * .78))**2, 0, 1)**1.37
        line = ((u * .74)**2 + (v + radius * .64 + np.sin(u / radius * 3) * 11)**2 + 150)**.5
        height += mask * (np.cos((line + warp) * random.uniform(.45, .72)) * .126 - .11)

    pore = (x[:22, :22] - 11)**2 + (y[:22, :22] - 11)**2
    for _ in range(800):
        a, b = random.randrange(size - 22), random.randrange(size - 22)
        height[a:a + 22, b:b + 22] -= np.exp(-pore / random.uniform(.9, 3.8)**2) * random.uniform(.05, .35)

    brush = np.uint8(np.clip((height + .64) * 204, 0, 255))
    height = resized(brush, 1024, Image.Resampling.LANCZOS).astype("f") / 255
    dx, dy = [(np.roll(height, -1, axis) - np.roll(height, 1, axis)) * .5 for axis in (1, 0)]
    return Image.fromarray(np.uint8(np.clip(np.dstack([.5 + dx * 2.35, .5 - dy * 2.35, height]) * 255, 0, 255)))


if __name__ == "__main__":
    target = Path(sys.argv[1]) if len(sys.argv) > 1 else Path(__file__).resolve().parents[1] / "Clay/Impressions.png"
    impressions().save(target)
