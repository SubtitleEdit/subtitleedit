"""Rebuild BidiMarkers.ttf with python3 and fonttools. No external font inputs."""

from pathlib import Path
from fontTools.fontBuilder import FontBuilder
from fontTools.pens.ttGlyphPen import TTGlyphPen
from fontTools.feaLib.builder import addOpenTypeFeaturesFromString

labels = {
    0x061C: "ALM",
    0x200E: "LRM",
    0x200F: "RLM",
    0x202A: "LRE",
    0x202B: "RLE",
    0x202C: "PDF",
    0x202D: "LRO",
    0x202E: "RLO",
    0x2066: "LRI",
    0x2067: "RLI",
    0x2068: "FSI",
    0x2069: "PDI",
}
letters = {
    "A": [14, 17, 17, 31, 17, 17, 17],
    "D": [30, 17, 17, 17, 17, 17, 30],
    "E": [31, 16, 16, 30, 16, 16, 31],
    "F": [31, 16, 16, 30, 16, 16, 16],
    "I": [31, 4, 4, 4, 4, 4, 31],
    "L": [16, 16, 16, 16, 16, 16, 31],
    "M": [17, 27, 21, 21, 17, 17, 17],
    "O": [14, 17, 17, 17, 17, 17, 14],
    "P": [30, 17, 17, 30, 16, 16, 16],
    "R": [30, 17, 17, 30, 20, 18, 17],
    "S": [15, 16, 16, 14, 1, 1, 30],
}


def marker(label):
    pen = TTGlyphPen(None)

    def rect(x, y, w, h):
        pen.moveTo((x, y))
        pen.lineTo((x, y + h))
        pen.lineTo((x + w, y + h))
        pen.lineTo((x + w, y))
        pen.closePath()

    rect(50, -100, 1900, 40)
    rect(50, 760, 1900, 40)
    rect(50, -60, 40, 820)
    rect(1910, -60, 40, 820)
    for i, letter in enumerate(label):
        for row, bits in enumerate(letters[letter]):
            for col in range(5):
                if bits & (16 >> col):
                    rect(235 + 540 * i + 90 * col, 585 - 90 * row, 90, 90)
    return pen.glyph()


font = FontBuilder(1120, isTTF=True)
glyphs = {".notdef": TTGlyphPen(None).glyph(), "space": TTGlyphPen(None).glyph()}
glyphs.update({name: marker(name) for name in labels.values()})
glyphs.update({"raw" + name: TTGlyphPen(None).glyph() for name in labels.values()})
font.setupGlyphOrder(list(glyphs))
font.setupCharacterMap({32: "space", **{c: "raw" + n for c, n in labels.items()}})
font.setupGlyf(glyphs)
font.setupHorizontalMetrics(
    {n: (2000, 50 if n in labels.values() else 0) for n in glyphs}
)
font.setupHorizontalHeader(ascent=850, descent=-150)
font.setupNameTable(
    {
        "familyName": "SE Bidi Markers",
        "styleName": "Regular",
        "psName": "SEBidiMarkers-Regular",
    }
)
font.setupOS2(sTypoAscender=850, sTypoDescender=-150, usWinAscent=850, usWinDescent=150)
font.setupPost()
# Substitution makes HarfBuzz retain otherwise default-ignorable glyphs.
rules = " ".join(f"sub raw{n} by {n};" for n in labels.values())
# ALM has Arabic script. Avalonia prefers fonts declaring Arabic shaping
# support over cmap-only coverage when a system fallback is available.
languages = "languagesystem DFLT dflt; languagesystem arab dflt; "
addOpenTypeFeaturesFromString(font.font, languages + "feature rlig { " + rules + " } rlig;")
font.font.recalcTimestamp = False
font.font["head"].created = font.font["head"].modified = 3800000000
font.save(Path(__file__).resolve().parents[1] / "src/ui/Assets/Bidi/BidiMarkers.ttf")
