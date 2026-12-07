"""Bake original translucent combat textures for the existing Unity field canvas."""
from math import atan2, cos, exp, hypot, pi, sin
from pathlib import Path
from struct import pack
from zlib import crc32, compress

SIZE = 256
COLS = 4
ROWS = 2
TARGET = Path(__file__).resolve().parents[1] / 'ProjectC.Client/Assets/Resources/UI/YakouFieldCombat.png'


def clamp(value):
    return min(1.0, max(0.0, value))


def fog(x, y):
    return clamp(.50 + .16 * sin(9*x - 7*y) + .13 * cos(17*x + 10*y)
                 + .10 * sin(23*x - 19*y + sin(7*y)) + .07 * cos(45*x + 33*y))


def ridge(distance, width):
    return exp(-(distance / width) ** 2)


def sample(tile, x, y):
    radius = hypot(x, y)
    angle = atan2(y, x)
    turbulence = fog(x + .12*sin(y*6), y - .15*cos(x*4))
    grain = .89 + .11 * sin(97*x + 51*y) * cos(81*y)
    rim = clamp((.98 - radius) * 9)
    if tile == 0:  # A separated spiral front, with thin electric veins inside it.
        winding = angle * 2 - radius * 16 + .75*sin(angle * 3) + .4*cos(20*radius)
        fold = radius - (.61 + .13 * sin(angle*2+.7) + .07 * cos(angle*5))
        vapor = ridge(fold, .24) * turbulence * .57
        filaments = (ridge(sin(winding), .13)*.76 + ridge(sin(winding+.64), .24)*.29) * ridge(fold, .23)
        opening = clamp((radius - .21) * 5)
        return .68 + .32 * clamp(filaments*1.37), (vapor + filaments) * opening * rim
    if tile == 1:  # Offset curved slash with a solid edge and broken trailing vapor.
        arc = y - (.33 - .63*x*x + .20*x)
        length = clamp((1-abs(x)) * 5)
        edge = ridge(arc, .040 * length + .014)
        wake = ridge(arc + .10 + .04 * turbulence, .123) * turbulence
        striation = ridge(arc + .19 + .018*sin(x*25), .023) * turbulence
        return .62 + .38 * edge, (edge + wake*.63 + striation*.67) * length
    if tile == 2:  # Broken shockfront with a compact core and ragged radial filaments.
        spike = (.68 + .25 * sin(angle*7) + .07*cos(angle*17)) * (.52 + .48*turbulence)
        jet = clamp(cos(angle*9 + radius*4) * .75 + .25)**9 * clamp(1-radius)
        core = exp(-radius*radius*28)
        corona = ridge(radius - spike, .086) * turbulence
        return .71 + .29*clamp(core + jet), (core*.90 + jet*1.45 + corona*.65)*rim
    if tile == 3:  # Irregular card smoke with broken edges and no rectangular outline.
        uneven = radius + (turbulence - .5)*.45
        grain_banks = fog(-y*1.7 + .4, x*1.2)
        return .38 + .45 * turbulence, clamp((.88 - uneven) * 2.3)*(.42 + .58*grain_banks)*rim
    if tile == 4:  # Hot shard, with asymmetric taper to read as a spark in motion.
        width = .14*clamp((1+x)*.73) + .018
        beam = ridge(y+.038*sin(x*7), width)
        highlight = ridge(y+.02, width*.28)
        fade = clamp((x+1)*.92)*clamp((1-x)*6)
        return .69 + .31*highlight, beam*fade
    if tile == 5:  # Three rising silks, staggered in height and with refractive edges.
        veil = 0
        for i in (-1, 0, 1):
            center = i*.24 + .13*sin(y*5+i*1.4) + y*.11*i
            distance = x - center
            width = .038 + .07*(1-y*y)
            vein = ridge(distance, width*.27)
            column = ridge(distance+.027, width) * fog(x+i*.38,y)
            veil = max(veil, (vein*.76+column*.64)*clamp((1-abs(y+.10*i))*3))
        return .62 + .38*veil, veil * rim
    if tile == 6:  # A crack branching along heated edges, before fragments release.
        branch = abs(sin(angle*3.5+radius*5+.16*sin(radius*37)))
        hairline = exp(-branch*branch*80)
        vein = exp(-branch*branch*13)
        return .63 + .37*hairline, (hairline*.86+vein*.35)*rim*(.55+.45*turbulence)
    # The summon gate starts as a point of light, then opens into a carved halo.
    # Keep the center transparent so the card can replace the light on reveal.
    flared = radius - .69 - .033 * sin(angle * 8 + .5)
    outer = ridge(flared, .046)
    detail = ridge(flared + .061 + .026 * cos(angle * 12 + radius * 9), .016)
    teeth = ridge(flared - .079, .049) * (clamp(cos(angle * 16 + .7)) ** 8)
    glow = ridge(flared + .037, .165) * (.51 + turbulence * .49)
    return .66 + .34 * clamp(outer + detail), (outer * .89 + detail * .85 + teeth * .62 + glow * .51) * rim * grain


def chunk(kind, data):
    return pack('>I', len(data)) + kind + data + pack('>I', crc32(kind + data))


def main():
    pixels = bytearray()
    for row in range(SIZE * ROWS):
        pixels.append(0)
        y = 1 - 2 * (row % SIZE + .5) / SIZE
        for column in range(SIZE * COLS):
            x = 2 * (column % SIZE + .5) / SIZE - 1
            tile = (row // SIZE) * COLS + column // SIZE
            light, alpha = sample(tile, x, y)
            guard = clamp((1-abs(x))*24) * clamp((1-abs(y))*24)
            pixels.extend((round(clamp(light)*255),) * 3 + (round(clamp(alpha*guard)*255),))
    header = pack('>IIBBBBB', SIZE*COLS, SIZE*ROWS, 8, 6, 0, 0, 0)
    TARGET.write_bytes(b'\x89PNG\r\n\x1a\n' + chunk(b'IHDR', header)
                       + chunk(b'IDAT', compress(pixels, 8)) + chunk(b'IEND', b''))


if __name__ == '__main__':
    main()
