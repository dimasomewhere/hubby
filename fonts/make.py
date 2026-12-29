"""Cuts the fonts of Hubby from the official variable Geist (fonttools, ttfautohint-py):
python make.py "Geist[wght].ttf"

WPF knows no variable fonts, so each weight is a file. The ascent and descent are those of SF Pro, the font the layout was
measured with. ttfautohint sets the heights of the letters on whole pixels and leaves their widths alone: letters moved to
whole pixels sideways stand at uneven distances ("от дельный")."""
import os, sys
from fontTools.ttLib import TTFont
from fontTools.varLib.instancer import instantiateVariableFont
from ttfautohint import ttfautohint

here = os.path.dirname(os.path.abspath(__file__))
UP, DOWN = 952, 241
for name, weight in (('Regular', 400), ('Medium', 500), ('Bold', 700)):
    font = instantiateVariableFont(TTFont(sys.argv[1]), {'wght': weight})
    table = font['name']
    table.names = [r for r in table.names if r.nameID not in (1, 2, 3, 4, 6, 16, 17, 25)]
    for number, text in {1: 'Geist', 2: name, 3: 'Hubby-Geist-' + name, 4: 'Geist ' + name, 6: 'Geist-' + name}.items():
        table.setName(text, number, 3, 1, 0x409)
    os2, hhea = font['OS/2'], font['hhea']
    os2.usWeightClass = weight
    os2.fsSelection = (os2.fsSelection & ~0x61) | (0x20 if name == 'Bold' else 0x40)
    font['head'].macStyle = int(name == 'Bold')
    os2.sTypoAscender, os2.sTypoDescender, os2.sTypoLineGap = UP, -DOWN, 0
    hhea.ascent, hhea.descent, hhea.lineGap = UP, -DOWN, 0
    os2.usWinAscent, os2.usWinDescent = UP, DOWN
    if 'STAT' in font:
        del font['STAT']
    plain = os.path.join(here, 'plain.tmp')
    font.save(plain)
    with open(os.path.join(here, f'Geist-{name}.ttf'), 'wb') as f:
        f.write(ttfautohint(in_file=plain, no_info=True))
    os.remove(plain)
