"""Make the 25 signs used inline with text from Lucide's font."""
import json
from pathlib import Path
import sys

from fontTools import subset
from fontTools.ttLib import TTFont

package, output = map(Path, sys.argv[1:])
names = ('arrow-right battery-full boxes check clipboard-list coins eclipse eraser fuel info layout-grid magnet '
         'message-square octagon-x orbit package rocket sun timer trash-2 triangle-alert undo-2 wallet weight x').split()
codes = json.loads((package / 'font/codepoints.json').read_text(encoding='utf-8'))
font = TTFont(package / 'font/lucide.ttf', recalcTimestamp=False)
for table in ('GSUB', 'GPOS', 'GDEF'):
    if table in font:
        del font[table]
cmap = font.getBestCmap()
glyphs = {codes[name]: cmap[codes[name]] for name in names}
cutter = subset.Subsetter(subset.Options(glyph_names=True, layout_features=[], name_IDs=['*'], notdef_outline=True))
cutter.populate(glyphs=list(glyphs.values()))
cutter.subset(font)

# The 24-unit grid is 1.05 em tall, with its centre .35 em above the baseline.
upem = font['head'].unitsPerEm
advance = font['hmtx'][next(iter(glyphs.values()))][0]
centre = (font['hhea'].ascent + font['hhea'].descent) / 2
for glyph in glyphs.values():
    outline = font['glyf'][glyph]
    outline.coordinates.translate((0, -centre))
    outline.coordinates.scale((1.05 * upem / advance, 1.05 * upem / advance))
    outline.coordinates.translate((0, .35 * upem))
    outline.coordinates.toInt()
    outline.recalcBounds(font['glyf'])
    font['hmtx'][glyph] = (round(1.25 * upem), outline.xMin)
font['cmap'].tables = [table for table in font['cmap'].tables if table.isUnicode()]
for table in font['cmap'].tables:
    table.cmap = glyphs.copy()
font['hhea'].ascent, font['hhea'].descent, font['hhea'].lineGap = 875, -175, 0
metrics = font['OS/2']
metrics.sTypoAscender, metrics.sTypoDescender, metrics.usWinAscent, metrics.usWinDescent = 875, -175, 875, 175
metrics.sTypoLineGap = 0
for record in font['name'].names:
    if record.nameID in (1, 3, 4, 6, 16):
        record.string = 'SpaceJunkyardSigns'
font['head'].modified = 3881125077
# The original export kept the ink-only horizontal limits before adding the 0.2 em gap.
header = font['hhea']
header.recalc(font)
header.advanceWidthMax -= 200
header.minRightSideBearing -= 200
header.recalc = lambda _: None
font.save(output)
print(' '.join(f'{name}={codes[name]:X}' for name in names))
