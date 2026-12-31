"""The Pencil Rocket: draw its clay pieces, then bake the three launcher images."""
from math import ceil, floor
from pathlib import Path
import sys

import numpy as np
from PIL import Image, ImageColor, ImageDraw, ImageFilter
from scipy import ndimage
import shapely
from shapely import affinity


def oval(x, y, radius):
    return affinity.translate(affinity.scale(shapely.Point(0, 0).buffer(1, quad_segs=40), radius, radius), x, y)


def box(x, y, width, height, radius):
    radius = min(radius, width * .4999, height * .4999)
    return shapely.box(x + radius, y + radius, x + width - radius, y + height - radius).buffer(radius, quad_segs=16)


def polygon(*points):
    return shapely.Polygon(np.array(points).reshape(-1, 2))


def curve(width, *points):
    points = np.asarray(points).reshape(-1, 2)
    t = np.linspace(0, 1, 29)[:, None]
    samples = np.vstack([(1-t)**3*a + 3*t*(1-t)**2*b + 3*t**2*(1-t)*c + t**3*d
                         for a, b, c, d in (points[i:i+4] for i in range(0, len(points)-1, 3))])
    return shapely.LineString(samples).buffer(width / 2, quad_segs=14) if width else shapely.Polygon(samples)


def place(pieces, x, y, scale=1, angle=0, origin=(0, 0)):
    positioned = []
    for shape, color, relief in pieces:
        shape = affinity.translate(shape, -origin[0], -origin[1])
        shape = affinity.scale(shape, scale, scale, origin=(0, 0))
        positioned.append((affinity.translate(affinity.rotate(shape, angle, origin=(0, 0)), x, y),
                           color, relief * scale))
    return positioned


def art():
    pencil = [
        (polygon(1,17,18,30,12,37,-12,37,-19,30,-1,17).buffer(3), "ed4833", 4),
        (polygon(-11,21,-10,-14,0,-33,10,-14,11,21).buffer(2), "ffbe38", 5),
        (polygon(-10,-14,0,-33,10,-14).buffer(1.6), "fff1cd", 3),
        (polygon(-3,-27,0,-33,3,-27).buffer(1.5), "192342", 2),
        (box(-13,15,26,8,3), "fa7131", 3), (box(-10,22,20,7,3), "a4bfd0", 2),
        (oval(0,0,9), "fa7131", 4), (oval(0,0,6.6), "192342", 3), (oval(-1,-1,3.1), "8cf1e2", 2),
    ]
    spark = curve(0,0,-1,.21,-.27,.28,-.2,.9,0,.28,.2,.21,.27,0,1,-.21,.27,-.28,.2,-.9,0,-.28,-.2,-.21,-.27,0,-1)
    rocket = [
        (curve(10,10,60,18,64,24,70,30,82,41,65,51,54,63,42), "19b9ac", 6),
        (curve(7,10,58,18,62,24,68,30,79,41,62,51,51,63,39), "8cf1e2", 4),
        *place(pencil, 65, 35, angle=44),
        *place([(spark.buffer(.08), "ffda57", 4 / 9)], 27, 22, 9, 13),
        (oval(81,74,4), "fa7131", 4), (oval(70,83,2.6), "fff1cd", 2.6), (oval(14,37,2.5), "fff7de", 2.5),
    ]
    silhouette = shapely.union_all([shape for shape, _, _ in rocket])
    center = shapely.minimum_bounding_circle(silhouette).centroid
    radius = shapely.minimum_bounding_radius(silhouette)
    plate = [(box(-5,-5,118,118,0), "253358", 8)]
    plate += [(oval(x,y,r), "7594ac", r) for x,y,r in [(28,25,1.25),(82,24,1.6),(76,84,1.35),(26,82,1.25),(85,70,.85),(37,22,.75)]]
    return plate, place(rocket, 54, 54, 32.85 / radius, origin=(center.x, center.y))


def noise(random, shape, spacing):
    height, width = shape
    values = random.standard_normal((max(2, round(height / spacing)), max(2, round(width / spacing))), dtype=np.float32)
    return np.asarray(Image.fromarray(values).resize((width, height), Image.Resampling.BICUBIC))


