# Synthetic chess squares: random piece set, board colours, highlight, coordinates, hints, arrows, badges, misalignment, native size.
import os, random, colorsys
import numpy as np
from PIL import Image, ImageDraw, ImageFont, ImageFilter
CLASSES = '.PNBRQKpnbrqk'
FREE = 'cburnett merida chessnut pirouetti fantasy spatial celtic mpchess firi totoy papercut rhosgfx pixel kiwen-suwi'.split()
THEMES = [('#EBECD0','#739552'),('#EEEED2','#769656'),('#F0D9B5','#B58863'),('#ECECD7','#4D6D92'),('#DEE3E6','#8CA2AD'),('#C5D5DC','#7A9DB2'),
 ('#F0F1F0','#8476BA'),('#FEFFFE','#FBD9E1'),('#EBECE8','#316549'),('#667188','#28333F'),('#DCDCDC','#ABABAB'),('#E0E9E9','#909B9B'),('#B9B9B9','#636363'),
 ('#FCE4B2','#D18815'),('#E5D3C4','#B8A590'),('#EFEFEF','#C2D7E2'),('#F3F3F4','#6A9B41'),('#FFFFDD','#86A666'),('#EAE9D2','#4B7399'),('#F5DBC3','#BB5746'),
 ('#C7C7C7','#7A7A7A'),('#D9E4E8','#7B9EB2'),('#9F90B0','#7D4A8D'),('#EDC9A2','#D3A36A'),('#CCB7AE','#706677'),('#FFFFFF','#888888')]
HILITE = [(255,255,51),(155,199,0),(235,97,80),(255,170,0),(82,176,220),(20,85,30),(247,247,105),(100,200,100)]
FONTS = [f for f in ('segoeuib.ttf','arialbd.ttf','arial.ttf','segoeui.ttf','verdanab.ttf') if os.path.exists('C:/Windows/Fonts/' + f)]
FILT = [Image.BOX, Image.BILINEAR, Image.BICUBIC, Image.LANCZOS, Image.HAMMING]
_pieces, _boards, _fonts = {}, [], {}
def hexc(h): return tuple(int(h[i:i+2], 16) for i in (1, 3, 5))
def fname(cls): return ('w' if cls.isupper() else 'b') + cls.upper() + '.png'
def piece(root, s, cls):
    k = (root, s, cls)
    if k not in _pieces: _pieces[k] = Image.open(os.path.join(root, s, fname(cls))).convert('RGBA')
    return _pieces[k]
def boards(d):
    if not _boards:
        for f in sorted(os.listdir(d)):
            if f.endswith(('.jpg', '.png')) and not any(x in f for x in ('thumb', 'orig', 'horsey', 'svg')):
                im = Image.open(os.path.join(d, f)).convert('RGB'); _boards.append(im.resize((1024, 1024)) if im.size[0] != im.size[1] or im.size[0] % 8 else im)
    return _boards
def font(r, px):
    k = (r.choice(FONTS), px)
    if k not in _fonts: _fonts[k] = ImageFont.truetype('C:/Windows/Fonts/' + k[0], px)
    return _fonts[k]
