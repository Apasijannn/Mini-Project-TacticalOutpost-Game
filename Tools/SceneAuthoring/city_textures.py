"""Paints the signs, graffiti, litter and stains used by the BLACKOUT CITY map. Run from the project root: python Tools/SceneAuthoring/city_textures.py"""
import math, os
import numpy as np
from PIL import Image, ImageDraw, ImageFilter, ImageFont, ImageChops

OUT = "Assets/TacticalOutpost/Textures/City/"
F = "C:/Windows/Fonts/"
rng = np.random.default_rng(2612)


def font(name, size):
    return ImageFont.truetype(F + name, size)


def noise(w, h, cell, octaves=4):
    out = np.zeros((h, w)); amp, total = 1.0, 0.0
    for o in range(octaves):
        c = max(2, cell >> o)
        g = rng.random((h // c + 3, w // c + 3)).astype(np.float32)
        big = np.asarray(Image.fromarray(g).resize(((w // c + 3) * c, (h // c + 3) * c), Image.BICUBIC))
        out += amp * big[:h, :w]; total += amp; amp *= .55
    return np.clip(out / total, 0, 1)


def weather(im, rust=.55, scratches=90):
    """Chipped paint, rust runs and grime so nothing looks freshly printed."""
    w, h = im.size
    a = np.asarray(im.convert("RGB")).astype(np.float32)
    grime = noise(w, h, 160)[..., None]
    a *= .45 + .55 * np.clip(grime * 1.6, 0, 1)
    n = noise(w, h, 70, 5)
    edge = np.minimum.reduce([np.tile(np.arange(w), (h, 1)), np.tile(np.arange(w)[::-1], (h, 1)), np.tile(np.arange(h)[:, None], (1, w)), np.tile(np.arange(h)[::-1][:, None], (1, w))]) / 60.0
    chip = n + .22 * np.clip(1 - edge, 0, 1) > (1.13 - rust * .6)
    rustc = np.stack([88 + 40 * n, 46 + 18 * n, 26 + 8 * n], -1)
    a[chip] = rustc[chip]
    im = Image.fromarray(np.clip(a, 0, 255).astype(np.uint8)); d = ImageDraw.Draw(im, "RGBA")
    for _ in range(scratches):
        x, y = rng.integers(0, w), rng.integers(0, h); L = rng.integers(10, 120); t = rng.random() * .6 - .3
        d.line([x, y, x + L * math.cos(t), y + L * math.sin(t)], fill=(20, 18, 16, int(rng.integers(40, 130))), width=int(rng.integers(1, 3)))
    for _ in range(14):
        x = int(rng.integers(0, w)); L = int(rng.integers(60, h)); d.line([x, 0, x + int(rng.integers(-6, 6)), L], fill=(60, 34, 20, 70), width=int(rng.integers(2, 7)))
    return im


def centre(d, text, f, y, w, fill):
    b = d.textbbox((0, 0), text, font=f); d.text(((w - b[2] + b[0]) / 2 - b[0], y), text, font=f, fill=fill)


def fit(text, name, width, start):
    s = start
    while font(name, s).getlength(text) > width: s -= 4
    return font(name, s)


def sign(name, bg, fg, lines, stripe=None, arrow=0, size=(1024, 512)):
    w, h = size; im = Image.new("RGB", size, bg); d = ImageDraw.Draw(im)
    d.rectangle([14, 14, w - 15, h - 15], outline=fg, width=8)
    top = 40
    if stripe:
        for x in range(-h, w + h, 88): d.polygon([(x, 22), (x + 44, 22), (x + 4, 92), (x - 40, 92)], fill=stripe)
        for x in range(-h, w + h, 88): d.polygon([(x, h - 92), (x + 44, h - 92), (x + 4, h - 22), (x - 40, h - 22)], fill=stripe)
        top = 108
    room = h - top - (108 if stripe else 40); total = sum(k for _, _, k in lines); y = top
    for text, f, k in lines:
        slot = room * k / total; ft = fit(text, f, w - 110 - (170 if arrow else 0), int(slot * .95)); b = ft.getbbox(text)
        x = 55 + (170 if arrow < 0 else 0); span = w - 110 - (170 if arrow else 0)
        d.text((x + (span - ft.getlength(text)) / 2, y + (slot - (b[3] - b[1])) / 2 - b[1]), text, font=ft, fill=fg); y += slot
    if arrow:
        cx, cy = (w - 120 if arrow > 0 else 120), h / 2; s = arrow
        d.polygon([(cx + 70 * s, cy), (cx - 10 * s, cy - 80), (cx - 10 * s, cy - 30), (cx - 75 * s, cy - 30), (cx - 75 * s, cy + 30), (cx - 10 * s, cy + 30), (cx - 10 * s, cy + 80)], fill=fg)
    weather(im).save(OUT + name + ".png")


def graffiti(name, text, color, f="Inkfree.ttf", size=(1024, 512), px=230):
    """Spray paint: soft edge, uneven coverage, drips."""
    w, h = size; mask = Image.new("L", size, 0); d = ImageDraw.Draw(mask); rows = text.split("\n")
    ft = min((fit(r, f, w - 120, px) for r in rows), key=lambda q: q.size); lh = ft.size * 1.02; y = (h - lh * len(rows)) / 2 - 10
    for r in rows:
        x = (w - ft.getlength(r)) / 2 + rng.integers(-20, 20); d.text((x, y), r, font=ft, fill=255, stroke_width=max(5, ft.size // 24), stroke_fill=255)
        for _ in range(7):
            dx = int(rng.integers(int(x), int(x + ft.getlength(r)))); base = int(y + lh * .8)
            if mask.getpixel((min(w - 1, dx), min(h - 1, base - 18))) > 100: d.line([dx, base - 18, dx, base + int(rng.integers(20, 110))], fill=235, width=int(rng.integers(3, 7)))
        y += lh
    mask = mask.rotate(float(rng.uniform(-4, 4)), Image.BICUBIC)
    halo = np.asarray(mask.filter(ImageFilter.GaussianBlur(16))).astype(np.float32) * .35; core = np.asarray(mask.filter(ImageFilter.GaussianBlur(2))).astype(np.float32)
    al = np.clip(np.maximum(core, halo) * (.55 + .6 * noise(w, h, 40)), 0, 255)
    rgb = np.ones((h, w, 3)) * np.array(color); Image.fromarray(np.dstack([rgb, al]).astype(np.uint8)).save(OUT + name + ".png")


def blob(s, rough=.5, spikes=0):
    y, x = np.mgrid[0:s, 0:s] / (s / 2) - 1; r = np.hypot(x, y); t = np.arctan2(y, x)
    edge = .62 + rough * (noise(s, s, s // 4, 5) - .5)
    if spikes: edge += .16 * np.abs(np.sin(t * spikes + 3 * noise(s, s, s // 2))) ** 6
    return np.clip((edge - r) * 9, 0, 1) * (r < .97)


def stains():
    """2x2 atlas: oil, soot, dried blood, skid marks."""
    s = 512; sheet = np.zeros((s * 2, s * 2, 4), np.float32)
    def put(cx, cy, rgb, a): sheet[cy * s:(cy + 1) * s, cx * s:(cx + 1) * s] = np.dstack([np.ones((s, s, 3)) * np.array(rgb), np.clip(a, 0, 1) * 255])
    put(0, 0, (9, 9, 11), blob(s, .6) * (.55 + .5 * noise(s, s, 90)))
    y, x = np.mgrid[0:s, 0:s] / (s / 2) - 1; r = np.hypot(x, y); put(1, 0, (7, 6, 6), np.clip(1.05 - r, 0, 1) ** 1.3 * (.35 + .95 * noise(s, s, 80, 5)))
    b = blob(s, .7, 9); drops = np.zeros((s, s))
    for _ in range(70):
        a, q = rng.random() * 6.283, .45 + rng.random() * .5; cx, cy, rr = math.cos(a) * q, math.sin(a) * q, .006 + rng.random() ** 3 * .05
        drops = np.maximum(drops, np.clip((rr - np.hypot(x - cx, y - cy)) * 60, 0, 1))
    put(0, 1, (44, 5, 4), np.maximum(b * (.7 + .35 * noise(s, s, 60)), drops) * .93)
    sk = np.zeros((s, s))
    for off in (-.34, .34):
        c = off + .12 * np.sin(y * 1.7 + .6); sk = np.maximum(sk, np.clip(1 - np.abs(x - c) / .085, 0, 1) ** .5)
    put(1, 1, (10, 10, 11), sk * np.clip(1.15 - np.abs(y) ** 3 * 1.2, 0, 1) * (.25 + .75 * noise(s, s, 26)) * .85)
    Image.fromarray(sheet.astype(np.uint8)).save(OUT + "City_Stains.png")


def litter():
    """4x4 atlas with hard alpha: newspapers, flyers, cardboard, leaves, glass."""
    c = 256; sheet = Image.new("RGBA", (c * 4, c * 4), (90, 85, 76, 0))
    for i in range(16):
        im = Image.new("RGBA", (c, c), (0, 0, 0, 0)); d = ImageDraw.Draw(im); k = i // 4
        if k < 2:
            col = [(176, 170, 152), (188, 184, 172), (164, 152, 126), (150, 60, 44), (196, 178, 120), (182, 180, 176), (120, 134, 140), (172, 160, 136)][i]
            q = [(30 + rng.integers(-14, 20), 24 + rng.integers(-10, 16)), (224 + rng.integers(-18, 14), 30 + rng.integers(-14, 14)), (228 + rng.integers(-18, 12), 226 + rng.integers(-18, 12)), (26 + rng.integers(-8, 18), 230 + rng.integers(-16, 10))]
            d.polygon([tuple(map(int, p)) for p in q], fill=col + (255,))
            d.rectangle([54, 48, 200, 72], fill=(40, 38, 36, 255))
            for y in range(90, 206, 11):
                for x0 in ((54, 118), (134, 200)): d.line([x0[0], y, x0[1] - int(rng.integers(0, 22)), y], fill=(86, 82, 76, 255), width=3)
            if i % 3 == 0: d.rectangle([134, 92, 200, 148], fill=(70, 70, 68, 255))
        elif k == 2:
            if i % 2 == 0:
                pts = [(128 + math.cos(a) * r, 128 + math.sin(a) * r * .8) for a, r in ((j * 6.283 / 11, rng.uniform(70, 116)) for j in range(11))]; col = (116, 84, 52)
                d.polygon(pts, fill=col + (255,)); d.line([40, 128, 216, 122], fill=(84, 60, 38, 255), width=4)
            else:
                for _ in range(26):
                    x, y, r = rng.integers(24, 232), rng.integers(24, 232), rng.integers(4, 17); a = rng.random() * 6
                    d.polygon([(x + math.cos(a + t) * r * rng.uniform(.5, 1.2), y + math.sin(a + t) * r * rng.uniform(.5, 1.2)) for t in (0, 2.1, 4.0)], fill=(128, 150, 152, 255))
        else:
            for _ in range(9):
                x, y, L, a = rng.integers(46, 210), rng.integers(46, 210), rng.uniform(20, 36), rng.random() * 6.283; col = [(104, 62, 26), (128, 84, 34), (84, 48, 24), (112, 92, 40)][rng.integers(0, 4)]
                ca, sa = math.cos(a), math.sin(a); shape = [(-1, 0), (-.5, .38), (.2, .42), (1, 0), (.2, -.42), (-.5, -.38)]
                d.polygon([(x + (u * ca - v * sa) * L, y + (u * sa + v * ca) * L) for u, v in shape], fill=col + (255,)); d.line([x - ca * L * 1.3, y - sa * L * 1.3, x + ca * L, y + sa * L], fill=(58, 34, 18, 255), width=2)
        a = np.asarray(im).astype(np.float32).copy(); a[..., :3] *= (.5 + .6 * noise(c, c, 60))[..., None]; sheet.paste(Image.fromarray(np.clip(a, 0, 255).astype(np.uint8)), ((i % 4) * c, (i // 4) * c))
    a = np.asarray(sheet).copy(); hole = a[..., 3] == 0; a[hole, :3] = (70, 62, 50); Image.fromarray(a).save(OUT + "City_Litter.png")


def soft():
    s = 256; y, x = np.mgrid[0:s, 0:s] / (s / 2) - 1; r = np.hypot(x, y)
    a = np.clip(1 - r, 0, 1) ** 1.4 * np.clip(noise(s, s, 70, 5) * 1.7 - .35, 0, 1); Image.fromarray(np.dstack([np.full((s, s, 3), 255.), a * 255]).astype(np.uint8)).save(OUT + "City_Mist.png")
    w = 32; y, x = np.mgrid[0:s, 0:w]; a = np.clip(1 - np.abs(x / (w / 2) - 1), 0, 1) ** 2 * np.sin(np.pi * y / s) ** 1.5
    Image.fromarray(np.dstack([np.full((s, w, 3), 255.), a * 255]).astype(np.uint8)).save(OUT + "City_RainStreak.png")


os.makedirs(OUT, exist_ok=True)
Y, K, W, RED, G = (214, 160, 28), (18, 17, 16), (206, 202, 190), (150, 28, 20), (28, 74, 52)
sign("Sign_Quarantine", Y, K, [("QUARANTINE ZONE", "impact.ttf", 3), ("NO ENTRY  -  LETHAL FORCE AUTHORIZED", "ariblk.ttf", 1)], stripe=K)
sign("Sign_Evac", G, W, [("EVACUATION", "impact.ttf", 3), ("POINT  E-04", "impact.ttf", 2)], arrow=1)
sign("Sign_EvacL", G, W, [("EVACUATION", "impact.ttf", 3), ("POINT  E-04", "impact.ttf", 2)], arrow=-1)
sign("Sign_Grid", RED, W, [("SECTOR 04 GRID", "impact.ttf", 3), ("PROTECT THE GENERATOR AT ALL COST", "ariblk.ttf", 1)])
sign("Sign_Curfew", W, RED, [("CURFEW 18:00", "impact.ttf", 3), ("POWER RATIONING IN EFFECT", "ariblk.ttf", 1), ("STAY INSIDE. STAY QUIET.", "ariblk.ttf", 1)])
sign("Sign_Voltage", Y, K, [("DANGER", "impact.ttf", 3), ("HIGH VOLTAGE", "impact.ttf", 2)], size=(512, 512))
graffiti("Graffiti_Grid", "HOLD THE\nGRID", (206, 92, 22))
graffiti("Graffiti_Dark", "THEY COME\nIN THE DARK", (170, 22, 18))
graffiti("Graffiti_Lights", "KEEP THE\nLIGHTS ON", (200, 198, 186))
graffiti("Graffiti_Help", "NO HELP\nCOMING", (186, 30, 24))
graffiti("Graffiti_X", "X  X  X", (200, 196, 180), px=300)
stains(); litter(); soft()


def grime(n=1024):
    """Tileable dirt: mid grey albedo detail (URP multiplies it x2) and the matching detail normal."""
    f = np.fft.fftfreq(n)[:, None] ** 2 + np.fft.fftfreq(n)[None] ** 2; f[0, 0] = 1
    def field(slope, seed, stretch=1):
        r = np.random.default_rng(seed); g = f if stretch == 1 else np.fft.fftfreq(n)[:, None] ** 2 * stretch + np.fft.fftfreq(n)[None] ** 2
        g = g.copy(); g[0, 0] = 1
        z = np.fft.ifft2(np.fft.fft2(r.standard_normal((n, n))) * g ** (-slope / 2)).real
        z -= z.mean(); return z / z.std()
    cloud, grain, runs = field(1.7, 1), field(.75, 2), field(1.25, 3, 90)      # runs: streaks that follow the rain down the wall
    chips = np.clip(field(1.35, 4) - 1.35, 0, 1)
    v = .5 + .060 * cloud + .030 * grain + .055 * np.minimum(runs, .4) - .17 * chips
    warm = .014 * field(1.8, 5)
    rgb = np.stack([v + warm, v, v - warm * 1.2], -1)
    Image.fromarray((np.clip(rgb, .16, .74) * 255).astype(np.uint8)).save(OUT + "City_Grime.png")
    h = .55 * grain + .5 * cloud - 2.2 * chips
    dx, dy = np.roll(h, -1, 1) - np.roll(h, 1, 1), np.roll(h, -1, 0) - np.roll(h, 1, 0)
    k = .55; nz = 1 / np.sqrt((dx * k) ** 2 + (dy * k) ** 2 + 1)
    Image.fromarray(((np.stack([-dx * k * nz, dy * k * nz, nz], -1) * .5 + .5) * 255).astype(np.uint8)).save(OUT + "City_Grime_N.png")


grime()


def sky(w=4096, h=2048):
    """Storm sky for the panoramic skybox: low cloud lit by a burning city, smoke columns and a far skyline with failing power."""
    def tiled(seed, slope, sx, sy):
        r = np.random.default_rng(seed); g = (np.fft.fftfreq(h)[:, None] * h / sy) ** 2 + (np.fft.fftfreq(w)[None] * w / sx) ** 2; g[0, 0] = 1
        z = np.fft.ifft2(np.fft.fft2(r.standard_normal((h, w))) * np.maximum(g, .8) ** (-slope / 2)).real; return ((z - z.mean()) / z.std()).astype(np.float32)
    lat = (np.arange(h)[:, None] / h * np.pi)                       # 0 = zenith, pi/2 = horizon
    up = np.clip(1 - lat / (np.pi / 2), 0, 1).astype(np.float32)      # 1 = zenith
    lon = np.arange(w)[None] / w * 2 * np.pi
    cloud = tiled(11, 1.75, 1.6, 4.2) + .35 * tiled(12, 1.1, 3, 8)
    c = np.clip(.5 + .33 * cloud, 0, 1); c = c * c * (3 - 2 * c)
    base = np.stack([.020 + .020 * (1 - up) ** 3, .026 + .024 * (1 - up) ** 3, .042 + .036 * (1 - up) ** 3], -1) if up.shape[1] > 1 else np.repeat(np.stack([.020 + .020 * (1 - up) ** 3, .026 + .024 * (1 - up) ** 3, .042 + .036 * (1 - up) ** 3], -1), w, 1)
    img = base * (.45 + 1.25 * c[..., None])
    for a, amp, wid in ((.6, .10, .42), (2.5, .16, .34), (3.6, .06, .6), (5.2, .12, .30)):    # fires behind the horizon
        d = np.angle(np.exp(1j * (lon - a))); g = np.exp(-(d / wid) ** 2) * np.exp(-(up / .17) ** 1.25) * (.35 + .95 * c)
        img += amp * g[..., None] * np.array([1.0, .40, .13])
    smoke = tiled(21, 1.5, 9, 3)
    for a, wid in ((.62, .030), (2.42, .045), (2.75, .026), (5.25, .038)):
        lean = a + .55 * up ** 1.15; d = np.angle(np.exp(1j * (lon - lean))); sp = wid * (1 + 7 * up)
        m = np.exp(-(d / sp) ** 2) * np.clip(1 - up / .62, 0, 1) * np.clip(.75 + .4 * smoke, 0, 1)
        img = img * (1 - .82 * m[..., None]) + m[..., None] * np.array([.012, .012, .015])
    r = np.random.default_rng(5); px = h / 180                                                  # pixels per degree
    for layer, (lo, hi, tone) in enumerate(((2.2, 6.4, .030), (1.2, 4.2, .016))):
        x = 0
        while x < w:
            bw = int(r.uniform(1.0, 3.6) * px); bh = int(r.uniform(lo, hi) * (1.35 if r.random() < .14 else 1) * px); top = h // 2 - bh; x2 = min(w, x + bw)
            img[top:h // 2 + 6, x:x2] = img[top:h // 2 + 6, x:x2] * .18 + np.array([tone * .75, tone * .88, tone * 1.2])
            if r.random() < .42:
                for yy in range(top + 4, h // 2, 5):
                    for xx in range(x + 3, x2 - 3, 5):
                        if r.random() < .20: img[yy:yy + 2, xx:xx + 2] = np.array([.30, .20, .10]) * r.uniform(.4, 1.1)
            x = x2 + (int(r.uniform(0, 1.6) * px) if r.random() < .4 else 0)
    img[h // 2 + 6:] = np.array([.030, .036, .052])
    img = np.clip(img, 0, 1) ** (1 / 2.2) * 255 + r.uniform(-.8, .8, img.shape)
    Image.fromarray(np.clip(img, 0, 255).astype(np.uint8)).save(OUT + "City_Sky.png")


sky()
