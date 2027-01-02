"""Rebuild the four CJK fonts from the pinned upstream faces and game text."""
from hashlib import sha256
from io import BytesIO
from pathlib import Path
import sys
from urllib.request import urlopen

from fontTools import subset
from fontTools.ttLib import TTFont

LOCALIZATION = Path(__file__).resolve().parents[1]
UPSTREAM = "https://raw.githubusercontent.com/notofonts/noto-cjk/Sans2.004/Sans/SubsetOTF"
# Keep the previous coverage as well as today's tables so editing a line does not shrink the fonts.
FACES = {
    "JP": ("ja", "f396a3b57256e4515be9cb41f7aac54766d654890082a9f1b5c2451b5c093d8a",
           "ソ・下出変昇更短規試全搭済確認連結", 3881482872),
    "KR": ("ko", "b46988ef13e8bac08f3933af686eaf770972994f9b6d335be0184d60169b5431",
           "단변승써입차최출든완인템확연결", 3881482874),
    "SC": ("zh-Hans", "7633f5a016d4dd95e685a69633d818aabc4644c4b08e26bd35b1b30c45ed5dda",
           "了化变尝快抬注试降所查检系统关联", 3881482876),
    "TC": ("zh-Hant", "bf206dca0975779bac71cb49a037a364156ca98a0c431b1b7d6b29fb8952ac7e",
           "了化嘗快注試變距降所查檢系統關聯", 3881482878),
}


def cut(region, locale, checksum, extra, timestamp):
    with urlopen(f"{UPSTREAM}/{region}/NotoSans{region}-Medium.otf", timeout=60) as response:
        source = response.read()
    if sha256(source).hexdigest() != checksum:
        raise ValueError(f"Noto Sans {region} does not match the pinned face")

    text = (LOCALIZATION / f"{locale}.txt").read_text(encoding="utf-8-sig")
    values = (line.split("=", 1)[1] for line in text.splitlines()
              if "=" in line and (not line.startswith("@") or line.startswith("@name")))
    characters = set(range(32, 127)) | {ord(c) for c in "·×–…−" + extra + "".join(values) if ord(c) > 32}
    font = TTFont(BytesIO(source), recalcTimestamp=False)
    if missing := characters - font.getBestCmap().keys():
        raise ValueError(f"Noto Sans {region} lacks " + ", ".join(f"U+{c:04X}" for c in sorted(missing)))
    options = subset.Options()
    options.name_IDs = ["*"]
    options.name_languages = ["*"]
    cutter = subset.Subsetter(options)
    cutter.populate(unicodes=characters)
    cutter.subset(font)
    for record in font["name"].names:
        if record.nameID in (1, 3, 4, 6, 16):
            name = f"Junkyard{region}" if record.nameID == 6 else f"Junkyard {region}"
            record.string = name.encode(record.getEncoding())
    # Keep the original export timestamps; fresh runs must not depend on the clock.
    font["head"].modified = timestamp
    data = BytesIO()
    font.save(data)
    return data.getvalue()


if __name__ == "__main__":
    output = Path(sys.argv[1]) if len(sys.argv) > 1 else LOCALIZATION / "Fonts"
    fonts = {region: cut(region, *source) for region, source in FACES.items()}
    for region, font in fonts.items():
        (output / f"{region.lower()}.otf").write_bytes(font)
