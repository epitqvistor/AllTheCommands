"""Draws the window's own textures: art-src/ui-atlas.png, and the sprite list of mod.json (nativeClient.spritePatches).

    python tools/gen_ui_art.py

Then encode the atlas for the game (LECE's encoder, through the workspace's asset tool):

    vaal-assets.ps1 to-dds --in art-src/ui-atlas.png --out client/<TEXTURE> --force
    vaal-assets.ps1 to-dds --in art-src/sockets-atlas.png --out client/<SOCKET_TEXTURE> --force

Everything is drawn here from the palette of gen_ui.py; no game art is used. The game merges the sprites into its own
list (art/uiimages1.txt: name, texture, x1 y1 x2 y2, the last pixel included), so a .ui names them like a stock image.
Standard library only.
"""
import json
import math
import random
import struct
import zlib
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
NAMES = 'Art/2DArt/UIImages/Mods/all-the-commands/'
TEXTURE = 'Art/Textures/Interface/2D/2DArt/UIImages/Mods/all-the-commands/Ui.dds'
SIZE = 512
# The socket editor's orbs and links (SocketPicker): a texture of their own, as the first one is full.
SOCKET_TEXTURE = 'Art/Textures/Interface/2D/2DArt/UIImages/Mods/all-the-commands/Sockets.dds'
SOCKET_SIZE = (256, 128)
LINE = 2        # how thick the borders are: a 1-unit line is under a pixel at 1440p and below, and some were not drawn
GUTTER = 4      # free pixels around a sprite, filled with its own edge, so scaling never mixes in a neighbour

ACCENT, BRIGHT, EDGE = (179, 35, 29), (255, 90, 69), (90, 32, 35)

# The colours gen_ui.py draws borders in; each has its three pieces (LineEdgeCorner, LineEdgeAcross, LineEdgeDown).
LINES = {'Edge': EDGE, 'Strong': (156, 45, 45), 'Bright': BRIGHT, 'Item': (168, 87, 47), 'Icon': (90, 58, 26),
         'Done': (63, 138, 58), 'Failed': (138, 58, 42)}


def mix(a, b, t):
    t = min(1.0, max(0.0, t))
    return tuple(x + (y - x) * t for x, y in zip(a, b))


def ramp(stops, t):
    """The colour at t of [(position, colour), ...]."""
    for (p, a), (q, b) in zip(stops, stops[1:]):
        if t <= q:
            return mix(a, b, (t - p) / (q - p) if q > p else 1)
    return stops[-1][1]


def draw(w, h, shade, samples=1):
    """A w x h sprite; shade(x, y) gives (r, g, b, alpha 0-1) at a point, averaged over samples^2 points a pixel."""
    rows = []
    for y in range(h):
        row = []
        for x in range(w):
            r = g = b = a = 0.0
            for j in range(samples):
                for i in range(samples):
                    cr, cg, cb, ca = shade(x + (i + .5) / samples, y + (j + .5) / samples)
                    r, g, b, a = r + cr * ca, g + cg * ca, b + cb * ca, a + ca
            row.append((r / a, g / a, b / a, a / samples ** 2) if a else (0, 0, 0, 0))
        rows.append(row)
    return rows


def noise(period, cells, seed):
    """Smooth noise in -1..1 that repeats every `period` pixels."""
    rng = random.Random(seed)
    grid = [[rng.uniform(-1, 1) for _ in range(cells)] for _ in range(cells)]

    def at(x, y):
        u, v = x / period * cells, y / period * cells
        i, j = int(u), int(v)
        s, t = u - i, v - j
        s, t = s * s * (3 - 2 * s), t * t * (3 - 2 * t)
        p = lambda a, b: grid[b % cells][a % cells]
        return (p(i, j) * (1 - s) + p(i + 1, j) * s) * (1 - t) + (p(i, j + 1) * (1 - s) + p(i + 1, j + 1) * s) * t
    return at


