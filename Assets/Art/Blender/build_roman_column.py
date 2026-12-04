# -*- coding: utf-8 -*-
"""
«Последний рубеж» v3 — древнеримская колонна награды (римская дорика).

Бриф: v3-column-model-brief.md (§3 габариты, §4 стадии, §5 награда, §6 бюджет).
Фотореференсы утверждены Wright 2026-12-03 (references/v3/roman-columns/).

Габариты (метры, Z вверх):
  плинт-подставка 1,15x1,15x0,10 (стилистика стилобата, под постаментом)
  постамент  0,95x0,95, суммарно 0,55 (тело 0,48 + верхняя полка 0,07)
  база       Ø0,78 плинт-диск + Ø0,70 торус-диск, суммарно 0,18
  ствол      Ø0,60 (низ) -> Ø0,50 (верх), высота 2,15, 20 каннелюр
             ГЕОМЕТРИЕЙ: цилиндр 40 сегментов, радиус модулирован
             (ребро/желобок чередуются), швы барабанов — кольцевые
             канавки-dip на кольцах 25% / 50% / 75% высоты ствола
  капитель   ОТДЕЛЬНЫЙ меш: шейка Ø0,54x0,10 + эхин (профиль вращения,
             Ø до 0,72, 0,20) + абак 0,78x0,78x0,12  (эхин+абак = 0,32)
  ИТОГО высота 3,40 м; сокет Socket_Reward на оси, 3,85 м от земли
  (0,45 м над абаком).

Стадии (геометрия; текстуры стадий — отдел текстур, здесь камень-заглушка):
  S0 целая.
  S1 вариант ствола: мелкий скол-«зарубка» на ребре ствола (фронт-право,
     высота ~65% ствола) — смещение вершин внутрь, топология та же.
  S2 вариант капители (отколот угол абака + кусок эхина), отколот край
     (угол) верхней полки постамента, КРЕН 2,5° пивотом у основания:
     поворот корневого Empty RomanColumn, меши НЕ деформируются.
  S3 глубокая выбоина в стволе спереди на высоте ~40%; верхний блок
     барабанов (кольца выше шва 50% + капитель) смещён на +0,04 м по X,
     щель-ступенька по шву; крен 4,5° тем же пивотом.
Финал: RomanColumn_Fragments — 10 именованных фрагментов отдельными
  мешами, пивоты в центрах масс, разложены на земле группой.
LOD: ствол 24 сегмента без геометрических каннелюр, суммарно <=350 тр.

Экспорт — ТОЛЬКО в modelling-v3/stage/ (регистрацию в build_all.py
делает сборщик).
Запуск: blender -b -P build_roman_column.py
"""
import math
import os
import sys

sys.path.append(os.path.dirname(os.path.abspath(__file__)))
from lf_common import *  # noqa
import bpy

# Экспорт: штатно ../Models; сборка волны v3 шла в стейджинг через LF_OUT_DIR.
STAGE = (os.path.abspath(os.environ["LF_OUT_DIR"]) if os.environ.get("LF_OUT_DIR")
         else os.path.abspath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "Models")))
os.makedirs(STAGE, exist_ok=True)

# ------------------------------------------------------------------ высоты
Z_PLINTH = 0.10          # подставка-стилобат 0..0,10
Z_PED = 0.65             # верх постамента (0,10 + 0,55)
Z_BASE = 0.83            # верх базы (0,65 + 0,18)
SHAFT_H = 2.15
Z_SHAFT_TOP = Z_BASE + SHAFT_H          # 2,98
Z_CAP_TOP = 3.40                        # верх абака
SOCKET_Z = 3.85                         # 0,45 над абаком

STONE = ("RomanColumn_Limestone", "#D8CDB4")
STONE_DARK = ("RomanColumn_LimestoneDark", "#C4B797")


def stone_mats():
    light = hexmat(STONE[0], STONE[1], metallic=0.0, roughness=0.85)
    dark = hexmat(STONE_DARK[0], STONE_DARK[1], metallic=0.0, roughness=0.9)
    return light, dark


