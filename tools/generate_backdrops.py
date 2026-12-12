# -*- coding: utf-8 -*-
"""按《软件换肤设计规范 v2.0》第四章 7 层构图语法生成 15 款皮肤插画背景。

铁律：Pillow 绘制必须用 RGB 底图 + Draw(mode="RGBA")，
否则半透明色被替换为实色、背景被盖死。
输出：src/App/Resources/Backdrops/<skin-id>.jpg (1600x1000)
"""

import json
import math
import random
from pathlib import Path

from PIL import Image, ImageDraw, ImageFilter

ROOT = Path(__file__).resolve().parents[1]
SKINS_FILE = ROOT / "src/App/Resources/Skins/skin-themes.json"
OUT_DIR = ROOT / "src/App/Resources/Backdrops"

W, H = 1600, 1000
CENTER = (W * 0.72, H * 0.5)  # 母题漩涡中心对齐右侧露出带 (x≈0.72 视口)
RING_R = W * 0.19

# 每款皮肤的场景配方：点景类型 / 漩涡形态 / 散点密度
RECIPES = {
    "bamboo":    ("bamboo",  "clusters",  "leaf",   28),
    "deepspace": ("stars",   "spiral",    "star",   34),
    "graphite":  ("contour", "spiral",    "dot",    18),
    "dawn":      ("cloud",   "clusters",  "petal",  22),
    "azure":     ("wave",    "clusters",  "fish",   26),
    "twilight":  ("nebula",  "spiral",    "star",   30),
    "inkjade":   ("ink",     "clusters",  "dot",    16),
    "amber":     ("amber",   "spiral",    "drop",   24),
    "cinnabar":  ("seal",    "spiral",    "seal",   20),
    "frost":     ("frost",   "spiral",    "crystal",20),
    "neon":      ("circuit", "spiral",    "node",   32),
    "dragon":    ("dragon",  "clusters",  "scale",  28),
    "cloud":     ("ruyun",   "clusters",  "cloud",  24),
    "meander":   ("meander", "spiral",    "square", 30),
    "drift":     ("drift",   "clusters",  "cloud",  30),
}


def hexrgb(s):
    s = s.strip("#")
    return tuple(int(s[i:i+2], 16) for i in (0, 2, 4))


def mix(a, b, t):
    return tuple(int(a[i] + (b[i] - a[i]) * t) for i in range(3))


def rgba(color, alpha):
    return (*color, int(alpha))


def gradient_base(base, canvas_hex, fg_hex, is_dark):
    """① 基底：多段渐变（3 停靠点，垂直+斜向混合）。"""
    c0 = hexrgb(canvas_hex)
    c1 = mix(c0, hexrgb(fg_hex), 0.16 if is_dark else 0.10)
    c2 = mix(c0, (0, 0, 0) if is_dark else (255, 255, 255), 0.12)
    draw = ImageDraw.Draw(base)
    for y in range(H):
        t = y / H
        if t < 0.55:
            c = mix(c0, c1, t / 0.55)
        else:
            c = mix(c1, c2, (t - 0.55) / 0.45)
        draw.line([(0, y), (W, y)], fill=c + (255,))


def radial_glow(base, accent, is_dark):
    """② 柔光晕：2 个，半径 0.30~0.44 画布宽。"""
    glow = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    gd = ImageDraw.Draw(glow)
    ac = hexrgb(accent)
    for cx, cy, radius, strength in [
        (CENTER[0], CENTER[1], W * 0.42, 0.22 if is_dark else 0.16),
        (W * 0.18, H * 0.22, W * 0.32, 0.14 if is_dark else 0.10),
    ]:
        steps = 26
        for i in range(steps, 0, -1):
            t = i / steps
            r = radius * t
            a = int(255 * strength * (1 - t) ** 1.6)
            gd.ellipse([cx-r, cy-r, cx+r, cy+r], fill=rgba(ac, a))
    glow = glow.filter(ImageFilter.GaussianBlur(28))
    base.alpha_composite(glow)