def leather(base, strength, seed, size=256):
    """A seamless, nearly black surface with a faint red grain."""
    layers = [(noise(size, c, seed + c), k) for c, k in ((4, 1.0), (10, .7), (26, .5), (64, .35))]
    grain = random.Random(seed)

    def shade(x, y):
        n = sum(f(x, y) * k for f, k in layers) / 1.6
        n = n * strength + grain.uniform(-.8, .8)
        return tuple(max(0.0, c + n * k) for c, k in zip(base, (1.0, .5, .5))) + (1.0,)
    return draw(size, size, shade)


def push(stops, top, lip):
    """A button face, the same over its width so it stretches to any: a lit top line, a gradient, a dark foot."""
    def shade(_, y):
        t = y / 64
        if y < 3:
            return (*top, 1.0)
        if y > 61:
            return (*lip, 1.0)
        return (*ramp(stops, t), 1.0)
    return draw(64, 64, shade)


# The frame's profile from its outer side in: outline, red line, dark iron, bright inner line, shadow.
PROFILE = [(0, (4, 2, 2)), (1.5, (4, 2, 2)), (2, (122, 34, 32)), (3, (122, 34, 32)), (3.6, (44, 18, 18)), (7, (62, 26, 25)),
           (9, (24, 10, 10)), (9.4, (179, 48, 40)), (10.4, (179, 48, 40)), (10.8, (8, 3, 3)), (12, (8, 3, 3))]
THICK, CORNER = 12, 48


def edge(d):
    return (*ramp(PROFILE, d), 1.0) if 0 <= d <= THICK else (0, 0, 0, 0)


def gem(dx, dy, r, light=BRIGHT, dark=(120, 18, 16)):
    """A cut diamond of radius r about (0, 0): four facets and a dark setting; None outside it."""
    d = abs(dx) + abs(dy)
    if d > r:
        return None
    if d > r - 2:
        return (10, 4, 4, 1.0)
    facet = (.95 if dy < 0 else .35) + (.15 if dx < 0 else -.1)
    return (*mix(dark, light, facet * (1 - .25 * d / r)), 1.0)


def corner(x, y):
    """The top left corner: the two sides meet, a gem sits on the joint, and two tapering spurs run along the sides."""
    stone = gem(x - 15, y - 15, 13.5)
    if stone:
        return stone
    near, along = min(x, y), max(x, y)
    if 24 < along < CORNER:          # the spurs
        width = 5.5 * (1 - (along - 24) / (CORNER - 24)) ** .8
        if abs(near - 15) < width:
            return (*mix((179, 48, 40), (52, 18, 18), abs(near - 15) / width), 1.0)
    setting = abs(x - 15) + abs(y - 15)
    if setting < 18:
        return (*mix((150, 46, 42), (40, 15, 15), (setting - 13.5) / 4.5), 1.0)
    return edge(near)


def diamond(size, light, dark):
    return draw(size, size, lambda x, y: gem(x - size / 2, y - size / 2, size / 2, light, dark) or (0, 0, 0, 0), 4)


def close(face, border, cross):
    def shade(x, y):
        if min(x, y, 40 - x, 40 - y) < 1:
            return (*border, 1.0)
        u, v = abs((x - 20) + (y - 20)) / math.sqrt(2), abs((x - 20) - (y - 20)) / math.sqrt(2)
        if min(u, v) < 1.5 and max(u, v) < 11:
            return (*cross, 1.0)
        return (*mix(face, (10, 5, 5), y / 40), 1.0)
    return draw(40, 40, shade, 4)


def arrow(x, y):
    half = 7 * (1 - (y - 6) / 8)
    return (*BRIGHT, 1.0) if 6 <= y <= 14 and abs(x - 10) <= half else (0, 0, 0, 0)


def stroke(points, width, colour):
    """A line through the points, in 24 x 24."""
    def shade(x, y):
        for (ax, ay), (bx, by) in zip(points, points[1:]):
            t = min(1, max(0, ((x - ax) * (bx - ax) + (y - ay) * (by - ay)) / ((bx - ax) ** 2 + (by - ay) ** 2)))
            if math.hypot(x - ax - t * (bx - ax), y - ay - t * (by - ay)) < width / 2:
                return (*colour, 1.0)
        return (0, 0, 0, 0)
    return shade


