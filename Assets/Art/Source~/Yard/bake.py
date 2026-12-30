"""Makes the pictures of the yard from its file and the parts it names. From the project root, with numpy, pillow and g++:

    python "Assets/Art/Source~/Yard/bake.py" --work <folder> --quick
    python "Assets/Art/Source~/Yard/bake.py" --work <folder> --write

Unity ignores this folder. The first command makes small previews in the work folder and leaves the project alone. The
second bakes in full, which takes hours, and writes the pictures the game shows. Rows that are done stay in the work
folder, so a bake can be stopped and goes on later. It starts again by itself when the yard, a part or the baker changed.
"""
import argparse
import hashlib
import json
import pathlib
import re
import subprocess

import numpy as np
from PIL import Image

SOURCE = pathlib.Path(__file__).resolve().parent
ASSETS = SOURCE.parents[2]
YARD = ASSETS / "Yards" / "yard.bay.yard"
FOLDERS = [ASSETS / "Kit", ASSETS / "Ships" / "Resources" / "Parts"]
PAINT = ASSETS / "Source" / "Presentation" / "Editor" / "PartBake.cs"
CLAY = ASSETS / "Art" / "Clay"
PRINTS = CLAY / "Impressions.png"
AROUND = json.loads(YARD.read_text("utf-8"))["Picture"]
# Name, middle and size in units of the view, and whether the key lamp's share is kept: only the ship's surroundings need it.
# The first is the sharp one, as YardDock has it. The second reaches as far as the yard's file says.
PICTURES = [("Dock", (0, 0), (32, 14.4), True), ("Dock around", tuple(AROUND["Middle"]), tuple(AROUND["Size"]), False)]
WIDE, HIGH, SAMPLES = 4096, 2048, 8
QUICK_WIDE, QUICK_HIGH, QUICK_SAMPLES = 1024, 512, 4
# As in bake.cpp.
CHANNELS = 12
ROWS = 128
# How far the light is smoothed, in pixels, how different two lights may be to be taken for grain, and the light below which
# everything counts as equally dark.
REACH, GRAIN, DARK = 6, 0.9, 0.05
LUMINANCE = np.array([0.2126, 0.7152, 0.0722], np.float32)


def pigments():
    """The colours of the parts, from where the game has them."""
    number = r"(-?[\d.]+)f?"
    found = re.findall(rf'\["(\w+)"\] = new float3\({number}, {number}, {number}\)', PAINT.read_text("utf-8"))
    if not found:
        raise SystemExit(f"no colours in {PAINT}")
    return "".join(f"{name} {r} {g} {b}\n" for name, r, g, b in found)


def prints(path):
    """The fingerprints of the clay for the baker: their side, then the pixels from the bottom up, as shaders read them."""
    pixels = np.asarray(Image.open(PRINTS).convert("RGB"))[::-1]
    if pixels.shape[0] != pixels.shape[1] or pixels.shape[0] & (pixels.shape[0] - 1):
        raise SystemExit(f"{PRINTS} is no square with a power of two")
    path.write_bytes(np.int32(pixels.shape[0]).tobytes() + pixels.tobytes())


def build(work):
    program = work / "bake.exe"
    # No AVX: GCC on Windows misaligns its stack.
    subprocess.run(["g++", "-std=c++17", "-O3", "-march=x86-64-v2", "-ffast-math", "-static", "-pthread",
                    str(SOURCE / "bake.cpp"), "-o", str(program)], check=True)
    return program


def fingerprint():
    """Changes with everything a picture depends on, however the lines of the files end."""
    files = [YARD, PAINT, PRINTS, *sorted(SOURCE.glob("*.h")), SOURCE / "bake.cpp", SOURCE / "bake.py",
             *(f for d in FOLDERS for f in sorted(d.glob("*.part")))]
    digest = hashlib.sha256()
    for file in files:
        content = file.read_bytes()
        digest.update(file.name.encode() + b"\0" + (content if file == PRINTS else content.replace(b"\r\n", b"\n")) + b"\0")
    return digest.hexdigest()[:16]


def bake(program, work, picture, wide, high, samples, threads):
    """Bakes a picture row by row and returns it as light, cover, key light, paint, normal and way."""
    name, middle, size, _ = picture
    folder = work / f"{name} {wide}x{high}x{samples} {fingerprint()}"
    folder.mkdir(exist_ok=True)
    paint = work / "pigments.txt"
    paint.write_text(pigments(), "utf-8")
    pressed = work / "prints.bin"
    prints(pressed)
    strips = []
    for row in range(0, high, ROWS):
        end = min(high, row + ROWS)
        strip = folder / f"{row}.f32"
        if not strip.exists() or strip.stat().st_size != (end - row) * wide * CHANNELS * np.dtype(np.float32).itemsize:
            part = strip.with_suffix(".part")
            numbers = [wide, high, *middle, *size, samples, row, end, threads]
            subprocess.run([str(program), str(YARD), str(paint), str(pressed), str(part), *map(str, numbers), *map(str, FOLDERS)], check=True)
            part.replace(strip)
        strips.append(np.memmap(strip, np.float32, "r", shape=(end - row, wide, CHANNELS)))
    return strips


def shift(a, y, x):
    return np.roll(a, (y, x), (0, 1))


