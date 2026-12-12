"""生成程序图标（多尺寸 .ico）。

设计：深色圆角底 + 环状循环 + 白色指针。16px 下仍要读出「指针 + 环」两个形状，
因此小尺寸单独出一版紧凑母版（指针更小、环略粗），避免白色主体与环糊成一块。
"""
import math
import numpy as np
from PIL import Image, ImageDraw, ImageFilter

S = 2048            # 绘制分辨率
BASE = 1024         # 交付基准尺寸
OUT_ICO = "src/App/Resources/AppIcon.ico"
OUT_PNG = "preview-icon.png"

TEAL = (47, 224, 194)
BLUE = (75, 141, 248)


def lerp(c0, c1, t):
    return tuple(int(round(a + (b - a) * t)) for a, b in zip(c0, c1))


def vertical_gradient(size, top, bottom):
    """对角渐变：左上到右下，比纯竖向更有体积感。"""
    x = np.linspace(0, 1, size)[None, :]
    y = np.linspace(0, 1, size)[:, None]
    t = np.clip((x * 0.45 + y * 0.55), 0, 1)
    arr = np.zeros((size, size, 4), dtype=np.uint8)
    for i in range(3):
        arr[:, :, i] = (top[i] + (bottom[i] - top[i]) * t).astype(np.uint8)
    arr[:, :, 3] = 255
    return Image.fromarray(arr, "RGBA")


def squircle_mask(size, radius):
    mask = Image.new("L", (size, size), 0)
    ImageDraw.Draw(mask).rounded_rectangle(
        [0, 0, size - 1, size - 1], radius=radius, fill=255)
    return mask


def draw_accent_ring(size, width_ratio):
    """296° 环：arc 生成干净环形遮罩（线段拼接会留放射状接缝），再按极角上色。"""
    cx = cy = size / 2
    radius = size * 0.293
    width = int(size * width_ratio)
    # 缺口约 64°，正对指针尖端：指针像从环里穿出。
    start, end = -58, 236

    mask = Image.new("L", (size, size), 0)
    md = ImageDraw.Draw(mask)
    box = [cx - radius - width / 2, cy - radius - width / 2,
           cx + radius + width / 2, cy + radius + width / 2]
    md.arc(box, start=start, end=end, fill=255, width=width)

    for angle in (start, end):
        a = math.radians(angle)
        x, y = cx + radius * math.cos(a), cy + radius * math.sin(a)
        r = width / 2
        md.ellipse([x - r, y - r, x + r, y + r], fill=255)

    yy, xx = np.mgrid[0:size, 0:size]
    angle = np.degrees(np.arctan2(yy - cy, xx - cx))
    sweep = end - start
    delta = (angle - start) % 360

    # 端帽是圆形补丁，像素会略微越过弧的两端。直接取模会把「起点之前」的像素
    # 映射成接近 1 的颜色，形成蓝/青断裂；这两段需要夹到最近的一端。
    t = np.clip(delta / sweep, 0, 1)
    t = np.where(delta > 320, 0.0, t)
    t = np.where((delta > sweep) & (delta <= 320), 1.0, t)

    arr = np.zeros((size, size, 4), dtype=np.uint8)
    for i in range(3):
        arr[:, :, i] = (TEAL[i] + (BLUE[i] - TEAL[i]) * t).astype(np.uint8)
    arr[:, :, 3] = np.asarray(mask)

    ring = Image.fromarray(arr, "RGBA")
    glow = ring.filter(ImageFilter.GaussianBlur(size * 0.026))
    glow = glow.point(lambda v: int(v * 0.5))
    return glow, ring


def cursor_polygon(size, tip, scale):
    pts = [(0, 0), (0, 360), (95, 270), (150, 392), (205, 368), (152, 248), (250, 248)]
    tx, ty = tip
    return [(tx + x * scale, ty + y * scale) for x, y in pts]


def perpendicular_gradient(size, poly, top, bottom):
    ys = [p[1] for p in poly]
    y0, y1 = min(ys), max(ys)
    img = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    px = img.load()
    for y in range(int(y0), int(y1) + 1):
        t = (y - y0) / max(1.0, (y1 - y0))
        c = lerp(top, bottom, t)
        for x in range(size):
            px[x, y] = c + (255,)
    return img


def render(size=S, compact=False):
    base = vertical_gradient(size, (26, 36, 49), (9, 14, 19))

    # 左上柔光，让纯色块有玻璃感
    yy, xx = np.mgrid[0:size, 0:size]
    dist = np.sqrt((xx - size * 0.22) ** 2 + (yy - size * 0.16) ** 2) / (size * 0.75)
    lift = np.clip(1 - dist, 0, 1) ** 2 * 0.16
    arr = np.asarray(base).astype(np.float32)
    for i in range(3):
        arr[:, :, i] = np.clip(arr[:, :, i] + lift * 255, 0, 255)
    base = Image.fromarray(arr.astype(np.uint8), "RGBA")

    # 底部内阴影，避免像一张扁平色卡
    shade = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    ImageDraw.Draw(shade).ellipse(
        [-size * 0.2, size * 0.62, size * 1.2, size * 1.45], fill=(0, 0, 0, 90))
    shade = shade.filter(ImageFilter.GaussianBlur(size * 0.06))
    base = Image.alpha_composite(base, shade)

    glow, ring = draw_accent_ring(size, 0.098 if compact else 0.082)
    base = Image.alpha_composite(base, glow)
    base = Image.alpha_composite(base, ring)

    # 紧凑版：指针缩小并略微内移，与环之间留暗缝
    tip = (size * (0.408 if compact else 0.392), size * (0.318 if compact else 0.308))
    scale = size / BASE * (0.82 if compact else 1.02)
    poly = cursor_polygon(size, tip, scale)

    shadow = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    ImageDraw.Draw(shadow).polygon(
        [(x + size * 0.012, y + size * 0.020) for x, y in poly], fill=(0, 0, 0, 130))
    shadow = shadow.filter(ImageFilter.GaussianBlur(size * 0.020))
    base = Image.alpha_composite(base, shadow)

    body = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    ImageDraw.Draw(body).polygon(poly, fill=(255, 255, 255, 255))
    grad = perpendicular_gradient(size, poly, (255, 255, 255), (206, 219, 236))
    body = Image.composite(grad, Image.new("RGBA", (size, size), (0, 0, 0, 0)), body.split()[3])
    base = Image.alpha_composite(base, body)

    border = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    ImageDraw.Draw(border).rounded_rectangle(
        [size * 0.012, size * 0.012, size - size * 0.012, size - size * 0.012],
        radius=size * 0.225, outline=(255, 255, 255, 34), width=int(size * 0.004))
    base = Image.alpha_composite(base, border)

    out = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    out.paste(base, (0, 0), squircle_mask(size, int(size * 0.225)))
    return out


def main():
    big = render(S).resize((BASE, BASE), Image.LANCZOS)
    big.save(OUT_PNG)

    small = render(S, compact=True).resize((BASE, BASE), Image.LANCZOS)
    small.save("preview-icon-small.png")

    sizes = [256, 128, 96, 64, 48, 40, 32, 24, 20, 16]
    frames = [(small if s <= 24 else big).resize((s, s), Image.LANCZOS) for s in sizes]
    frames[0].save(OUT_ICO, format="ICO", sizes=[(s, s) for s in sizes], append_images=frames[1:])
    print("ico:", OUT_ICO, "frames:", sizes)


if __name__ == "__main__":
    main()
