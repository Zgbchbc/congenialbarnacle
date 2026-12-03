#!/usr/bin/env python3
"""
Генератор процедурных PBR-текстур дорожных поверхностей для «Последнего рубежа» (Unity).
Агент по производству текстур №1 (дороги).

Палитры и правила — из спек проекта:
  - textures-materials-rebuild.md §3.1 (асфальт/разметка, палитра game-design-v2:
    светлая дневная база, пол яркости #565656 — v2-тёмная #333537 ОТМЕНЕНА дизайнером)
  - texture-spec-v2-realism.md §6 (структура слоёв асфальта и разметки)
Все текстуры бесшовные (torus-обёртка шума и всех рисуемых элементов).
Выход: Assets/Art/Textures/Roads/<Name>_Albedo.png / _Normal.png / _Roughness.png
"""
import math
import os

import numpy as np
from PIL import Image, ImageDraw, ImageFilter

OUT_DIR = os.path.join(os.path.dirname(os.path.abspath(__file__)),
                       "..", "Assets", "Art", "Textures", "Roads")
OUT_DIR = os.path.normpath(OUT_DIR)

# ---------------------------------------------------------------- helpers

def hex2rgb(h):
    h = h.lstrip('#')
    return np.array([int(h[i:i + 2], 16) for i in (0, 2, 4)], dtype=np.float32)


def torus_value_noise(size, cells, rng):
    """Бесшовный value-noise: билинейная интерполяция по тору."""
    grid = rng.random((cells, cells)).astype(np.float32)
    ys, xs = np.mgrid[0:size, 0:size].astype(np.float32)
    gx = xs / size * cells
    gy = ys / size * cells
    x0 = np.floor(gx).astype(np.int32) % cells
    y0 = np.floor(gy).astype(np.int32) % cells
    x1 = (x0 + 1) % cells
    y1 = (y0 + 1) % cells
    fx = gx - np.floor(gx)
    fy = gy - np.floor(gy)
    fx = fx * fx * (3 - 2 * fx)
    fy = fy * fy * (3 - 2 * fy)
    v = (grid[y0, x0] * (1 - fx) * (1 - fy) + grid[y0, x1] * fx * (1 - fy) +
         grid[y1, x0] * (1 - fx) * fy + grid[y1, x1] * fx * fy)
    return v


def fbm(size, rng, octaves=((4, 0.40), (8, 0.25), (16, 0.17), (32, 0.11), (64, 0.07))):
    out = np.zeros((size, size), dtype=np.float32)
    for cells, amp in octaves:
        out += torus_value_noise(size, cells, rng) * amp
    return out / out.max()


def soft_blobs(size, rng, count, rmin, rmax):
    """Мягкие пятна (влажность/пыль) — бесшовно, через свёртку на торе."""
    layer = np.zeros((size, size), dtype=np.float32)
    ys, xs = np.mgrid[0:size, 0:size].astype(np.float32)
    for _ in range(count):
        cx, cy = rng.random(2) * size
        r = rng.uniform(rmin, rmax)
        dx = np.minimum(np.abs(xs - cx), size - np.abs(xs - cx))
        dy = np.minimum(np.abs(ys - cy), size - np.abs(ys - cy))
        d2 = dx * dx + dy * dy
        layer += np.exp(-d2 / (2 * (r * 0.55) ** 2)) * rng.uniform(0.5, 1.0)
    return np.clip(layer, 0, 1)


def wrapped_draw(size, draw_fn):
    """Вызывает draw_fn(draw, ox, oy) для 9 сдвигов — элементы у краёв бесшовны."""
    img = Image.new('RGBA', (size, size), (0, 0, 0, 0))
    d = ImageDraw.Draw(img)
    for ox in (-size, 0, size):
        for oy in (-size, 0, size):
            draw_fn(d, ox, oy)
    return np.asarray(img).astype(np.float32) / 255.0