def sprites():
    flip = CORNER      # a right or bottom piece is its left or top one mirrored
    yield 'Window', 'tile', leather((8, 5, 5), 3.0, 11)
    yield 'Panel', 'tile', leather((15, 9, 9), 4.0, 29)
    raised, accent = (36, 20, 21), ACCENT
    for name, stops, top, lip in (
            ('ButtonNormal', [(0, (52, 29, 30)), (.5, raised), (1, (25, 13, 14))], (104, 44, 45), (12, 6, 6)),
            ('ButtonHover', [(0, (98, 36, 33)), (.5, (66, 25, 24)), (1, (46, 18, 18))], BRIGHT, (20, 8, 8)),
            ('ButtonPressed', [(0, (18, 9, 9)), (.5, (30, 14, 14)), (1, (44, 19, 19))], (8, 4, 4), (104, 44, 45)),
            ('PrimaryNormal', [(0, (172, 34, 28)), (.5, (134, 22, 18)), (1, accent)], BRIGHT, (70, 10, 9)),
            ('PrimaryHover', [(0, (205, 50, 40)), (.5, (166, 32, 26)), (1, (208, 54, 42))], (255, 170, 140), (90, 14, 12)),
            ('PrimaryPressed', [(0, (92, 14, 12)), (.5, (112, 18, 15)), (1, (134, 24, 20))], (48, 8, 8), BRIGHT)):
        yield name, 'edge', push(stops, top, lip)
    yield 'RowSelected', 'edge', draw(128, 32, lambda x, y: (
        *mix(mix((142, 28, 23), (58, 13, 12), x / 128), (30, 8, 8), abs(y - 16) / 16 * .35), 1.0))
    yield 'PreviewHeader', 'edge', draw(128, 64, lambda x, y: (
        *mix((86, 40, 16), (30, 13, 7), min(1, (abs(x - 64) / 64) ** 1.6 * .8 + abs(y - 32) / 32 * .35)), 1.0))
    yield 'Rule', 'edge', draw(128, 4, lambda x, y: (*mix(BRIGHT, (156, 45, 45), x / 40), (1 - x / 128) ** .7), 2)
    yield 'Ornament', 'clear', diamond(20, BRIGHT, (120, 18, 16))
    yield 'ButtonGem', 'clear', diamond(20, (255, 246, 238), (214, 120, 100))
    yield 'Arrow', 'clear', draw(20, 20, arrow, 4)
    yield 'Tick', 'clear', draw(24, 24, stroke([(4, 13), (9, 19), (20, 4)], 3, (182, 245, 168)), 4)
    yield 'Cross', 'clear', draw(24, 24, lambda x, y: max(
        (stroke(line, 3, (255, 179, 163))(x, y) for line in ([(5, 5), (19, 19)], [(19, 5), (5, 19)])), key=lambda c: c[3]), 4)
    yield 'CloseNormal', 'edge', close((36, 20, 21), (156, 45, 45), (255, 122, 92))
    yield 'CloseHover', 'edge', close(ACCENT, BRIGHT, (255, 255, 255))
    yield 'ClosePressed', 'edge', close((92, 14, 12), (156, 45, 45), (255, 211, 190))
    for name, w, h, shade in (           # the corners are square and hold the gem
            ('BorderTopLeft', flip, flip, corner),
            ('BorderTopRight', flip, flip, lambda x, y: corner(flip - x, y)),
            ('BorderBottomLeft', flip, flip, lambda x, y: corner(x, flip - y)),
            ('BorderBottomRight', flip, flip, lambda x, y: corner(flip - x, flip - y)),
            ('BorderTop', 64, THICK, lambda x, y: edge(y)),
            ('BorderBottom', 64, THICK, lambda x, y: edge(THICK - y)),
            ('BorderLeft', THICK, 64, lambda x, y: edge(x)),
            ('BorderRight', THICK, 64, lambda x, y: edge(THICK - x))):
        yield name, 'clear' if w == h else 'edge', draw(w, h, shade, 4)
    for name, colour in LINES.items():
        for piece, w, h in (('Corner', LINE, LINE), ('Across', 64, LINE), ('Down', LINE, 64)):
            yield f'Line{name}{piece}', 'edge', draw(w, h, lambda x, y, c=colour: (*c, 1.0))