def restyle(r, p, white):
    """Same silhouette, different artist: stroke weight, proportions, palette, shading, halo."""
    n = p.size[0]
    if r.random() < .45:                                        # thicker or thinner dark strokes
        rgb = p.convert('RGB').filter((ImageFilter.MinFilter if r.random() < .6 else ImageFilter.MaxFilter)(r.choice([3, 5]))); rgb.putalpha(p.getchannel('A')); p = rgb
    if r.random() < .75:                                        # proportions: six control points move independently (head / waist / base)
        j = lambda q=.075: r.uniform(-q, q) * n; h = n // 2; mid = h + j(.09); tl, tr, bl, br, ml, mr = [(x0 + j(), y0 + j(.05)) for x0, y0 in ((0, 0), (n, 0), (0, n), (n, n))] + [(j(), mid), (n + j(), mid + j(.03))]
        p = p.transform((n, n), Image.MESH, [((0, 0, n, h), (*tl, *ml, *mr, *tr)), ((0, h, n, n), (*ml, *bl, *br, *mr))], Image.BILINEAR)
    x = np.asarray(p).astype(np.float32); u = r.random()
    if u < .5:                                                  # repaint from luminance
        l = (x[..., :3] @ np.array([.3, .59, .11], np.float32) / 255)[..., None]
        if white: hi = np.array([r.uniform(205, 255), r.uniform(200, 255), r.uniform(165, 255)]); lo = np.array([r.uniform(0, 165)] * 3) * np.array([1, r.uniform(.85, 1), r.uniform(.7, 1)])
        else: lo = np.array([r.uniform(0, 105), r.uniform(0, 90), r.uniform(0, 90)]) if r.random() < .5 else np.array([r.uniform(0, 100)] * 3); hi = lo + (255 - lo) * r.uniform(.08, 1)
        x[..., :3] = lo + (hi - lo) * l
    elif u < .75:
        g = np.array([r.uniform(.72, 1), r.uniform(.72, 1), r.uniform(.6, 1)]) if white else np.array([r.uniform(.6, 1.3)] * 3); x[..., :3] = np.clip(x[..., :3] * g, 0, 255)
    if r.random() < .35:                                        # soft light from one side
        q = np.linspace(r.uniform(.72, 1), r.uniform(.8, 1.1), n, dtype=np.float32); q = q[None, :, None] if r.random() < .6 else q[:, None, None]; x[..., :3] = np.clip(x[..., :3] * q, 0, 255)
    p = Image.fromarray(x.astype(np.uint8), 'RGBA')
    if r.random() < .15:                                        # outline or shadow behind the piece
        a = p.getchannel('A').filter(ImageFilter.MaxFilter(r.choice([5, 7, 9]))); v = r.choice([255, 0]); h = Image.new('RGBA', (n, n), (v, v, v, 0)); h.putalpha(a if v else a.point(lambda z: z // 3)); h.alpha_composite(p); p = h
    return p
def sample(r, root, s, cls, bdir, hard=True):
    S = r.choice([22, 28, 36, 45, 56, 64, 76, 88, 100, 120]) + r.randint(-3, 3); m = max(3, S // 8); W = S + 2 * m
    u = r.random(); isdark = r.random() < .5
    if u < (.6 if hard else .85):
        a, b = map(hexc, r.choice(THEMES)); j = 9 if hard else 2
        a, b = [tuple(min(255, max(0, c + r.randint(-j, j))) for c in q) for q in (a, b)]
        c0, c1 = (b, a) if isdark else (a, b); im = Image.new('RGB', (W, W), c1); im.paste(c0, (m, m, m + S, m + S))
    elif u < .8 and hard:
        h, sat, v = r.random(), r.random() * .6, r.uniform(.55, 1)
        a = tuple(int(255 * x) for x in colorsys.hsv_to_rgb(h, sat * .5, v)); b = tuple(int(255 * x) for x in colorsys.hsv_to_rgb((h + r.uniform(-.1, .1)) % 1, sat, v * r.uniform(.35, .85)))
        c0, c1 = (b, a) if isdark else (a, b); im = Image.new('RGB', (W, W), c1); im.paste(c0, (m, m, m + S, m + S))
    else:
        t = r.choice(boards(bdir)); q = t.size[0] // 8; f, k = r.randint(1, 6), r.randint(1, 6); e = q * m // S
        im = t.crop((f * q - e, k * q - e, (f + 1) * q + e, (k + 1) * q + e)).resize((W, W), Image.BILINEAR); c0 = im.getpixel((W // 2, W // 2)); c1 = im.getpixel((1, W // 2))
    d = ImageDraw.Draw(im, 'RGBA'); box = (m, m, m + S - 1, m + S - 1)
    if r.random() < (.28 if hard else .15): d.rectangle(box, fill=r.choice(HILITE) + (r.randint(70, 170),))
    if r.random() < .25:
        px = max(7, int(S * r.uniform(.16, .26))); tx = r.choice('12345678abcdefgh'); w = px * .6
        pos = r.choice([(m + S * .04, m + S * .02), (m + S * .97 - w, m + S * .96 - px * 1.15), (m + S * .97 - w, m + S * .02), (m + S * .04, m + S * .96 - px * 1.15)])
        d.text(pos, tx, font=font(r, px), fill=c1)
    if cls != '.':
        k = r.uniform(.8, 1.03) if hard else r.uniform(.9, 1.0); n = max(12, int(S * k)); p = piece(root, s, cls)
        if hard: p = restyle(r, p, cls.isupper())
        p = p.resize((n, n), r.choice(FILT)); o = S * (.05 if hard else .015); im.paste(p, (int(m + (S - n) / 2 + r.uniform(-o, o)), int(m + (S - n) / 2 + r.uniform(-o, o))), p)
    d = ImageDraw.Draw(im, 'RGBA'); c = W / 2
    if r.random() < .14:
        if cls == '.' and r.random() < .7: q = S * r.uniform(.1, .19); d.ellipse((c - q, c - q, c + q, c + q), fill=r.choice([(0, 0, 0, 36), (20, 85, 30, 128), (0, 0, 0, 60), (130, 150, 105, 255)]))
        else: q = S * .5; d.ellipse((c - q, c - q, c + q, c + q), outline=(0, 0, 0, r.randint(30, 70)), width=max(2, int(S * .085)))
    if hard and r.random() < .13:
        ang = r.uniform(0, 2 * np.pi); dx, dy = np.cos(ang) * S, np.sin(ang) * S; ox, oy = r.choice([(0, 0), (0, 0), (r.uniform(-.4, .4) * S, r.uniform(-.4, .4) * S)]); s0 = r.choice([-1, 0])
        d.line((c + ox + s0 * dx, c + oy + s0 * dy, c + ox + dx, c + oy + dy), fill=r.choice([(255, 170, 0), (155, 199, 0), (21, 120, 27), (72, 193, 249), (248, 85, 63), (150, 190, 70)]) + (r.randint(110, 205),), width=max(3, int(S * r.uniform(.12, .24))))
    if r.random() < .06:
        q = S * r.uniform(.15, .24); x, y = r.choice([(m + S, m), (m, m), (m + S - q, m + q), (m + S, m + S)]); d.ellipse((x - q, y - q, x + q, y + q), fill=r.choice([(129, 182, 76), (38, 194, 163), (247, 198, 49), (250, 65, 45), (255, 164, 89), (116, 155, 191)]) + (255,))
    j = S * (.045 if hard else .015); z = r.uniform(-.03, .03) * S if hard else 0; x, y = m + r.uniform(-j, j), m + r.uniform(-j, j)
    im = im.transform((32, 32), Image.EXTENT, (x + z, y + z, x + S - z, y + S - z), Image.BILINEAR) if S < 40 else im.resize((32, 32), r.choice(FILT[:4]), box=(max(0, x + z), max(0, y + z), min(W, x + S - z), min(W, y + S - z)))
    a = np.asarray(im)
    if hard and r.random() < .3: a = np.clip((a.astype(np.float32) - 128) * r.uniform(.8, 1.12) + 128 + r.uniform(-14, 14), 0, 255).astype(np.uint8)
    return a
def chunk(args):
    seed, n, root, sets, bdir, hard = args; r = random.Random(seed); X = np.empty((n, 32, 32, 3), np.uint8); Y = np.empty(n, np.int64)
    for i in range(n):
        c = r.randrange(13); X[i] = sample(r, root, r.choice(sets), CLASSES[c], bdir, hard); Y[i] = c
    return X, Y