# ------------------------------------------------------------------ меши
def make_obj(name, verts, faces, material, smooth=True):
    me = bpy.data.meshes.new(name)
    me.from_pydata(verts, [], faces)
    me.update()
    ob = bpy.data.objects.new(name, me)
    bpy.context.collection.objects.link(ob)
    if material is not None:
        me.materials.append(material)
    if smooth:
        for p in me.polygons:
            p.use_smooth = True
    return ob


def lathe(name, profile, segments, material, radius_mod=None, xoff=None):
    """Профиль вращения вокруг Z. profile = [(r, z), ...]; r=0 — точка на оси.
    radius_mod(theta, ring_idx, r, z) -> новый r (каннелюры, сколы, выбоины).
    xoff(ring_idx) -> смещение кольца по X (смещённый барабан S3)."""
    verts = []
    ring_start = []
    for ri, (r, z) in enumerate(profile):
        dx = xoff(ri) if xoff else 0.0
        if r <= 0.0:
            ring_start.append(len(verts))
            verts.append((dx, 0.0, z))
        else:
            ring_start.append(len(verts))
            for i in range(segments):
                th = 2.0 * math.pi * i / segments
                rr = radius_mod(th, ri, r, z) if radius_mod else r
                verts.append((dx + rr * math.cos(th), rr * math.sin(th), z))
    faces = []
    for ri in range(len(profile) - 1):
        r0, r1 = profile[ri][0], profile[ri + 1][0]
        s0, s1 = ring_start[ri], ring_start[ri + 1]
        if r0 <= 0.0 and r1 > 0.0:          # веер от оси
            for i in range(segments):
                faces.append((s0, s1 + (i + 1) % segments, s1 + i))
        elif r0 > 0.0 and r1 <= 0.0:        # веер к оси
            for i in range(segments):
                faces.append((s1, s0 + i, s0 + (i + 1) % segments))
        elif r0 > 0.0 and r1 > 0.0:         # квады
            for i in range(segments):
                j = (i + 1) % segments
                faces.append((s0 + i, s0 + j, s1 + j, s1 + i))
    return make_obj(name, verts, faces, material)


def box_mesh(name, size, loc, material):
    """Острый бокс без bevel-модификатора: ровно 12 треугольников
    (bevel съел бы весь бюджет постамента). Профиль дают полки/плиты."""
    sx, sy, sz = (s / 2.0 for s in size)
    cx, cy, cz = loc
    v = [(cx + dx, cy + dy, cz + dz) for dx in (-sx, sx)
         for dy in (-sy, sy) for dz in (-sz, sz)]
    # индексы: x-бит 4, y-бит 2, z-бит 1
    faces = [(0, 1, 3, 2), (4, 6, 7, 5), (0, 4, 5, 1),
             (2, 3, 7, 6), (0, 2, 6, 4), (1, 5, 7, 3)]
    return make_obj(name, v, faces, material, smooth=False)


def prism_cut_corner(name, half, z0, height, cut, material):
    """Квадратная плита со срезанным углом (+X, -Y): абак S2 / полка S2.
    План (x, y): 5 точек вместо 4, верх/низ — n-гоны."""
    pts = [(-half, -half), (half - cut, -half), (half, -half + cut),
           (half, half), (-half, half)]
    verts = [(x, y, z0) for (x, y) in pts] + [(x, y, z0 + height) for (x, y) in pts]
    n = len(pts)
    faces = [tuple(range(n - 1, -1, -1)), tuple(range(n, 2 * n))]
    for i in range(n):
        j = (i + 1) % n
        faces.append((i, j, n + j, n + i))
    return make_obj(name, verts, faces, material, smooth=False)


def disc(name, radius, z0, z1, segments, material):
    """Диск базы: бок + верхняя крышка-веер (низ на опоре, не виден)."""
    verts = []
    for z in (z0, z1):
        for i in range(segments):
            th = 2.0 * math.pi * i / segments
            verts.append((radius * math.cos(th), radius * math.sin(th), z))
    top_c = len(verts)
    verts.append((0.0, 0.0, z1))
    faces = []
    for i in range(segments):
        j = (i + 1) % segments
        faces.append((i, j, segments + j, segments + i))
        faces.append((top_c, segments + i, segments + j))
    return make_obj(name, verts, faces, material)


