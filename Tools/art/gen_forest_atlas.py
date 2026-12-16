"""Generates Assets/Resources/Forest/forest_atlas.png (2048x2048, original art, no third-party assets).
Layout (image coords): leaf cluster (0,0,1024,1024) | pine branch (1024,0,2048,1024)
pine impostor (0,1024,768,2048) | broadleaf impostor (768,1024,1536,2048) | bark (1536,1024,2048,2048)."""
import math, random
from pathlib import Path
import numpy as np
from PIL import Image, ImageDraw, ImageFilter

random.seed(7); np.random.seed(7)
OUT = Path(__file__).resolve().parents[2] / "Assets/Resources/Forest/forest_atlas.png"
S = 2  # supersampling

def shade(base, k):
    return tuple(max(0, min(255, int(c * k))) for c in base) + (255,)

def leaf(d, x, y, ang, ln, wd, col):
    ca, sa = math.cos(ang), math.sin(ang)
    pts = []
    for t, w in ((0, 0), (.25, .8), (.5, 1), (.75, .7), (1, 0), (.75, -.7), (.5, -1), (.25, -.8)):
        lx, ly = t * ln, w * wd * .5
        pts.append((x + lx * ca - ly * sa, y + lx * sa + ly * ca))
    d.polygon(pts, fill=col)
    d.line([(x, y), (x + ln * .9 * ca, y + ln * .9 * sa)], fill=shade(col[:3], 1.25), width=S)

def leaf_cluster():
    n = 1024 * S
    im = Image.new("RGBA", (n, n), (0, 0, 0, 0)); d = ImageDraw.Draw(im)
    c = n / 2
    for _ in range(26):  # twigs
        a = random.uniform(0, math.tau); r = random.uniform(.2, .42) * n
        d.line([(c, c), (c + math.cos(a) * r, c + math.sin(a) * r)], fill=(74, 55, 34, 255), width=6 * S)
    bases = [(52, 96, 34), (68, 118, 40), (86, 134, 46), (44, 82, 34)]
    count = 1300
    for i in range(count):
        a = random.uniform(0, math.tau); r = math.sqrt(random.random()) * .43 * n
        x, y = c + math.cos(a) * r, c + math.sin(a) * r
        k = .62 + .55 * (i / count) + random.uniform(-.08, .08)
        leaf(d, x, y, a + random.uniform(-1.1, 1.1), random.uniform(38, 62) * S,
             random.uniform(20, 30) * S, shade(random.choice(bases), k))
    return im.resize((1024, 1024), Image.LANCZOS)

def pine_branch():
    """Branch seen from above: stem at the left edge, tip at the right."""
    n = 1024 * S
    im = Image.new("RGBA", (n, n), (0, 0, 0, 0)); d = ImageDraw.Draw(im)
    mid = n / 2
    bases = [(30, 72, 42), (42, 90, 48), (56, 104, 52), (24, 60, 38)]
    def needles(x0, y0, x1, y1, ln, layer):
        length = math.hypot(x1 - x0, y1 - y0); ang = math.atan2(y1 - y0, x1 - x0)
        for i in range(int(length / (2.6 * S))):
            t = i / max(1, length / (2.6 * S))
            x, y = x0 + (x1 - x0) * t, y0 + (y1 - y0) * t
            for side in (-1, 1):
                a = ang + side * random.uniform(.55, 1.05)
                l = ln * random.uniform(.7, 1.15) * (1 - .4 * t)
                col = shade(random.choice(bases), layer + .35 * t + random.uniform(-.1, .1))
                d.line([(x, y), (x + math.cos(a) * l, y + math.sin(a) * l)], fill=col, width=5 * S)
    d.line([(0, mid), (n * .93, mid)], fill=(70, 50, 32, 255), width=14 * S)
    for i in range(15):
        t = .04 + i * .06
        x = t * n * .95
        reach = (1 - t) * .44 * n + .07 * n
        for side in (-1, 1):
            ex = x + reach * .55 + random.uniform(-20, 20) * S
            ey = mid + side * reach * random.uniform(.8, 1.0)
            d.line([(x, mid), (ex, ey)], fill=(70, 50, 32, 255), width=6 * S)
            needles(x, mid, ex, ey, 70 * S, .7)
    needles(0, mid, n * .97, mid, 80 * S, .95)
    return im.resize((1024, 1024), Image.LANCZOS)

