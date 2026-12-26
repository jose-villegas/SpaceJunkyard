# The signs of the game as letters of one small font, cut from Lucide's own font: Lucide 1.94.0, made with fontTools 4.66.1.
# signs-font.py <lucide-static package> <Assets/UI/Lucide> <out.ttf> <sheet.png>
#
# Resources/Fonts & Materials/Signs.asset comes from Signs.ttf in the editor: FontAsset.CreateFontAsset with size 36, padding 4,
# SDFAA, an atlas of 256 x 256 and AtlasPopulationMode.Dynamic, which the panels need. Then TryAddCharacters with every code this
# script prints, and m_ClearDynamicDataOnBuild off, so that nothing is added while the game runs.
import json, pathlib, sys
from fontTools import subset
from fontTools.ttLib import TTFont
from PIL import Image, ImageChops, ImageDraw, ImageFont

package, pictures, out, sheet = map(pathlib.Path, sys.argv[1:5])
SIZE = 1.05      # the 24-line grid, in the height of the letters around it
MIDDLE = 0.35    # half as high as a capital
GAP = 0.2        # to the number after it

codes = json.loads((package / 'font/codepoints.json').read_text())
names = sorted(p.stem for p in pictures.glob('*.png'))
missing = [n for n in names if n not in codes]
print('not in the font:', missing)
names = [n for n in names if n in codes]

font = TTFont(package / 'font/lucide.ttf')
# Its table of ligatures is damaged, and nobody needs it.
for table in ('GSUB', 'GPOS', 'GDEF'):
    if table in font:
        del font[table]
cmap = font.getBestCmap()
glyph_of = {n: cmap[codes[n]] for n in names}
options = subset.Options(glyph_names=True, layout_features=[], name_IDs=['*'], notdef_outline=True)
cutter = subset.Subsetter(options)
cutter.populate(glyphs=list(glyph_of.values()))
cutter.subset(font)

upem = font['head'].unitsPerEm
probe = next(iter(glyph_of.values()))
grid = font['hmtx'][probe][0]
top, bottom = font['hhea'].ascent, font['hhea'].descent
print('upem', upem, 'advance', grid, 'ascent', top, 'descent', bottom, 'glyf' in font)
glyf = font['glyf']
scale = SIZE * upem / grid
# The grid fills the square from the lowest to the highest line of the font.
ink = [(glyf[g].yMin, glyf[g].yMax) for g in glyph_of.values()]
centre = (top + bottom) / 2
print('ink', min(a for a, _ in ink), max(b for _, b in ink), 'centre', centre)
for g in glyph_of.values():
    glyph = glyf[g]
    glyph.coordinates.translate((0, -centre))
    glyph.coordinates.scale((scale, scale))
    glyph.coordinates.translate((0, MIDDLE * upem))
    glyph.coordinates.toInt()
    glyph.recalcBounds(glyf)
    font['hmtx'][g] = (round((SIZE + GAP) * upem), glyph.xMin)
for table in font['cmap'].tables:
    if table.isUnicode():
        table.cmap = {codes[n]: glyph_of[n] for n in names}
font['cmap'].tables = [t for t in font['cmap'].tables if t.isUnicode()]
up, down = round((MIDDLE + SIZE / 2) * upem), round((MIDDLE - SIZE / 2) * upem)
font['hhea'].ascent, font['hhea'].descent, font['hhea'].lineGap = up, down, 0
os2 = font['OS/2']
os2.sTypoAscender, os2.sTypoDescender, os2.sTypoLineGap, os2.usWinAscent, os2.usWinDescent = up, down, 0, up, -down
for record in font['name'].names:
    if record.nameID in (1, 3, 4, 6, 16):
        record.string = 'SpaceJunkyardSigns'
font.save(out)
print('saved', out.stat().st_size, 'bytes,', len(names), 'signs')

# Each beside the picture the game has now, and how far they differ.
cell = 72
page = Image.new('L', (cell * 2 * 7, (cell + 16) * ((len(names) + 6) // 7)), 0)
draw = ImageDraw.Draw(page)
letters = ImageFont.truetype(str(out), 64)
for i, n in enumerate(names):
    x, y = i % 7 * cell * 2, i // 7 * (cell + 16)
    old = Image.open(pictures / f'{n}.png').convert('RGBA').getchannel('A').resize((67, 67), Image.LANCZOS)
    new = Image.new('L', (67, 67), 0)
    ImageDraw.Draw(new).text((0, 0), chr(codes[n]), 255, letters)
    page.paste(old, (x, y))
    page.paste(new, (x + cell, y))
    apart = sum(ImageChops.difference(old, new).histogram()[k] * k for k in range(256)) / max(1, sum(old.histogram()[k] * k for k in range(256)))
    draw.text((x, y + cell), f'{n} {apart:.0%}', 255)
page.save(sheet)
print(' '.join(f'{n}={codes[n]:X}' for n in names))