# The game's socket colours: highlight, body, shadow.
SOCKET_COLOURS = {
    'R': ((255, 120, 100), (196, 36, 26), (70, 8, 5)),
    'G': ((170, 245, 140), (47, 158, 42), (10, 55, 10)),
    'B': ((150, 190, 255), (42, 95, 214), (10, 28, 90)),
    'W': ((255, 255, 255), (205, 210, 216), (95, 100, 108)),
    'A': ((140, 146, 160), (44, 47, 56), (11, 12, 16)),
    'D': ((250, 205, 130), (168, 116, 44), (67, 42, 11)),
}
ORB = 64                                       # drawn size; sockets_{i}_* buttons stretch it
LINK_W, LINK_H = 32, 28                        # the bar is in the middle; the rest is room to click


def orb(colour, state):
    """A socket: a gold-rimmed iron setting holding a glossy sphere (abyssal: a dark sphere with a blue eye; E: empty,
    a dark hole with a faint +). state: Normal, Hover (a bright rim), Pressed (darker)."""
    c = ORB / 2
    shade_k = .72 if state == 'Pressed' else 1.0

    def dim(rgb, k=shade_k):
        return tuple(v * k for v in rgb)

    def shade(x, y):
        dx, dy = x - c, y - c
        d = math.hypot(dx, dy)
        if d > 30.5:
            if state == 'Hover' and d < 32:
                return (*BRIGHT, (32 - d) / 1.5)
            return (0, 0, 0, 0)
        if d > 28:                              # the gold rim
            t = (d - 28) / 2.5
            return (*dim(mix((240, 205, 140), (90, 62, 26), abs(t - .4) * 1.6)), 1.0)
        if d > 24.5:                            # the iron setting
            light = .5 + .5 * (-(dx + dy) / (d * 1.41 or 1))
            rim = BRIGHT if state == 'Hover' else (70, 52, 40)
            return (*dim(mix((14, 9, 8), rim, light * .55)), 1.0)
        if colour == 'E':                       # an empty socket
            plus = (abs(dx) < 1.6 and abs(dy) < 9) or (abs(dy) < 1.6 and abs(dx) < 9)
            base = mix((6, 4, 4), (34, 22, 20), d / 24.5)
            return (*dim((200, 170, 150) if plus else base, .9 if plus and state != 'Hover' else shade_k), 1.0)
        light, body, dark = SOCKET_COLOURS[colour]
        r = 24.5
        # A sphere lit from the top left: the body darkens towards the edge and away from the light.
        lx, ly = dx + 8, dy + 9
        t = min(1.0, math.hypot(lx, ly) / (r * 1.45))
        rgb = ramp([(0, light), (.35, body), (1, dark)], t)
        if colour == 'A':                       # the abyssal eye
            ex, ey = dx / 15, dy / 8.5
            if ex * ex + ey * ey < 1 and abs(dy) < 8.5 * math.sqrt(max(0, 1 - ex * ex)):
                iris = math.hypot(dx, dy * 1.05)
                rgb = (10, 12, 30) if iris < 2.8 else mix((150, 160, 255), (40, 50, 150), iris / 7.5) if iris < 7.5 \
                    else mix((215, 222, 255), (120, 130, 175), abs(dy) / 8.5)
        spec = math.hypot(dx + 8.5, dy + 9.5)
        if spec < 5.5:                          # the shine
            rgb = mix(rgb, (255, 255, 255), (1 - spec / 5.5) ** 1.3 * .9)
        rgb = mix(rgb, (0, 0, 0), max(0, (d - 21) / 3.5) * .45)
        return (*dim(rgb), 1.0)
    return draw(ORB, ORB, shade, 3)


