"""Builds Labels/font0-preview.otf, the font the label preview draws the printer's font 0 with.

Source: TeX Gyre Heros Cn Bold (https://mirrors.ctan.org/fonts/tex-gyre/opentype/texgyreheroscn-bold.otf,
GUST Font License, which asks a modified font to carry another name). Every ASCII glyph gets the advance width of
font 0 (LabelTemplate.Font0Widths) and every glyph the cap height of font 0, so text in the preview is as wide and as
tall as on the printed label. '-' is drawn as a long dash, as font 0 prints it. Kerning and ligatures are removed:
the printer uses neither.

Usage: python tools/make_preview_font.py texgyreheroscn-bold.otf   (needs fontTools)
"""
import re
import sys
from pathlib import Path

from fontTools.pens.boundsPen import BoundsPen
from fontTools.pens.t2CharStringPen import T2CharStringPen
from fontTools.pens.transformPen import TransformPen
from fontTools.ttLib import TTFont

ROOT = Path(__file__).resolve().parent.parent
FAMILY = "PAL Font0 Preview"
# Font 0 measured on the Labelary ZPL emulator at ^A0N,200,200, as fractions of the font height.
CAP_HEIGHT = 0.745
DASH_INK = 0.575
# Most a glyph's outline is stretched or narrowed to reach its advance; the rest goes to the space around it.
MAX_STRETCH = 0.1

source = re.search(r"Font0Widths =>\s*\[(.*?)\];", (ROOT / "Labels" / "LabelTemplate.cs").read_text("utf-8"), re.S)
widths = [int(n) for n in re.findall(r"\d+", re.sub(r"//.*", "", source.group(1)))]
assert len(widths) == 95, "Font0Widths covers ' ' to '~'"

font = TTFont(sys.argv[1])
upm = font["head"].unitsPerEm
cmap = font.getBestCmap()
glyphs = font.getGlyphSet()
hmtx = font["hmtx"]
top = font["CFF "].cff.topDictIndex[0]
nominal = getattr(top.Private, "nominalWidthX", 0)


def bounds(name):
    pen = BoundsPen(glyphs)
    glyphs[name].draw(pen)
    return pen.bounds


width = {name: hmtx[name][0] for name in font.getGlyphOrder()}  # advances before any change
sy = CAP_HEIGHT * upm / bounds(cmap[ord("H")])[3]
alnum = [c for c in range(0x20, 0x7F) if chr(c).isalnum()]
sx_other = sum(widths[c - 0x20] for c in alnum) / 50 * upm / sum(width[cmap[c]] for c in alnum)

# glyph name -> (glyph drawn, advance, horizontal scale)
plan = {name: (name, width[name] * sx_other, sx_other) for name in font.getGlyphOrder()}
for code in range(0x20, 0x7F):
    name, advance = cmap[code], widths[code - 0x20] / 50 * upm
    if code == ord("-"):
        dash = cmap[0x2013]
        box = bounds(dash)
        plan[name] = (dash, advance, DASH_INK * upm / (box[2] - box[0]))
    else:
        ratio = advance / width[name]
        plan[name] = (name, advance, min(max(ratio, 1 - MAX_STRETCH), 1 + MAX_STRETCH))

charstrings = {}
for name, (drawn, advance, sx) in plan.items():
    advance = round(advance)
    dx = (advance - width[drawn] * sx) / 2
    pen = T2CharStringPen(advance - nominal, None)
    glyphs[drawn].draw(TransformPen(pen, (sx, 0, 0, sy, dx, 0)))
    charstrings[name] = pen.getCharString(private=top.Private, globalSubrs=top.GlobalSubrs)
    box = bounds(drawn)
    hmtx[name] = (advance, round(box[0] * sx + dx) if box else 0)
for name, charstring in charstrings.items():
    top.CharStrings[name] = charstring

for table in ("GPOS", "GSUB", "GDEF", "kern"):
    if table in font:
        del font[table]
os2, hhea = font["OS/2"], font["hhea"]
for owner, field in [(os2, "sTypoAscender"), (os2, "sTypoDescender"), (os2, "usWinAscent"), (os2, "usWinDescent"),
                     (os2, "sxHeight"), (os2, "sCapHeight"), (hhea, "ascent"), (hhea, "descent")]:
    setattr(owner, field, round(getattr(owner, field) * sy))

names = font["name"]
for record in list(names.names):
    if record.nameID in (1, 3, 4, 6, 16, 17, 21, 22):
        names.removeNames(nameID=record.nameID)
for name_id, value in [(1, FAMILY), (2, "Bold"), (3, FAMILY + " Bold"), (4, FAMILY + " Bold"),
                       (6, FAMILY.replace(" ", "") + "-Bold"),
                       (10, "Modified from TeX Gyre Heros Cn Bold: widths and heights of Zebra font 0, for the "
                            "PAL Labels Printer preview."),
                       (13, "GUST Font License: https://www.gust.org.pl/projects/e-foundry/licenses"),
                       (14, "https://www.gust.org.pl/projects/e-foundry/licenses")]:
    names.setName(value, name_id, 3, 1, 0x409)
    names.setName(value, name_id, 1, 0, 0)
top.FamilyName, top.FullName = FAMILY, FAMILY + " Bold"
font["CFF "].cff.fontNames = [FAMILY.replace(" ", "") + "-Bold"]

font.save(ROOT / "Labels" / "font0-preview.otf")
print("Labels/font0-preview.otf:", len(charstrings), "glyphs, height x", round(sy, 3), ", other widths x", round(sx_other, 3))