def draw_crack(d, ox, oy, rng, size, width, color, steps=38):
    """Ломаная трещина-«молния» со случайным блужданием и ветвлениями."""
    x, y = rng.random(2) * size
    ang = rng.uniform(0, 2 * math.pi)
    pts = [(x + ox, y + oy)]
    for _ in range(steps):
        ang += rng.uniform(-0.42, 0.42)
        step = rng.uniform(size * 0.008, size * 0.018)
        x += math.cos(ang) * step
        y += math.sin(ang) * step
        pts.append((x + ox, y + oy))
        if rng.random() < 0.06:  # ветвление
            bx, by, bang = x, y, ang + rng.choice([-1, 1]) * rng.uniform(0.5, 1.1)
            bpts = [(bx + ox, by + oy)]
            for _ in range(rng.integers(6, 18)):
                bang += rng.uniform(-0.5, 0.5)
                bx += math.cos(bang) * step * 0.8
                by += math.sin(bang) * step * 0.8
                bpts.append((bx + ox, by + oy))
            d.line(bpts, fill=color, width=max(1, width - 1))
    d.line(pts, fill=color, width=width)


def blob_points(cx, cy, r, rng, n=7, flat=1.0):
    """Точки пятна по окружности в угловом порядке — комок, а не «звезда»."""
    angs = np.sort(rng.uniform(0, 2 * math.pi, n))
    return [(cx + math.cos(a) * r * rng.uniform(0.55, 1.1),
             cy + math.sin(a) * r * flat * rng.uniform(0.55, 1.1)) for a in angs]


def height_to_normal(height, strength=2.0):
    gx = (np.roll(height, -1, axis=1) - np.roll(height, 1, axis=1))
    gy = (np.roll(height, -1, axis=0) - np.roll(height, 1, axis=0))
    # сглаживание градиента (3x3) против ступенек
    gx = (gx + np.roll(gx, 1, 0) + np.roll(gx, -1, 0) + np.roll(gx, 1, 1) + np.roll(gx, -1, 1)) / 5
    gy = (gy + np.roll(gy, 1, 0) + np.roll(gy, -1, 0) + np.roll(gy, 1, 1) + np.roll(gy, -1, 1)) / 5
    n = np.dstack([-gx * strength, gy * strength, np.ones_like(height)])
    n /= np.linalg.norm(n, axis=2, keepdims=True)
    return ((n * 0.5 + 0.5) * 255).astype(np.uint8)


def save_set(name, albedo, height, rough, normal_strength=2.0):
    os.makedirs(OUT_DIR, exist_ok=True)
    Image.fromarray(np.clip(albedo, 0, 255).astype(np.uint8)).save(
        os.path.join(OUT_DIR, f"{name}_Albedo.png"))
    Image.fromarray(height_to_normal(height, normal_strength)).save(
        os.path.join(OUT_DIR, f"{name}_Normal.png"))
    Image.fromarray(np.clip(rough, 0, 255).astype(np.uint8), mode='L').save(
        os.path.join(OUT_DIR, f"{name}_Roughness.png"))
    print(f"  {name}: albedo/normal/roughness OK")


def blend(base, layer_rgba, mask_scale=1.0):
    a = layer_rgba[..., 3:4] * mask_scale
    return base * (1 - a) + layer_rgba[..., :3] * 255.0 * a

# ---------------------------------------------------------------- asphalt