def link(on, state):
    """Between two sockets: a gold bar while they are linked, else a dark gap with a dot."""
    k = .72 if state == 'Pressed' else 1.15 if state == 'Hover' else 1.0

    def shade(x, y):
        if on:
            top = LINK_H / 2 - 5
            if not top <= y <= LINK_H - top:
                return (0, 0, 0, 0)
            rgb = ramp([(0, (255, 236, 190)), (.35, (222, 186, 120)), (1, (110, 78, 32))], (y - top) / 10)
            return (*tuple(min(255, v * k) for v in rgb), 1.0)
        d = math.hypot(x - LINK_W / 2, y - LINK_H / 2)
        if d < 3:
            return (*tuple(min(255, v * k) for v in (110, 70, 60)), 1.0)
        if abs(y - LINK_H / 2) < 1.5:
            return (*tuple(min(255, v * k) for v in (60, 22, 22)), .8)
        return (0, 0, 0, 0)
    return draw(LINK_W, LINK_H, shade, 4)


STATES = ('Normal', 'Hover', 'Pressed')


def socket_sprites():
    """The empty socket and the unlinked gap: the filled sockets and the link are the game's own (gen_ui.py)."""
    for state in STATES:
        yield f'SocketE{state}', 'clear', orb('E', state)
    for state in STATES:
        yield f'LinkOff{state}', 'clear', link(False, state)


def pack(art_list=None, size=(SIZE, SIZE)):
    """Places the sprites on the atlas, tallest first, in rows: the pixels and each sprite's (x1, y1, x2, y2)."""
    W, H = size
    atlas = [[(0, 0, 0, 0)] * W for _ in range(H)]
    places, x, y, shelf = {}, 0, 0, 0
    for name, fill, art in sorted(sprites() if art_list is None else art_list, key=lambda s: -len(s[2])):
        w, h = len(art[0]), len(art)
        gutter = 0 if w == 256 else GUTTER      # the two tiles fill the first row; the game cuts tiles at their edge
        if x + w + 2 * gutter > W:
            x, y, shelf = 0, y + shelf, 0
        assert y + h + 2 * gutter <= H, f'{name} does not fit the atlas'
        for j in range(-gutter, h + gutter):
            for i in range(-gutter, w + gutter):
                inside = 0 <= i < w and 0 <= j < h
                if inside or fill == 'edge':
                    atlas[y + gutter + j][x + gutter + i] = art[min(h - 1, max(0, j))][min(w - 1, max(0, i))]
        places[name] = (x + gutter, y + gutter, x + gutter + w - 1, y + gutter + h - 1)
        x, shelf = x + w + 2 * gutter, max(shelf, h + 2 * gutter)
    return atlas, places


def write_png(path, rows):
    def chunk(tag, data):
        return struct.pack('>I', len(data)) + tag + data + struct.pack('>I', zlib.crc32(tag + data))
    raw = b''.join(b'\0' + bytes(round(c) for r, g, b, a in row for c in (r, g, b, a * 255)) for row in rows)
    path.parent.mkdir(exist_ok=True)
    path.write_bytes(b'\x89PNG\r\n\x1a\n' + chunk(b'IHDR', struct.pack('>IIBBBBB', len(rows[0]), len(rows), 8, 6, 0, 0, 0))
                     + chunk(b'IDAT', zlib.compress(raw, 9)) + chunk(b'IEND', b''))


def write_manifest(textures):
    """textures: [(texture, places), ...]."""
    path = ROOT / 'mod.json'
    manifest = json.loads(path.read_text(encoding='utf-8'))
    client = manifest['nativeClient']
    client['spritePatches'] = sorted(({'name': NAMES + name, 'texture': texture, 'x1': x1, 'y1': y1, 'x2': x2, 'y2': y2}
                                      for texture, places in textures for name, (x1, y1, x2, y2) in places.items()),
                                     key=lambda s: s['name'])
    client['overlays'] = [o for o in client['overlays'] if '.dds' not in o] + [
        f for texture, _ in textures for f in (texture, texture + '.header')]
    path.write_text(json.dumps(manifest, indent=2, ensure_ascii=False) + '\n', encoding='utf-8')


if __name__ == '__main__':
    atlas, places = pack()
    write_png(ROOT / 'art-src/ui-atlas.png', atlas)
    socket_atlas, socket_places = pack(list(socket_sprites()), SOCKET_SIZE)
    write_png(ROOT / 'art-src/sockets-atlas.png', socket_atlas)
    write_manifest([(TEXTURE, places), (SOCKET_TEXTURE, socket_places)])
    print(f'{len(places)} + {len(socket_places)} sprites')