def swirl_ring(base, accent, form, is_dark):
    """③ 母题漩涡：连续螺线 / 多群散布，簇路径 sin(2θ)+sin(3θ) 调制，
    簇内元素共用全局环流切线方向（方位角 + π/2）。"""
    layer = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    ld = ImageDraw.Draw(layer)
    ac = hexrgb(accent)
    cx, cy = CENTER
    rng = random.Random(20261111)
    # 浅色皮肤需用深色笔画并提高不透明度，否则漩涡淹没在浅底里
    sw_a = 96 if is_dark else 118

    if form == "spiral":
        # 连续阿基米德螺线，密度低频调制
        for arm in range(3):
            pts = []
            for i in range(240):
                t = i / 239
                theta = t * math.pi * 5 + arm * math.pi * 2 / 3
                noise = 1 + 0.12 * math.sin(3 * theta + arm)
                r = RING_R * (0.22 + 0.78 * t) * noise
                x = cx + r * math.cos(theta)
                y = cy + r * math.sin(theta) * 0.72
                pts.append((x, y))
            ld.line(pts, fill=rgba(ac, sw_a), width=3)
    else:
        # 多群散布：3 簇，每簇不规则闭合路径 + 同向环流短线
        for cluster in range(3):
            phase = cluster * math.pi * 2 / 3
            ccz = cx + RING_R * 0.55 * math.cos(phase)
            ccy = cy + RING_R * 0.40 * math.sin(phase)
            pts = []
            for i in range(90):
                theta = i / 90 * math.pi * 2
                mod = math.sin(2*theta + phase) * 0.28 + math.sin(3*theta) * 0.16
                r = RING_R * 0.42 * (1 + mod)
                pts.append((ccz + r * math.cos(theta), ccy + r * math.sin(theta) * 0.7))
            ld.line(pts + [pts[0]], fill=rgba(ac, sw_a), width=3)
            # 簇内切向短线：全局环流方向 = 相对漩涡中心的方位角 + π/2
            for k in range(16):
                px, py = pts[k * 5 % len(pts)]
                az = math.atan2(py - cy, px - cx) + math.pi / 2
                length = 12 + rng.random() * 18
                ld.line(
                    [(px, py), (px + math.cos(az)*length, py + math.sin(az)*length)],
                    fill=rgba(ac, sw_a + 20), width=3)

    base.alpha_composite(layer)


def scene(base, kind, accent, fg, is_dark):
    """④ 场景点景：提供空间尺度与叙事线索。"""
    layer = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    d = ImageDraw.Draw(layer)
    ac = hexrgb(accent)
    fc = hexrgb(fg)
    a = 96 if is_dark else 130
    rng = random.Random(88)

    if kind == "bamboo":
        for i in range(11):
            x = 60 + i * 150 + rng.randint(-30, 30)
            top = 120 + rng.randint(0, 260)
            d.line([(x, H), (x + rng.randint(-25, 25), top)], fill=rgba(ac, a+16), width=rng.randint(3, 8))
            for k in range(5):
                yy = top + k * 130
                ll = rng.randint(40, 100)
                d.line([(x, yy), (x + ll, yy - 18)], fill=rgba(fc, a), width=2)
                d.line([(x, yy), (x - ll*0.7, yy - 12)], fill=rgba(fc, a), width=2)
    elif kind == "stars":
        for _ in range(220):
            x, y = rng.randrange(W), rng.randrange(H)
            r = rng.choice([1, 1, 1, 2])
            d.ellipse([x-r, y-r, x+r, y+r], fill=rgba((255, 255, 255), rng.randint(40, 150)))
    elif kind == "contour":
        for i in range(14):
            off = i * 34
            pts = [(x, 760 - off + 60 * math.sin(x/130 + i*0.5)) for x in range(0, W, 12)]
            d.line(pts, fill=rgba(fc, a), width=1)
    elif kind in ("cloud", "drift", "ruyun", "dragon"):
        for i in range(9):
            x = rng.randrange(-100, W)
            y = rng.randrange(80, H-180)
            r = rng.randint(50, 130)
            d.arc([x, y, x+2*r, y+r], 180, 360, fill=rgba(ac, a+20), width=3)
            d.arc([x+r*0.4, y+r*0.6, x+2.4*r, y+1.5*r], 180, 360, fill=rgba(fc, a), width=2)
    elif kind == "wave":
        for i in range(10):
            pass
    elif kind == "circuit":
        for i in range(28):
            x = rng.randrange(W); y = rng.randrange(H)
            dx = rng.choice([-1, 1]) * rng.randint(40, 150)
            d.line([(x, y), (x+dx, y)], fill=rgba(ac, a+10), width=1)
            d.line([(x+dx, y), (x+dx, y+rng.randint(-60, 60))], fill=rgba(ac, a), width=1)
    elif kind == "meander":
        for i in range(16):
            x = rng.randrange(W); y = rng.randrange(H)
            s = rng.randint(18, 40)
            d.line([(x,y),(x+s,y),(x+s,y+s),(x+s*0.5,y+s),(x+s*0.5,y+s*0.4)], fill=rgba(ac, a), width=2)

    base.alpha_composite(layer)


