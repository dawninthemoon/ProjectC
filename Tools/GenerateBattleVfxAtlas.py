"""Bake the original ProjectC UI VFX silhouettes into a padded RGBA atlas."""
from math import atan2, cos, exp, hypot, pi, sin
from pathlib import Path
from struct import pack
from zlib import compress, crc32

SIZE = 192
COLS, ROWS = 4, 3
TARGET = Path(__file__).resolve().parents[1] / 'ProjectC.Client/Assets/Resources/UI/YakouFieldVfx.png'


def ramp(value):
    return max(0.0, min(1.0, value))


def mark(value, width):
    return ramp(1 - abs(value) / width)


def alpha(tile, x, y):
    r = hypot(x, y)
    a = atan2(y, x)
    if tile == 0:  # Inscribed seal with a broken outer brush line.
        return max(mark(r - .70, .057) * (.5 + .5 * cos(8*a)**4),
                   mark(r - .51, .018) * .82, mark(r - .83, .027) * ramp(2 * cos(4*a)),
                   mark(abs(x) + abs(y) - .47, .022) * .53)
    if tile == 1:  # Torn paper-tailed projectile; nose points right.
        silhouette = .24 * (1 - x*x) * (1 + .62*x)
        return mark(y - .15*sin((x+.4)*2.6), max(.015, silhouette)) * (1 + x) * .88
    if tile == 2:  # Two dense crossing cuts with chipped edges.
        rough = .86 + .14 * cos(39*r + 7*a)
        return mark(min(abs(x-y*.82), abs(x+y*.82)), .12 + .03*cos(17*r)) * ramp(5*(.94-r)) * rough
    if tile == 3:  # Short angular collision crown.
        spokes = max(cos(7*a+.7), cos(5*a-1.4))**10
        return max(exp(-42*r*r), ramp(1-r)**1.25 * spokes * 1.28, mark(r-.52, .027)*.42)
    if tile == 4:  # Asymmetric grazing blade.
        edge = y - (.31 - .67*x*x + .19*x)
        return mark(edge, max(.018, .19*(1-x*x))) * ramp(3*(1-abs(x)))
    if tile == 5:  # Three silk ribbons rising into fine tips.
        return max(mark(x - (.22*sin(y*4 + i) + i*.22), .053*(1-y*y)+.013)
                   * ramp((1 - abs(y)) * 2) for i in (-1,0,1))
    if tile == 6:  # Branching fracture with cold, narrow stems.
        jet = (abs(sin(4.5*a + 2.7*r + .13*sin(45*r))) ** 20)
        branch = abs(cos(7*a - 5*r)) ** 22
        return max(jet * ramp(2.4*(.93-r)), branch*mark(r-.56,.31)*.48)
    if tile == 7:  # Rising gate rendered as converging pillars.
        pillars = max(mark(x - i*(.62 - .09*y), .064*(1-y*.6)) for i in (-1, 1))
        ellipse = mark(hypot(x, (y+.49)*2) - .67, .057)
        return max(pillars * ramp(2*(1-abs(y))), ellipse)
    if tile == 8:  # Two directional chevrons for actual stat delta.
        return max(mark(y - (.41 - abs(x)*.89) - gap, .08) for gap in (-.23, .25)) * ramp(3*(.91-abs(x)))
    if tile == 9:  # Ward barrier with an opaque edge and segmented facets.
        hexagon = max(abs(x), abs(.5*x+.866*y), abs(.5*x-.866*y))
        return max(mark(hexagon-.72, .033)*.95, mark(hexagon-.59,.028)*.70,
                   (1-hexagon)*.22*ramp((.72-hexagon)*8)*(.68+.32*cos(30*(x+y))))
    if tile == 10:  # Slender horizontal trail, broken at its tail.
        return mark(y, max(.022, .21 * ((x+1)*.5)**1.15)) * ramp((x+1)*1.15) * ramp(6*(1-x))
    # Zone chip landing, a clipped ink crescent.
    return max(mark(hypot(x, y*1.78)-.71,.055)*(.48+.52*cos(a)**2),
               mark(hypot(x, y*1.9)-.45,.031)*.5) * ramp(4*(1-abs(x)))


def png_chunk(kind, data):
    return pack('>I', len(data)) + kind + data + pack('>I', crc32(kind + data))