def dots(light):
    """A pixel far brighter than all its neighbours comes down to the brightest of them."""
    bright = light @ LUMINANCE
    top = np.max([shift(bright, y, x) for y in (-1, 0, 1) for x in (-1, 0, 1) if y or x], 0)
    return light * np.where(bright > top * 1.02 + 0.002, top / np.maximum(bright, 1e-6), 1)[..., None]


def clean(a):
    """Smooths the light only. Paint and edges come from the maps without grain, so they stay sharp."""
    light = np.concatenate([a[..., :3], a[..., 4:5]], -1)
    solid = (a[..., 5:8].sum(-1) > 1e-3) & (a[..., 3] > 0.99)
    paint = np.where(solid[..., None], a[..., 5:8] + 0.004, 1)
    base = np.concatenate([paint, (paint @ LUMINANCE)[..., None]], -1)
    light = np.where(solid[..., None], light / base, light)
    light[..., :3] = np.where(solid[..., None], dots(light[..., :3]), light[..., :3])
    normal, way = a[..., 8:11], a[..., 11]
    steep = np.minimum(sum(np.abs(np.gradient(way, axis=k)) for k in (0, 1)), 0.2) + 0.004
    tone = np.log(light[..., :3] @ LUMINANCE + DARK)
    total, weight = np.zeros_like(light), np.zeros(solid.shape, np.float32)
    for y in range(-REACH, REACH + 1):
        for x in range(-REACH, REACH + 1):
            far = np.hypot(y, x)
            if far > REACH + 0.5:
                continue
            other = (tone - shift(tone, y, x)) ** 2
            other = sum(shift(other, j, i) for j in (-1, 0, 1) for i in (-1, 0, 1)) / 9
            bend = ((normal - shift(normal, y, x)) ** 2).sum(-1)
            step = np.abs(way - shift(way, y, x)) / (steep * (far + 1) * 1.5)
            w = np.exp(-other / GRAIN ** 2 - bend / 0.03 - step - (far / REACH) ** 2) * (solid & shift(solid, y, x))
            total += w[..., None] * shift(light, y, x)
            weight += w
    light = np.where((weight > 1e-4)[..., None], total / np.maximum(weight, 1e-4)[..., None], light)
    return np.concatenate([np.where(solid[..., None], light * base, light), a[..., 3:4]], -1).astype(np.float32)


def cleaned(strips):
    """Strip by strip with a border from the neighbours, so that memory stays small and no seam shows."""
    border, done = REACH + 2, []
    for i, strip in enumerate(strips):
        above = strips[i - 1][-border:] if i else strip[:0]
        below = strips[i + 1][:border] if i + 1 < len(strips) else strip[:0]
        done.append(clean(np.concatenate([above, strip, below]))[len(above):len(above) + len(strip)])
    return np.concatenate(done)


def pack(picture, a, folder):
    """Half the root of the light in the colours, the cover in alpha. The key lamp's share in a picture of its own."""
    name, _, _, key = picture
    light = np.maximum(a[..., :3], 0)
    pixels = np.dstack([np.sqrt(light) / 2, a[..., 4]])
    Image.fromarray(np.uint8(np.clip(pixels, 0, 1) * 255 + 0.5), "RGBA").save(folder / f"{name}.png", optimize=True)
    if key:
        half = lambda m: m.reshape(m.shape[0] // 2, 2, m.shape[1] // 2, 2).mean((1, 3))
        share = half(np.maximum(a[..., 3], 0)) / np.maximum(half(light @ LUMINANCE), 1e-4)
        Image.fromarray(np.uint8(np.clip(share, 0, 1) * 255 + 0.5)).save(folder / f"{name} lamp.png", optimize=True)


def show(a, size, path):
    """As it comes out on the screen, over dark blue."""
    light = np.maximum(a[..., :3], 0) + np.array([0.0015, 0.002, 0.01]) * (1 - a[..., 4:5])
    pixels = np.uint8(np.clip(light / (1 + light) * 2, 0, 1) ** (1 / 2.2) * 255)
    wide = pixels.shape[1]
    Image.fromarray(pixels).resize((wide, round(wide * size[1] / size[0])), Image.LANCZOS).save(path, quality=92)


def main():
    options = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    options.add_argument("--work", type=pathlib.Path, required=True, help="a folder outside the project")
    options.add_argument("--quick", action="store_true", help="small and grainy, to look at")
    options.add_argument("--write", action="store_true", help="put the pictures into the game")
    options.add_argument("--only", choices=[p[0] for p in PICTURES])
    options.add_argument("--threads", type=int, default=12)
    given = options.parse_args()
    if given.quick and given.write:
        raise SystemExit("a quick picture is not for the game")
    work = given.work.resolve()
    if ASSETS.parent in (work, *work.parents):
        raise SystemExit("the work folder must be outside the project")
    work.mkdir(parents=True, exist_ok=True)
    program = build(work)
    size = (QUICK_WIDE, QUICK_HIGH, QUICK_SAMPLES) if given.quick else (WIDE, HIGH, SAMPLES)
    for picture in PICTURES:
        if given.only and picture[0] != given.only:
            continue
        a = cleaned(bake(program, work, picture, *size, given.threads))
        pack(picture, a, CLAY if given.write else work)
        show(a, picture[2], work / f"{picture[0]} preview.jpg")
        del a
        print(picture[0], "done")


if __name__ == "__main__":
    main()