def ang_dist(a, b):
    d = abs(a - b) % (2.0 * math.pi)
    return d if d <= math.pi else 2.0 * math.pi - d


# ------------------------------------------------------------------ части
SHAFT_FRACS = (0.0, 0.25, 0.34, 0.42, 0.50, 0.65, 0.75, 1.0)
GROOVE_FRACS = (0.25, 0.50, 0.75)


def shaft_radius(frac):
    r = 0.30 + (0.25 - 0.30) * frac + 0.004 * math.sin(math.pi * frac)
    if frac in GROOVE_FRACS:
        r -= 0.007  # кольцевая канавка по шву барабанов
    return r


def build_shaft(stage, material):
    """Ствол: 40 сегментов, чередование ребро/желобок = 20 каннелюр."""
    profile = [(shaft_radius(f), Z_BASE + f * SHAFT_H) for f in SHAFT_FRACS]

    def mod(theta, ri, r, z):
        frac = SHAFT_FRACS[ri]
        rr = r - (0.013 if ri % 2 == 0 and False else 0.0)
        # каннелюры: чётный индекс сегмента — ребро (полный радиус),
        # нечётный — дно желобка. Индекс сегмента восстанавливаем из theta.
        seg_i = int(round(theta / (2.0 * math.pi) * 40)) % 40
        if seg_i % 2 == 1:
            rr -= 0.020  # глубина желобка: при 0,013 smooth-шейдинг мылил каннелюры
        if stage == "S1":
            # зарубка на ребре: фронт-право (theta=-60°), кольцо 65%
            d = ang_dist(theta, -math.pi / 3.0)
            if d < 0.30:
                w = (1.0 - d / 0.30) * (1.0 if frac == 0.65 else 0.35)
                if frac in (0.50, 0.65, 0.75):
                    rr -= 0.038 * w
        if stage == "S3":
            # глубокая выбоина спереди (theta=-90°), центр — кольцо 42%
            d = ang_dist(theta, -math.pi / 2.0)
            if d < 0.65 and frac in (0.34, 0.42, 0.50):
                w = math.cos(d / 0.65 * math.pi / 2.0) * (1.0 if frac == 0.42 else 0.45)
                rr -= 0.085 * w
        return rr

    def xoff(ri):
        # S3: верхний блок барабанов смещён по шву 50% на +0,04 м
        if stage == "S3" and SHAFT_FRACS[ri] > 0.50:
            return 0.04
        return 0.0

    return lathe("Shaft", profile, 40, material, radius_mod=mod, xoff=xoff)


def build_capital(stage, material):
    """Капитель отдельным мешем: шейка + эхин (lathe) + абак (бокс/призма)."""
    objs = []
    # шейка Ø0,54 x 0,10 — открытая труба 16 сегм. (стыки закрыты соседями)
    objs.append(lathe("Capital_Necking",
                      [(0.27, Z_SHAFT_TOP), (0.27, Z_SHAFT_TOP + 0.10)],
                      16, material))
    ez = Z_SHAFT_TOP + 0.10  # 3,08 — низ эхина

    def echin_mod(theta, ri, r, z):
        if stage == "S2":
            # отколот кусок эхина у того же угла, что и абак (theta=-45°)
            d = ang_dist(theta, -math.pi / 4.0)
            if d < 0.55 and ri >= 2:
                return r - 0.055 * (1.0 - d / 0.55) * (1.0 if ri == 3 else 0.5)
        return r

    objs.append(lathe("Capital_Echinus",
                      [(0.27, ez), (0.33, ez + 0.08), (0.36, ez + 0.16),
                       (0.355, ez + 0.20)],
                      20, material, radius_mod=echin_mod))
    az = ez + 0.20  # 3,28 — низ абака
    if stage == "S2":
        objs.append(prism_cut_corner("Capital_Abacus", 0.39, az, 0.12, 0.17,
                                     material))
    else:
        objs.append(box_mesh("Capital_Abacus", (0.78, 0.78, 0.12),
                             (0, 0, az + 0.06), material))
    if stage == "S3":
        for o in objs:
            o.location.x += 0.04  # капитель едет вместе с верхним блоком
    return objs