def main():
    rows = bytearray()
    for py in range(SIZE * ROWS):
        rows.append(0)
        y = 1 - 2 * (py % SIZE + .5) / SIZE
        for px in range(SIZE * COLS):
            x = 2 * (px % SIZE + .5) / SIZE - 1
            tile = (py // SIZE) * COLS + px // SIZE
            opacity = alpha(tile, x, y) * ramp((1-abs(x))*20)*ramp((1-abs(y))*20)
            rows.extend((255, 255, 255, round(ramp(opacity)*255)))
    TARGET.write_bytes(b'\x89PNG\r\n\x1a\n' + png_chunk(b'IHDR', pack('>IIBBBBB', SIZE*COLS, SIZE*ROWS, 8, 6, 0, 0, 0)) +
                       png_chunk(b'IDAT', compress(rows, 8)) + png_chunk(b'IEND', b''))


def keyframe(effect, x, y, t):
    radius = hypot(x, y)
    angle = atan2(y, x)
    life = ramp(t * 8) * ramp((1 - t) * 3.5)
    if effect == 0:  # Landing: staggered paper wings fold outward into a floor imprint.
        stagger = t - (.09 if x < 0 else 0)
        spread = .30 + .54 * ramp(stagger * 1.6)
        raised = (1 - ramp(stagger * 2.2)) * .62
        width = .15 * ramp(1.2 - abs(y) * 1.1)
        paper = mark(abs(x) - (spread - .28 * (y - raised)), width)
        grain = .7 + .3 * cos(33 * (y+x)) ** 8
        flare = mark(hypot(x, (y + .47)*2.36) - (.36 + .45*t), .10*t+.025)
        return max(paper * mark(y-raised+.05, .49)*grain, flare * ramp(t*3)) * life
    if effect == 1:  # Manifest: constriction, cut through, asymmetric curved streamers.
        orbit = .43 + .38 * t
        spiral = mark(radius - (orbit + .12 * sin(3 * angle + 5*t)), .075)
        arc = spiral * (.24 + .76 * ramp(cos(2*angle + t*5))) * (1-abs(y)*.45)
        shear = mark(x - y * .33 - .10*sin(y*8), (.20-.13*t)*ramp(1-y*y))
        blades = ramp(cos(angle * 5 - 2*t))*mark(radius - (.34+.67*t), .22)
        return max(arc, shear * ramp(1-abs(y)) * ramp(1-t*1.09), blades * .53) * life
    if effect == 2:  # Negation: two separate slashes, the white core exposes rising shards.
        streak_a = mark(y - .94*x, .11+ .024*cos(x*32)) * ramp((t*3 - x)*3)
        streak_b = mark(y + .84*x, .12+ .021*cos(y*37)) * ramp((t*2.6 + x-.18)*3)
        halo = mark(radius - (.31 + t*.58), .044)*ramp(cos(angle*4+2*t))
        pieces = mark(radius - (.14 + t*.68), .08)*ramp(cos(angle*11+.7))**7
        return max(streak_a, streak_b, .75*halo, .85*pieces) * ramp(4*(1-radius)) * life
    if effect == 3:  # Collision: narrow skewed core with cones in opposing directions.
        f = 0.31 + t*.57
        nose = ramp(cos(angle-.61))**17 + .58*ramp(cos(angle-3.75))**14
        sweep = mark(radius-f, .16) * nose
        spikes = ramp(cos(7*angle+1.5))**11 * mark(radius-f-.14, .34)
        slash = mark(y-.56*x-.09*sin(x*9), .13*(1-x*x)) * mark(x, .88)
        return max(sweep, .78*spikes, slash * ramp(1-t*1.22)) * ramp(3*(1-radius)) * life
    # Destruction: irregular fissures push into the card, then break into sparks.
    breakline = abs(sin(4.7*angle + radius*(2.4+t) + cos(radius*31)*.17))**22
    halo = mark(radius - (.12 + .74*t), .28)
    chips = ramp(cos(angle*13-t*1.2))**10 * mark(radius - (.3+t*.61), .19)
    return max(breakline * halo, chips * .80) * ramp(4*(1-radius)) * life


def action_atlas():
    frames, actions = 8, 5
    rows = bytearray()
    for py in range(SIZE * actions):
        rows.append(0)
        y = 1 - 2 * (py % SIZE + .5) / SIZE
        for px in range(SIZE * frames):
            x = 2 * (px % SIZE + .5) / SIZE - 1
            phase = (px // SIZE + .52) / frames
            opacity = keyframe(py // SIZE, x, y, phase) * ramp((1-abs(x))*20) * ramp((1-abs(y))*20)
            rows.extend((255, 255, 255, round(ramp(opacity)*255)))
    TARGET.with_name('YakouActionFlipbooks.png').write_bytes(
        b'\x89PNG\r\n\x1a\n' + png_chunk(b'IHDR', pack('>IIBBBBB', SIZE*frames, SIZE*actions, 8, 6, 0, 0, 0)) +
        png_chunk(b'IDAT', compress(rows, 8)) + png_chunk(b'IEND', b''))


if __name__ == '__main__':
    main()
    action_atlas()