def scatter(base, kind, accent, fg, is_dark, count):
    """⑤ 散点装饰：按装饰强度 8–36 个母题小元素。"""
    layer = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    d = ImageDraw.Draw(layer)
    ac = hexrgb(accent)
    rng = random.Random(2026)
    a = 130 if is_dark else 150
    for _ in range(count):
        x, y = rng.randrange(W), rng.randrange(H)
        s = rng.randint(4, 13)
        color = rgba(ac if rng.random() > 0.4 else hexrgb(fg), rng.randint(int(a*0.6), a))
        if kind in ("leaf", "petal"):
            d.ellipse([x, y, x+s*2, y+s], fill=color)
        elif kind in ("star", "node", "dot"):
            d.ellipse([x-s//2, y-s//2, x+s//2, y+s//2], fill=color)
        elif kind == "seal":
            d.rectangle([x, y, x+s, y+s], outline=color, width=2)
        elif kind == "crystal":
            d.polygon([(x, y-s), (x+s, y), (x, y+s), (x-s, y)], outline=color)
        elif kind == "fish":
            d.polygon([(x, y), (x+s*2, y-s//2), (x+s*2, y+s//2)], fill=color)
        else:
            d.ellipse([x, y, x+s, y+s], fill=color)
    base.alpha_composite(layer)


def grain_and_vignette(base, is_dark):
    """⑥ 颗粒肌理（极轻噪点） + ⑦ 暗角（四角压暗 0.15–0.28）。"""
    px = base.load()
    rng = random.Random(7)
    strength = 5
    for _ in range(W * H // 14):
        x, y = rng.randrange(W), rng.randrange(H)
        r, g, b, a = px[x, y]
        delta = rng.randint(-strength, strength)
        px[x, y] = (max(0, min(255, r+delta)), max(0, min(255, g+delta)),
                    max(0, min(255, b+delta)), a)

    vign = Image.new("L", (W, H), 0)
    vd = ImageDraw.Draw(vign)
    vd.ellipse([-W*0.24, -H*0.18, W*1.24, H*1.18], fill=255)
    vign = vign.filter(ImageFilter.GaussianBlur(160))
    dark = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    dp = dark.load()
    vp = vign.load()
    max_alpha = 62 if is_dark else 48
    for y in range(H):
        for x in range(W):
            dp[x, y] = (0, 0, 0, int((255 - vp[x, y]) / 255 * max_alpha))
    base.alpha_composite(dark)


def generate(skin_id, skin):
    scene_kind, swirl_form, scatter_kind, scatter_count = RECIPES[skin_id]
    tokens = skin["tokens"]
    is_dark = skin["isDark"]
    accent = tokens["accent"]["default"]
    bg_canvas = tokens["bg"]["canvas"]
    fg = tokens["fg"]["primary"]

    base = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    gradient_base(base, bg_canvas, fg, is_dark)   # ①  (base is RGBA Image)
    radial_glow(base, accent, is_dark)            # ②
    swirl_ring(base, accent, swirl_form, is_dark) # ③
    scene(base, scene_kind, accent, fg, is_dark)  # ④
    scatter(base, scatter_kind, accent, fg, is_dark, scatter_count)  # ⑤
    grain_and_vignette(base, is_dark)             # ⑥⑦

    OUT_DIR.mkdir(parents=True, exist_ok=True)
    # JPEG 不支持 alpha，先合成到实色底
    flat = Image.new("RGB", (W, H), hexrgb(bg_canvas))
    flat.paste(base, mask=base.split()[3])
    flat.save(OUT_DIR / f"{skin_id}.jpg", "JPEG", quality=82, optimize=True)
    print(f"generated {skin_id}.jpg")


def main():
    skins = json.loads(SKINS_FILE.read_text(encoding="utf-8"))
    for skin_id, skin in skins.items():
        generate(skin_id, skin)
    print(f"done: {len(skins)} backdrops -> {OUT_DIR}")


if __name__ == "__main__":
    main()