def build_pedestal_base(stage, light, dark):
    objs = []
    objs.append(box_mesh("GroundPlinth", (1.15, 1.15, Z_PLINTH),
                         (0, 0, Z_PLINTH / 2.0), dark))
    objs.append(box_mesh("Pedestal", (0.95, 0.95, 0.48),
                         (0, 0, Z_PLINTH + 0.24), light))
    if stage in ("S2", "S3"):
        # отколот угол верхней полки постамента (тот же фронт-правый угол)
        objs.append(prism_cut_corner("Pedestal_TopMoulding", 0.515,
                                     Z_PLINTH + 0.48, 0.07, 0.14, light))
    else:
        objs.append(box_mesh("Pedestal_TopMoulding", (1.03, 1.03, 0.07),
                             (0, 0, Z_PLINTH + 0.48 + 0.035), light))
    objs.append(disc("Base_Plinth", 0.39, Z_PED, Z_PED + 0.06, 14, light))
    objs.append(disc("Base_Torus", 0.35, Z_PED + 0.06, Z_BASE, 14, light))
    return objs


def build_column(stage):
    clean_scene()
    light, dark = stone_mats()
    build_pedestal_base(stage, light, dark)
    build_shaft(stage, light)
    build_capital(stage, light)
    root = root_and_parent("RomanColumn")
    empty("Socket_Reward", (0, 0, SOCKET_Z), parent=root)
    if stage in ("S2", "S3"):
        # КРЕН пивотом у основания: поворот корня, меши не деформируем.
        # Направление — от игрока (+Y, игрок спереди на -Y) и чуть вбок,
        # чтобы крен читался и спереди, и с 3/4.
        tilt = math.radians(2.5 if stage == "S2" else 4.5)
        root.rotation_euler = (-tilt * 0.85, tilt * 0.53, 0.0)
    return export_fbx(os.path.join(STAGE, f"RomanColumn_{stage}.fbx"))


# ------------------------------------------------------------------ фрагменты
def build_fragments():
    clean_scene()
    light, dark = stone_mats()

    def drum_mod(theta, ri, r, z):
        if r < 0.05:
            return r
        seg_i = int(round(theta / (2.0 * math.pi) * 20)) % 20
        return r - (0.010 if seg_i % 2 == 1 else 0.0)

    # 4 барабана ствола: лежат на боку, пивот в центре масс (= origin меша)
    drum_r = (0.295, 0.282, 0.270, 0.257)   # сужение ствола снизу вверх
    # задний ряд (y=+0,85): барабаны с шагом 1,0 — читаются по отдельности
    drum_pos = [(-1.55, 0.85, 25.0), (-0.52, 0.85, -15.0),
                (0.52, 0.85, 60.0), (1.55, 0.85, -40.0)]
    for i, (r, (px, py, rz)) in enumerate(zip(drum_r, drum_pos)):
        h = SHAFT_H / 4.0
        d = lathe(f"Fragment_Drum{i + 1}",
                  [(0.0, -h / 2), (r, -h / 2), (r, h / 2), (0.0, h / 2)],
                  20, light, radius_mod=drum_mod)
        d.rotation_euler = (math.radians(90), 0, math.radians(rz))
        d.location = (px, py, r)
    # эхин — лежит на земле, слегка наклонён
    e = lathe("Fragment_Echinus",
              [(0.0, 0.0), (0.36, 0.02), (0.31, 0.13), (0.27, 0.20), (0.0, 0.20)],
              16, light)
    e.rotation_euler = (math.radians(12), 0, math.radians(20))
    e.location = (-0.55, 0.05, 0.02)  # средний ряд: эхин слева, абак справа
    # абак — плоская плита, наклонно на земле
    a = box_mesh("Fragment_Abacus", (0.78, 0.78, 0.12), (0, 0, 0), light)
    a.rotation_euler = (math.radians(8), math.radians(-6), math.radians(35))
    a.location = (0.55, 0.05, 0.09)
    # 3 куска постамента — передний ряд (y=-0,85) с шагом ~0,95
    ped_sizes = [(0.55, 0.50, 0.48), (0.40, 0.48, 0.42), (0.48, 0.35, 0.30)]
    ped_pos = [(-1.45, -0.85, 0.24, 15.0), (-0.50, -0.85, 0.21, -25.0),
               (0.45, -0.85, 0.15, 50.0)]
    for i, (sz, (px, py, pz, rz)) in enumerate(zip(ped_sizes, ped_pos)):
        p = box_mesh(f"Fragment_Pedestal{i + 1}", sz, (0, 0, 0), dark)
        p.rotation_euler = (0, 0, math.radians(rz))
        p.location = (px, py, pz)
    # база — диск, лежит плашмя
    b = lathe("Fragment_Base",
              [(0.0, -0.09), (0.38, -0.09), (0.34, 0.02), (0.30, 0.09),
               (0.0, 0.09)],
              14, light)
    b.location = (1.40, -0.85, 0.09)

    root_and_parent("RomanColumn")
    return export_fbx(os.path.join(STAGE, "RomanColumn_Fragments.fbx"))