def bark(w=512, h=1024):
    base = np.zeros((h, w, 3), float) + (92, 70, 50)
    for _ in range(700):
        x = random.randrange(w); y = random.randrange(h)
        ln = random.randint(30, 190); wd = random.randint(2, 9)
        k = random.choice((.55, .7, 1.25, 1.4))
        ys = np.arange(y, y + ln) % h
        xs = (x + (np.sin(np.linspace(0, 3, ln)) * 4).astype(int))
        for dx in range(wd):
            base[ys, (xs + dx) % w] = np.array((92, 70, 50)) * k
    base += np.random.normal(0, 9, (h, w, 1))
    return Image.fromarray(np.clip(base, 0, 255).astype(np.uint8)).filter(ImageFilter.GaussianBlur(.7)).convert("RGBA")

def paste_rot(canvas, spr, cx, cy, w, h, ang, k):
    s = spr.resize((max(1, int(w)), max(1, int(h))), Image.LANCZOS)
    a = np.array(s).astype(float); a[..., :3] *= k
    s = Image.fromarray(np.clip(a, 0, 255).astype(np.uint8)).rotate(ang, expand=True, resample=Image.BICUBIC)
    canvas.alpha_composite(s, (int(cx - s.width / 2), int(cy - s.height / 2)))

def pine_impostor(branch, trunk):
    W, H = 768, 1024
    im = Image.new("RGBA", (W + 600, H + 600), (0, 0, 0, 0)); o = 300
    t = trunk.resize((44, int(H * .9)))
    im.alpha_composite(t, (o + W // 2 - 22, o + H - t.height))
    tiers = 9
    for i in range(tiers):
        f = i / (tiers - 1)
        y = o + H * (.80 - .70 * f); ln = W * .50 * (1 - .78 * f) + 20
        k = .72 + .4 * f
        for side in (-1, 1):
            ang = -22 if side > 0 else 202
            a = math.radians(ang)
            paste_rot(im, branch, o + W / 2 + math.cos(a) * ln * .46, y - math.sin(a) * ln * .46, ln, ln * .75, ang, k + random.uniform(-.07, .07))
        paste_rot(im, branch, o + W / 2, y + ln * .12, ln * .8, ln * .55, 270, k * .9)
    paste_rot(im, branch, o + W / 2, o + H * .10, H * .17, H * .11, 90, 1.1)
    return im.crop((o, o, o + W, o + H))

def broad_impostor(cluster, trunk):
    W, H = 768, 1024
    im = Image.new("RGBA", (W + 600, H + 600), (0, 0, 0, 0)); o = 300
    t = trunk.resize((58, int(H * .62)))
    im.alpha_composite(t, (o + W // 2 - 29, o + H - t.height))
    pts = []
    for _ in range(46):
        a = random.uniform(0, math.tau); r = math.sqrt(random.random())
        pts.append((math.cos(a) * r * W * .33, math.sin(a) * r * H * .24))
    pts.sort(key=lambda p: -p[1])
    for px, py in pts:
        k = .95 - py / (H * .24) * .25 + random.uniform(-.07, .07)
        paste_rot(im, cluster, o + W / 2 + px, o + H * .34 + py, 290, 290, random.uniform(0, 360), k)
    return im.crop((o, o, o + W, o + H))

def bleed(img):
    """Fill transparent texels with nearby colour so mipmaps do not get dark halos."""
    a = np.array(img).astype(float)
    alpha = a[..., 3:] / 255.0
    col = a[..., :3] * alpha
    fill = np.zeros_like(a[..., :3]); done = np.zeros(alpha.shape, bool)
    for r in (2, 6, 16, 48, 140):
        blur = lambda x: np.array(Image.fromarray(np.clip(x, 0, 255).astype(np.uint8)).filter(ImageFilter.BoxBlur(r))).astype(float)
        wa = blur(alpha[..., 0] * 255)[..., None] / 255.0
        ok = (wa > .02) & ~done
        c = np.dstack([blur(col[..., i]) for i in range(3)]) / np.maximum(wa, .02)
        fill = np.where(ok, c, fill); done |= ok
    fill = np.where(done, fill, (50, 80, 35))
    rgb = np.where(a[..., 3:] > 200, a[..., :3], fill)
    return Image.fromarray(np.dstack([np.clip(rgb, 0, 255), a[..., 3]]).astype(np.uint8), "RGBA")

cl, br, bk = leaf_cluster(), pine_branch(), bark()
atlas = Image.new("RGBA", (2048, 2048), (0, 0, 0, 0))
atlas.paste(cl, (0, 0)); atlas.paste(br, (1024, 0))
atlas.paste(pine_impostor(br, bk), (0, 1024)); atlas.paste(broad_impostor(cl, bk), (768, 1024))
atlas.paste(bk, (1536, 1024))
OUT.parent.mkdir(parents=True, exist_ok=True)
bleed(atlas).save(OUT, optimize=True)
print(OUT, OUT.stat().st_size)