def shade(mask, color, relief, scale, seed):
    random = np.random.default_rng(seed)
    distance = ndimage.distance_transform_edt(np.asarray(mask) > 100).astype("f")
    relief = max(1.3, min(relief, distance.max() * 1.14))
    y, x = np.indices(distance.shape, dtype="f")
    broad = noise(random, distance.shape, scale * 4)
    fine = noise(random, distance.shape, scale * 1.1)
    grit = random.standard_normal(distance.shape, dtype=np.float32)
    depth = ndimage.gaussian_filter(distance, max(.64, min(2.4, .09 * relief)))
    depth += (.08 * broad + .035 * fine) * min(scale, .14 * relief)
    edge = np.clip(depth / relief, 0, 1)
    height = relief * np.sqrt(np.maximum(.001, 1 - (1-edge)**2))
    height += .24 * relief * (1 - np.exp(-depth / (relief * 1.45))) + .17 * np.minimum(depth, relief * 2)
    height = ndimage.gaussian_filter(height, max(.55, min(3, .095 * relief)))

    # Broken elliptical ridges form the fingerprint on each piece.
    u = (x - random.uniform(.15, .85) * x.max()) / scale
    v = (y - random.uniform(.15, .85) * y.max()) / scale
    u_warped, v_warped = u + .42*v + .18*broad, v*1.48 - .12*u + .12*broad
    radius = np.sqrt(u_warped*u_warped + v_warped*v_warped + 1)
    ridge = np.sin(radius*5.7 + .25*fine + np.sin(.83*u)) * np.exp(-radius*radius/470) * np.clip(.77+.24*broad, 0, 1)
    dy, dx = np.gradient(height + scale * (.065*broad + .019*fine + .024*ridge + .003*grit))
    facing = 1 / np.sqrt(1 + dx**2 + dy**2)
    lamp = (.41*dx + .62*dy + .67) * facing
    half_angle = (.224*dx + .34*dy + .914) * facing
    fresnel = .035 + .965 * (1-facing)**5
    roughness = .56**2
    glint = roughness**2 / (1 + (roughness**2-1) * np.minimum(.999, half_angle)**2)**2
    shine = .010 * glint * np.clip(lamp, 0, 1) / np.maximum(.3, facing)
    rgb = []
    for channel, base in enumerate((np.array(ImageColor.getrgb("#" + color)) / 255)**2.2):
        reach = .14 * (1, .55, .36)[channel] * (.35 + .65*base)
        wrap = 1.15 * reach
        diffuse = np.clip((lamp + wrap) / (1 + wrap), 0, 1) / (1 + wrap)
        through = .55 * np.clip((.35-lamp) / 1.35, 0, 1) * np.exp(-(.025+1.12*edge) / (3*reach))
        light = (diffuse + through) * (1.12, 1.04, .97)[channel] + (.16, .18, .255)[channel] * (.5+.5*facing)
        value = (base*(1-fresnel)*light + shine) * (1 + .018*broad + .014*fine + .014*grit + .015*ridge)
        rgb.append(np.clip(value, 0, 1)**(1/2.2))
    return Image.fromarray((np.stack(rgb, axis=-1) * 255).astype("uint8"))


def render(pieces, inset, seed):
    width = 1024
    scale = width / (108 - 2*inset)
    image = Image.new("RGBA", (width, width))
    for index, (shape, color, relief) in enumerate(pieces):
        x, y, right, bottom = shape.bounds
        padding = int(max(7, relief * scale * .85))
        left, top = floor((x-inset)*scale)-padding, floor((y-inset)*scale)-padding
        size = (ceil((right-inset)*scale)-left+padding, ceil((bottom-inset)*scale)-top+padding)
        mask = Image.new("L", size)
        draw = ImageDraw.Draw(mask)
        polygons = [shape] if shape.geom_type == "Polygon" else shape.geoms
        for part in sorted(polygons, key=lambda part: -part.area):
            for ring, fill in [(part.exterior, 255), *((ring, 0) for ring in part.interiors)]:
                coordinates = (np.array(ring.coords) - inset) * scale - [left, top]
                draw.polygon(coordinates.flatten().tolist(), fill=fill)
        if not mask.getbbox():
            continue
        radius = float(relief * scale)
        clay = shade(mask, color, radius, min(7, max(scale, radius*.17)), seed + 113*index)
        shadow = mask.filter(ImageFilter.GaussianBlur(max(.75, radius*.31))).point(lambda value: value*.61)
        sx, sy = left + int(radius*.14), top + int(radius*.36)
        behind = image.crop((sx, sy, sx + size[0], sy + size[1]))
        alpha = behind.getchannel("A")
        behind.paste((22, 9, 37, 255), mask=shadow)
        behind.putalpha(alpha)
        image.paste(behind, (sx, sy))
        clay.putalpha(mask)
        image.alpha_composite(clay, (left, top))
    return image


if __name__ == "__main__":
    target = Path(sys.argv[1]) if len(sys.argv) > 1 else Path(__file__).resolve().parents[1] / "AppIcon"
    plate, rocket = art()
    render(plate, 0, 114).convert("RGB").save(target / "Background.png")
    render(rocket, 0, 114 + 113*len(plate)).save(target / "Foreground.png")
    render(plate + rocket, 13, 114).convert("RGB").save(target / "SpaceJunkyard.png")