def make_asphalt(size=2048, seed=101):
    print("Asphalt", size)
    rng = np.random.default_rng(seed)
    base_col = hex2rgb('#6E7073')
    alb = np.ones((size, size, 3), np.float32) * base_col
    height = np.full((size, size), 0.5, np.float32)
    rough = np.full((size, size), 228.0, np.float32)

    # крупномасштабная пятнистость битума + мелкое зерно
    alb *= (0.92 + fbm(size, rng) * 0.16)[..., None]
    fine = torus_value_noise(size, 256, rng)
    alb *= (0.96 + fine * 0.08)[..., None]
    height += (fine - 0.5) * 0.05

    # влажные пятна 20-30% (#565A5E) — темнее и глаже (глянец в roughness)
    wet = soft_blobs(size, rng, 26, size * 0.05, size * 0.16)
    wetm = np.clip(wet * 1.4 - 0.25, 0, 1)
    alb = alb * (1 - wetm[..., None] * 0.55) + hex2rgb('#565A5E') * (wetm[..., None] * 0.55)
    rough = rough * (1 - wetm * 0.55) + 95 * wetm

    # ремонтные патчи: прямоугольники #82848A с тёмной битумной кромкой #565A5E
    def patches(d, ox, oy):
        shades = [(128, 130, 136), (122, 124, 130), (134, 136, 142), (126, 128, 133)]
        for k, (px, py, pw, ph) in enumerate(PATCHES):
            d.rectangle([px + ox, py + oy, px + pw + ox, py + ph + oy],
                        fill=(86, 90, 94, 255))
            d.rectangle([px + 10 + ox, py + 10 + oy, px + pw - 10 + ox, py + ph - 10 + oy],
                        fill=shades[k % len(shades)] + (255,))
    PATCHES = []
    for _ in range(4):
        PATCHES.append((rng.uniform(0, size), rng.uniform(0, size),
                        rng.uniform(size * 0.14, size * 0.3), rng.uniform(size * 0.1, size * 0.22)))
    layer = wrapped_draw(size, patches)
    alb = blend(alb, layer)
    height += layer[..., 3] * 0.10
    rough = rough * (1 - layer[..., 3] * 0.3) + 205 * layer[..., 3] * 0.3

    # масляные пятна #4E5052 с тонкой радужной кромкой, глянец
    oil = soft_blobs(size, rng, 5, size * 0.02, size * 0.055)
    oilm = np.clip(oil * 1.6 - 0.5, 0, 1)
    alb = alb * (1 - oilm[..., None] * 0.6) + hex2rgb('#4E5052') * (oilm[..., None] * 0.6)
    rim = np.clip(oil * 1.6 - 0.42, 0, 1) - oilm
    rainbow = np.stack([np.full_like(rim, 0.36), np.full_like(rim, 0.38), np.full_like(rim, 0.48)], -1)
    alb = alb * (1 - rim[..., None] * 0.25) + rainbow * 255 * (rim[..., None] * 0.25)
    rough = rough * (1 - oilm * 0.6) + 70 * oilm

    # трещины #4A4C4E с влажным ореолом (сначала ореол — шире и мягче)
    def halo(d, ox, oy):
        r2 = np.random.default_rng(seed + 7)
        for _ in range(5):
            draw_crack(d, ox, oy, r2, size, max(6, size // 170), (86, 90, 94, 60))
    alb = blend(alb, wrapped_draw(size, halo), 1.0)

    def cracks(d, ox, oy):
        r2 = np.random.default_rng(seed + 7)
        for _ in range(5):
            draw_crack(d, ox, oy, r2, size, max(2, size // 512), (74, 76, 78, 255))
    clayer = wrapped_draw(size, cracks)
    alb = blend(alb, clayer)
    height -= clayer[..., 3] * 0.55

    # каменный заполнитель — главный слой реализма: тысячи зёрен 1-4 px
    grains = rng.integers(0, 34000)
    gx = rng.integers(0, size, 34000)
    gy = rng.integers(0, size, 34000)
    palette = np.array([hex2rgb(c) for c in ('#7A7C7E', '#5E6063', '#83858A', '#4A4C4E', '#8F9094')])
    cols = palette[rng.integers(0, len(palette), 34000)]
    gs = rng.integers(1, 4, 34000)
    for i in range(34000):
        s = int(gs[i])
        alb[gy[i]:gy[i] + s, gx[i]:gx[i] + s] = cols[i] * rng.uniform(0.9, 1.1)
        height[gy[i], gx[i]] += 0.05
    # пыль дорожная — тёплые светлые вкрапления
    dust = soft_blobs(size, rng, 14, size * 0.03, size * 0.1)
    alb = alb * (1 - dust[..., None] * 0.18) + hex2rgb('#8A8474') * (dust[..., None] * 0.18)
    rough = np.clip(rough + (fbm(size, rng, ((8, .5), (32, .5))) - 0.5) * 22, 40, 255)
    save_set('Asphalt', alb, height, rough, normal_strength=1.6)

# ---------------------------------------------------------------- sidewalk

def make_sidewalk(size=2048, seed=202):
    print("SidewalkTiles", size)
    rng = np.random.default_rng(seed)
    alb = np.ones((size, size, 3), np.float32) * hex2rgb('#87898B')
    height = np.full((size, size), 0.55, np.float32)
    rough = np.full((size, size), 236.0, np.float32)
    half = size // 2

    # потонная вариация плит 2x2 и мелкий бетонный шум
    for i in range(2):
        for j in range(2):
            tint = rng.uniform(0.94, 1.05)
            alb[i * half:(i + 1) * half, j * half:(j + 1) * half] *= tint
    alb *= (0.94 + fbm(size, rng) * 0.12)[..., None]
    fine = torus_value_noise(size, 320, rng)
    alb *= (0.97 + fine * 0.06)[..., None]
    height += (fine - 0.5) * 0.03

    # мелкий заполнитель бетона
    n = 26000
    gx = rng.integers(0, size, n); gy = rng.integers(0, size, n)
    palette = np.array([hex2rgb(c) for c in ('#7A7C7E', '#9A9C9E', '#6A6C6E', '#83858A')])
    cols = palette[rng.integers(0, len(palette), n)]
    for i in range(n):
        alb[gy[i], gx[i]] = cols[i] * rng.uniform(0.9, 1.1)

    # швы между плитами: тёмные, recessed, грязь и намёк мха в глубине
    seam = np.zeros((size, size), np.float32)
    sw = size // 170
    for pos in (0, half):
        seam[max(0, pos - sw):pos + sw, :] = 1
        seam[:, max(0, pos - sw):pos + sw] = 1
        seam[size - sw:, :] = 1
        seam[:, size - sw:] = 1
    alb = alb * (1 - seam[..., None] * 0.62) + hex2rgb('#55575A') * (seam[..., None] * 0.62)
    dirt = soft_blobs(size, rng, 30, size * 0.02, size * 0.07) * seam
    alb = alb * (1 - dirt[..., None] * 0.4) + hex2rgb('#6E675C') * (dirt[..., None] * 0.4)
    moss = np.clip(dirt * 1.2 - 0.35, 0, 1)
    alb = alb * (1 - moss[..., None] * 0.3) + hex2rgb('#5A6248') * (moss[..., None] * 0.3)
    height -= seam * 0.5
    rough = rough * (1 - seam * 0.2) + 190 * seam * 0.2

    # трещины по плитам и сколы углов
    def cracks(d, ox, oy):
        r2 = np.random.default_rng(seed + 3)
        for _ in range(5):
            draw_crack(d, ox, oy, r2, size, max(2, size // 600), (74, 76, 78, 230), steps=20)
    clayer = wrapped_draw(size, cracks)
    alb = blend(alb, clayer)
    height -= clayer[..., 3] * 0.4

    def chips(d, ox, oy):
        r2 = np.random.default_rng(seed + 5)
        for (cx, cy) in [(0, 0), (half, 0), (0, half), (half, half), (size, size),
                         (half, size), (size, half), (0, size), (size, 0)]:
            r = r2.uniform(size * 0.012, size * 0.028)
            d.polygon(blob_points(cx + ox, cy + oy, r, r2), fill=(70, 72, 74, 255))
    chlayer = wrapped_draw(size, chips)
    alb = blend(alb, chlayer)
    height -= chlayer[..., 3] * 0.35

    # потёки/пятна грязи по поверхности
    stains = soft_blobs(size, rng, 12, size * 0.03, size * 0.1)
    alb = alb * (1 - stains[..., None] * 0.22) + hex2rgb('#6E675C') * (stains[..., None] * 0.22)
    rough = np.clip(rough + (fbm(size, rng, ((8, .5), (32, .5))) - 0.5) * 18, 60, 255)
    save_set('SidewalkTiles', alb, height, rough, normal_strength=1.8)

# ---------------------------------------------------------------- marking

def crocodile_edges(size, band_mask, rng, cell=26):
    """Полигональная сеть трещин краски: ребра Вороного (F2-F1 мало) внутри полосы."""
    pts = []
    for gy in range(-1, size // cell + 2):
        for gx in range(-1, size // cell + 2):
            pts.append((gx * cell + rng.uniform(0, cell), gy * cell + rng.uniform(0, cell)))
    pts = np.array(pts, np.float32)
    edges = np.zeros((size, size), np.float32)
    ys, xs = np.mgrid[0:size, 0:size].astype(np.float32)
    sel = np.argwhere(band_mask > 0.02)
    f1 = np.full(len(sel), 1e9, np.float32)
    f2 = np.full(len(sel), 1e9, np.float32)
    P = sel[:, ::-1].astype(np.float32)
    for i in range(0, len(pts), 128):
        chunk = pts[i:i + 128]
        d = ((P[:, None, :] - chunk[None, :, :]) ** 2).sum(-1)
        s = np.sort(d, axis=1)
        f2 = np.minimum(f2, np.minimum(s[:, 1], f2 * 0 + 1e9))
        upd = s[:, 0] < f1
        f2 = np.where(upd, np.minimum(f1, s[:, 1]), f2)
        f1 = np.where(upd, s[:, 0], f1)
    diff = np.sqrt(np.maximum(f2, 0)) - np.sqrt(np.maximum(f1, 0))
    e = np.clip(1.6 - diff, 0, 1)
    edges[sel[:, 0], sel[:, 1]] = e
    return edges * band_mask


def make_marking(size=1024, seed=303):
    print("RoadMarking", size)
    rng = np.random.default_rng(seed)
    # подложка — упрощённый асфальт той же палитры
    alb = np.ones((size, size, 3), np.float32) * hex2rgb('#6E7073')
    alb *= (0.93 + fbm(size, rng) * 0.14)[..., None]
    n = 9000
    gx = rng.integers(0, size, n); gy = rng.integers(0, size, n)
    palette = np.array([hex2rgb(c) for c in ('#7A7C7E', '#5E6063', '#83858A')])
    for i in range(n):
        alb[gy[i], gx[i]] = palette[rng.integers(0, 3)]
    height = np.full((size, size), 0.5, np.float32)
    rough = np.full((size, size), 228.0, np.float32)

    # полоса краски по центру, края рваные (шумовое смещение границы)
    ys = np.arange(size, dtype=np.float32)[:, None] * np.ones((1, size), np.float32)
    disp = (torus_value_noise(size, 48, rng) - 0.5) * size * 0.03
    centre, half_h = size * 0.5, size * 0.135
    dist = np.abs(ys + disp - centre)
    band = np.clip((half_h - dist) / (size * 0.012) + 0.5, 0, 1)

    paint = hex2rgb('#D8D8D0')
    alb = alb * (1 - band[..., None] * 0.92) + paint * (band[..., None] * 0.92)
    height += band * 0.12
    rough = rough * (1 - band * 0.25) + 198 * band * 0.25

    # «крокодиловая кожа» внутри краски
    edges = crocodile_edges(size, band, rng, cell=size // 40)
    alb = alb * (1 - edges[..., None] * 0.55) + hex2rgb('#6E7073') * (edges[..., None] * 0.55)
    height -= edges * 0.3

    # сколы до асфальта 15-25%, сильнее к краям полосы
    chips = soft_blobs(size, rng, 60, size * 0.008, size * 0.035)
    edge_bias = np.clip(1 - np.abs(dist) / half_h, 0, 1)
    chipm = np.clip(chips * 1.5 - 0.55, 0, 1) * band * (0.45 + 0.55 * (1 - edge_bias))
    asph = np.ones((size, size, 3), np.float32) * hex2rgb('#686A6C')
    alb = alb * (1 - chipm[..., None]) + asph * chipm[..., None]
    height -= chipm * 0.14
    rough = rough * (1 - chipm * 0.3) + 228 * chipm * 0.3

    # пыль поверх краски и следы шин поперёк
    dust = soft_blobs(size, rng, 16, size * 0.03, size * 0.09)
    alb = alb * (1 - dust[..., None] * band[..., None] * 0.3) + \
        hex2rgb('#555046') * (dust[..., None] * band[..., None] * 0.3)

    def tyres(d, ox, oy):
        r2 = np.random.default_rng(seed + 9)
        for _ in range(2):
            x0 = r2.uniform(0, size)
            d.arc([x0 - size * 0.3 + ox, -size * 0.4 + oy, x0 + size * 0.3 + ox, size * 0.5 + oy],
                  start=20, end=160, fill=(38, 40, 42, 20), width=size // 34)
    tlayer = wrapped_draw(size, tyres)
    # мягкое размытие следов шин (свёртка по тору)
    for _ in range(6):
        tlayer = (tlayer + np.roll(tlayer, 2, 0) + np.roll(tlayer, -2, 0) +
                  np.roll(tlayer, 2, 1) + np.roll(tlayer, -2, 1)) / 5
    alb = blend(alb, tlayer)
    save_set('RoadMarking', alb, height, rough, normal_strength=1.4)

# ---------------------------------------------------------------- curb

def make_curb(size=1024, seed=404):
    print("Curb", size)
    rng = np.random.default_rng(seed)
    alb = np.ones((size, size, 3), np.float32) * hex2rgb('#83858A')
    alb *= (0.94 + fbm(size, rng) * 0.12)[..., None]
    fine = torus_value_noise(size, 300, rng)
    alb *= (0.97 + fine * 0.06)[..., None]
    height = np.full((size, size), 0.55, np.float32)
    rough = np.full((size, size), 234.0, np.float32)
    n = 9000
    gx = rng.integers(0, size, n); gy = rng.integers(0, size, n)
    palette = np.array([hex2rgb(c) for c in ('#74767A', '#92949A', '#6A6C6E')])
    for i in range(n):
        alb[gy[i], gx[i]] = palette[rng.integers(0, 3)]

    ys = np.arange(size, dtype=np.float32)[:, None] * np.ones((1, size), np.float32)
    # верхняя грань (верхние ~16%) — светлее, чуть выше
    top = np.clip((size * 0.17 - ys) / (size * 0.01) + 0.5, 0, 1)
    alb = alb * (1 - top[..., None] * 0.35) + hex2rgb('#9A9CA0') * (top[..., None] * 0.35)
    height += top * 0.25
    # грязь книзу лицевой грани
    dirt_grad = np.clip((ys - size * 0.68) / (size * 0.32), 0, 1) ** 1.5
    alb = alb * (1 - dirt_grad[..., None] * 0.4) + hex2rgb('#5E574C') * (dirt_grad[..., None] * 0.4)
    rough = rough * (1 - dirt_grad * 0.1) + 248 * dirt_grad * 0.1

    # вертикальные стыки сегментов (2 сегмента на тайл)
    def joints(d, ox, oy):
        for jx in (0, size // 2):
            d.rectangle([jx - 3 + ox, 0 + oy, jx + 3 + ox, size + oy], fill=(60, 62, 64, 255))
            d.rectangle([jx + 3 + ox, 0 + oy, jx + 5 + ox, size + oy], fill=(200, 200, 205, 90))
    jlayer = wrapped_draw(size, joints)
    alb = blend(alb, jlayer)
    height -= (jlayer[..., 3] * (jlayer[..., 0] < 0.4)) * 0.4
    # мягкие потёки грязи из стыков — бесформенные пятна, не полосы
    streak = soft_blobs(size, rng, 10, size * 0.015, size * 0.045)
    alb = alb * (1 - streak[..., None] * 0.16) + hex2rgb('#5E574C') * (streak[..., None] * 0.16)

    # сколы по верхней и нижней кромкам, царапины-потёртости, следы шин
    def wear(d, ox, oy):
        r2 = np.random.default_rng(seed + 4)
        for _ in range(26):
            x = r2.uniform(0, size)
            y = r2.choice([r2.uniform(0, size * 0.05), r2.uniform(size * 0.95, size),
                           r2.uniform(size * 0.13, size * 0.2)])
            r = r2.uniform(size * 0.006, size * 0.018)
            d.polygon(blob_points(x + ox, y + oy, r, r2, flat=0.55), fill=(66, 68, 70, 230))
        for _ in range(10):  # горизонтальные царапины
            y = r2.uniform(size * 0.25, size * 0.9)
            x = r2.uniform(0, size)
            d.line([x + ox, y + oy, x + r2.uniform(size * 0.05, size * 0.2) + ox,
                    y + r2.uniform(-4, 4) + oy], fill=(170, 172, 176, 120), width=2)
    wlayer = wrapped_draw(size, wear)
    alb = blend(alb, wlayer)
    height -= wlayer[..., 3] * 0.2
    # чёрные следы шин на грани — мягкие потёки, не фигуры
    tyre = soft_blobs(size, rng, 7, size * 0.02, size * 0.05)
    alb = alb * (1 - tyre[..., None] * 0.22) + hex2rgb('#2E2F31') * (tyre[..., None] * 0.22)

    # остатки выцветшей белой/жёлтой краски: плоские рваные пятна с протёртостями
    def paint(d, ox, oy):
        r2 = np.random.default_rng(seed + 6)
        for (cx, cy, col) in [(size * 0.25, size * 0.45, (216, 216, 208, 65)),
                              (size * 0.72, size * 0.5, (185, 154, 58, 55))]:
            for _ in range(9):
                x = cx + r2.uniform(-size * 0.1, size * 0.1)
                y = cy + r2.uniform(-size * 0.07, size * 0.07)
                r = r2.uniform(size * 0.02, size * 0.05)
                d.polygon(blob_points(x + ox, y + oy, r, r2, n=8, flat=0.45), fill=col)
    alb = blend(alb, wrapped_draw(size, paint))
    rough = np.clip(rough + (fbm(size, rng, ((8, .5), (32, .5))) - 0.5) * 18, 60, 255)
    save_set('Curb', alb, height, rough, normal_strength=1.6)


if __name__ == '__main__':
    make_asphalt()
    make_sidewalk()
    make_marking()
    make_curb()
    print("DONE ->", OUT_DIR)