# ------------------------------------------------------------------ LOD
def build_lod():
    clean_scene()
    light, dark = stone_mats()
    box_mesh("GroundPlinth", (1.15, 1.15, Z_PLINTH), (0, 0, Z_PLINTH / 2.0), dark)
    box_mesh("Pedestal", (0.95, 0.95, 0.48), (0, 0, Z_PLINTH + 0.24), light)
    box_mesh("Pedestal_TopMoulding", (1.03, 1.03, 0.07),
             (0, 0, Z_PLINTH + 0.48 + 0.035), light)
    disc("Base_Plinth", 0.39, Z_PED, Z_PED + 0.06, 14, light)
    disc("Base_Torus", 0.35, Z_PED + 0.06, Z_BASE, 14, light)
    # ствол 24 сегмента, БЕЗ геометрических каннелюр (нормал-карта текстурщиков);
    # среднее кольцо — лёгкий dip по шву барабанов
    prof = [(shaft_radius(f) + (0.013 if f in GROOVE_FRACS else 0.0),
             Z_BASE + f * SHAFT_H) for f in (0.0, 0.50, 1.0)]
    prof[1] = (prof[1][0] - 0.007, prof[1][1])
    lathe("Shaft_LOD", prof, 24, light)
    lathe("Capital_Necking", [(0.27, Z_SHAFT_TOP), (0.27, Z_SHAFT_TOP + 0.10)],
          12, light)
    ez = Z_SHAFT_TOP + 0.10
    lathe("Capital_Echinus",
          [(0.27, ez), (0.33, ez + 0.08), (0.36, ez + 0.16), (0.355, ez + 0.20)],
          12, light)
    box_mesh("Capital_Abacus", (0.78, 0.78, 0.12), (0, 0, ez + 0.20 + 0.06), light)
    root = root_and_parent("RomanColumn")
    empty("Socket_Reward", (0, 0, SOCKET_Z), parent=root)
    return export_fbx(os.path.join(STAGE, "RomanColumn_LOD.fbx"))


BUILDERS = (
    ("S0", lambda: build_column("S0")),
    ("S1", lambda: build_column("S1")),
    ("S2", lambda: build_column("S2")),
    ("S3", lambda: build_column("S3")),
    ("Fragments", build_fragments),
    ("LOD", build_lod),
)

if __name__ == "__main__":
    for name, fn in BUILDERS:
        m, t = fn()
        print(f"[LF] RomanColumn {name}: meshes={m} tris~{t}")
