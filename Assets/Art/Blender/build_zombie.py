# -*- coding: utf-8 -*-
"""
build_zombie.py — зона «Базовый зомби + увечья», этап моделирования v3
игры «Последний рубеж».

Строит 5 FBX общими строительными функциями базы:
  ZombieBase.fbx, ZombieOneArm.fbx, ZombieNoArms.fbx,
  ZombieOneLeg.fbx, ZombieCrawler.fbx

Источники: models-zombies-rebuild.md (§0, §1, §2, §2.6, §3, §5, §11),
v3-mutilation-animation.md (§1.1, §7). Фото: references/v3/zombies/.

Конвенции: метры; персонаж ЛИЦОМ К -Y (Blender), Z — вверх.
Рост стоячих — ровно 2,0 м: пропорции спеки (модель 1,85) пересчитаны
с коэффициентом 2,0/1,85 = 1,081 с сохранением отношений.
Пивоты суставов = origin'ы именованных мешей + Empty-пивоты иерархии
root/body/head/shL/shR/elL/elR/hipL/hipR/kneeL/kneeR (имена не менять).

Запуск: blender -b --python build_zombie.py
Экспорт — только в modelling-v3/stage/.
"""
import math
import os
import sys

sys.path.append(os.path.dirname(os.path.abspath(__file__)))
from lf_common import *  # noqa: F401,F403 (mat/hexmat/clean_scene/set_pivot/export_fbx/empty)
import bpy
from mathutils import Matrix, Vector

# Экспорт: штатно ../Models; сборка волны v3 шла в стейджинг через LF_OUT_DIR.
STAGE = (os.path.abspath(os.environ["LF_OUT_DIR"]) if os.environ.get("LF_OUT_DIR")
         else os.path.abspath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "Models")))

# ------------------------------------------------------------------ материалы
def materials():
    return {
        "skin":  hexmat("Zombie_Skin", "#9FAE94", roughness=0.75),       # бледно-зелёно-серая
        "livor": hexmat("Zombie_Livor", "#6E5A63", roughness=0.8),       # пятно распада
        "decay": hexmat("Zombie_Decay", "#7C8471", roughness=0.8),       # зелень распада
        "bone":  hexmat("Zombie_Bone", "#D6CCB2", roughness=0.6),
        "teeth": hexmat("Zombie_Teeth", "#D8C898", roughness=0.5),
        "blood": hexmat("Zombie_Blood", "#7E1B10", roughness=0.45),
        "scar":  hexmat("Zombie_Scar", "#6E3A2E", roughness=0.8),        # зарубцевавшаяся кожа культи
        "jacket": hexmat("Zombie_Jacket", "#4A443C", roughness=0.85),    # серо-коричневый пиджак
        "shirt": hexmat("Zombie_Shirt", "#A39C8E", roughness=0.85),      # бывшая белая рубашка
        "pants": hexmat("Zombie_Pants", "#33302B", roughness=0.9),
        "shoe":  hexmat("Zombie_Shoe", "#2A2723", roughness=0.7),
        "hair":  hexmat("Zombie_Hair", "#232019", roughness=0.9),
        "socket": hexmat("Zombie_Socket", "#1A1512", roughness=1.0),     # впадины глазниц
        "eye":   hexmat("Zombie_Eye", "#C9C9BE", roughness=0.35),        # молочно-белые глаза
        "mouth": hexmat("Zombie_Mouth", "#2A1210", roughness=1.0),
        "tie":   hexmat("Zombie_Tie", "#3A2E2E", roughness=0.8),
    }

# ------------------------------------------------------------------ примитивы (низкополигональные)
def tbox(name, center, w_bot, d_bot, w_top, d_top, h, material, rot=(0, 0, 0)):
    """Таперный бокс: 8 вершин, 12 треугольников. h — вдоль локальной Z."""
    wb, db, wt, dt, hh = w_bot / 2, d_bot / 2, w_top / 2, d_top / 2, h / 2
    verts = [(-wb, -db, -hh), (wb, -db, -hh), (wb, db, -hh), (-wb, db, -hh),
             (-wt, -dt, hh), (wt, -dt, hh), (wt, dt, hh), (-wt, dt, hh)]
    faces = [(0, 1, 2, 3), (7, 6, 5, 4), (0, 4, 5, 1),
             (1, 5, 6, 2), (2, 6, 7, 3), (3, 7, 4, 0)]
    me = bpy.data.meshes.new(name)
    me.from_pydata(verts, [], faces)
    me.update()
    o = bpy.data.objects.new(name, me)
    bpy.context.collection.objects.link(o)
    o.location = center
    o.rotation_euler = rot
    if material is not None:
        me.materials.append(material)
    return o


def tcyl(name, p1, p2, r1, r2, material, vertices=8):
    """Таперный цилиндр (конус) между точками: r1 у p1, r2 у p2."""
    p1, p2 = Vector(p1), Vector(p2)
    mid = (p1 + p2) / 2
    depth = (p2 - p1).length
    bpy.ops.mesh.primitive_cone_add(vertices=vertices, radius1=r1, radius2=r2,
                                    depth=depth, location=mid)
    o = bpy.context.active_object
    o.name = name
    direction = (p2 - p1).normalized()
    o.rotation_mode = 'QUATERNION'
    o.rotation_quaternion = Vector((0, 0, 1)).rotation_difference(direction)
    if material is not None:
        o.data.materials.append(material)
    for p in o.data.polygons:
        p.use_smooth = True
    return o


def blob(name, center, radius, scale, material, segments=8, rings=4):
    """Сфера-яйцо/blob низким разрешением."""
    bpy.ops.mesh.primitive_uv_sphere_add(segments=segments, ring_count=rings,
                                         radius=radius, location=center)
    o = bpy.context.active_object
    o.name = name
    o.scale = scale
    bpy.context.view_layer.objects.active = o
    bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
    if material is not None:
        o.data.materials.append(material)
    for p in o.data.polygons:
        p.use_smooth = True
    return o


def disc(name, center, radius, height, axis, material):
    """Плоский цилиндр-диск (кость на торце культи). axis — направление оси."""
    return tcyl(name, tuple(Vector(center) - Vector(axis) * height / 2),
                tuple(Vector(center) + Vector(axis) * height / 2),
                radius, radius, material, vertices=8)

# ------------------------------------------------------------------ сборка групп
def join_group(parts, name, pivot):
    """Сливает части в один меш с именем name и origin'ом в точке pivot."""
    bpy.ops.object.select_all(action='DESELECT')
    for p in parts:
        p.select_set(True)
    bpy.context.view_layer.objects.active = parts[0]
    bpy.ops.object.join()
    o = bpy.context.view_layer.objects.active
    o.name = name
    set_pivot(o, pivot)
    return o


def rotate_parts(parts, pivot, axis, degrees):
    """Поворот частей вокруг точки (поза группой, не геометрией пивота)."""
    bpy.context.view_layer.update()  # иначе matrix_world свежих объектов устарел
    rot = Matrix.Rotation(math.radians(degrees), 4, axis)
    m = Matrix.Translation(pivot) @ rot @ Matrix.Translation(-Vector(pivot))
    for o in parts:
        o.matrix_world = m @ o.matrix_world


def make_hierarchy(root_name, pivots, parents, mesh_pivot):
    """Empty-пивоты по §7 mutilation-спеки + меши с origin в своих пивотах."""
    root = empty(root_name, (0, 0, 0), size=0.1)
    empties = {}
    for name in ("body", "head", "shL", "shR", "elL", "elR",
                 "hipL", "hipR", "kneeL", "kneeR"):
        parent_name = parents[name]
        parent_obj = root if parent_name == "root" else empties[parent_name]
        parent_world = Vector((0, 0, 0)) if parent_name == "root" else Vector(pivots[parent_name])
        rel = tuple(Vector(pivots[name]) - parent_world)
        empties[name] = empty(name, rel, parent=parent_obj, size=0.04)
    for mesh_name, pivot_name in mesh_pivot.items():
        o = bpy.context.scene.objects[mesh_name]
        o.parent = empties[pivot_name]
        o.location = (0, 0, 0)  # origin меша уже стоит в пивоте
    return root

PARENTS = {"body": "root", "head": "body", "shL": "body", "shR": "body",
           "elL": "shL", "elR": "shR", "hipL": "root", "hipR": "root",
           "kneeL": "hipL", "kneeR": "hipR"}

# ------------------------------------------------------------------ голова (§2.7)
def build_head(M, center, pivot, detail_mouth=False):
    """center — центр черепа-яйца. Возвращает (skin_parts, detail_parts)."""
    cx, cy, cz = center
    skin = [
        blob("Skull", center, 0.157, (0.66, 0.76, 1.0), M["skin"], segments=10, rings=7),
        tbox("Brow", (cx, cy - 0.105, cz + 0.042), 0.162, 0.038, 0.162, 0.038, 0.032, M["skin"]),
        tbox("CheekL", (cx - 0.055, cy - 0.100, cz - 0.028), 0.049, 0.013, 0.049, 0.013, 0.020,
             M["skin"], rot=(0, 0, math.radians(20))),
        tbox("CheekR", (cx + 0.055, cy - 0.100, cz - 0.028), 0.049, 0.013, 0.049, 0.013, 0.020,
             M["skin"], rot=(0, 0, math.radians(-20))),
        tbox("Jaw", (cx, cy - 0.018, cz - 0.128), 0.097, 0.090, 0.119, 0.108, 0.097, M["skin"]),
    ]
    detail = [
        blob("SocketL", (cx - 0.038, cy - 0.112, cz + 0.012), 0.043, (1, 0.3, 1), M["socket"], segments=8, rings=4),
        blob("SocketR", (cx + 0.038, cy - 0.112, cz + 0.012), 0.043, (1, 0.3, 1), M["socket"], segments=8, rings=4),
        blob("EyeL", (cx - 0.038, cy - 0.100, cz + 0.012), 0.022, (1, 1, 1), M["eye"], segments=8, rings=4),
        blob("EyeR", (cx + 0.038, cy - 0.100, cz + 0.012), 0.022, (1, 1, 1), M["eye"], segments=8, rings=4),
        tbox("Teeth", (cx, cy - 0.062, cz - 0.098), 0.076, 0.011, 0.076, 0.011, 0.016, M["teeth"]),
    ]
    for i, sx in enumerate((-0.045, 0.0, 0.05)):
        detail.append(tbox(f"Hair{i}", (cx + sx, cy + 0.025, cz + 0.088),
                           0.085, 0.024, 0.070, 0.020, 0.115, M["hair"],
                           rot=(math.radians(35), 0, math.radians(sx * 60))))
    if detail_mouth:  # Ползун §5: рот — чёрный бокс снизу-спереди головы
        detail.append(tbox("MouthDark", (cx, cy - 0.095, cz - 0.115),
                           0.11, 0.015, 0.11, 0.015, 0.04, M["mouth"]))
    return skin, detail

# ------------------------------------------------------------------ рука (§2.4 / культя §2.6)
def build_arm(M, side, sh, el, wr, stump=False):
    """side: -1 = L, +1 = R. Возвращает (up_parts, fo_parts|None)."""
    s = "L" if side < 0 else "R"
    # плечо геометрией уходит внутрь торса (пивот sh не двигаем): конусы
    # стартуют из точки внутри корпуса и проходят через пивот — нет разрыва
    # между рукой и плечевым поясом пиджака
    sh_in = (sh[0] - side * 0.07, sh[1], sh[2] - 0.06)
    sleeve_end = tuple(Vector(sh) + (Vector(el) - Vector(sh)) * 0.82)
    if stump:
        end = tuple(Vector(sh) + Vector((0, -0.135, -0.015)))
        fwd = Vector((0, -1, -0.11)).normalized()
        cap_c = tuple(Vector(end) + fwd * 0.006)
        parts = [
            tcyl(f"Stump{s}", sh_in, end, 0.054, 0.045, M["skin"]),
            tcyl(f"StumpSleeve{s}", sh_in, tuple(Vector(sh) + (Vector(end) - Vector(sh)) * 0.45),
                 0.065, 0.060, M["jacket"]),
            tcyl(f"StumpScar{s}", tuple(Vector(sh) + (Vector(end) - Vector(sh)) * 0.88), end,
                 0.047, 0.045, M["scar"]),
            disc(f"StumpBone{s}", cap_c, 0.020, 0.009, tuple(fwd), M["bone"]),
        ]
        return parts, None
    up = [
        tcyl(f"ArmUp{s}", sh_in, el, 0.056, 0.048, M["skin"]),
        tcyl(f"Sleeve{s}", sh_in, sleeve_end, 0.067, 0.059, M["jacket"]),
    ]
    hand_c = tuple(Vector(wr) + Vector((0, -0.105, -0.005)))
    fo = [
        tcyl(f"ArmFo{s}", el, wr, 0.048, 0.039, M["skin"]),
        tbox(f"Hand{s}", hand_c, 0.025, 0.081, 0.025, 0.081, 0.215, M["skin"],
             rot=(math.radians(90), 0, 0)),
        tbox(f"Fingers{s}", (hand_c[0], hand_c[1] - 0.165, hand_c[2] - 0.004),
             0.020, 0.078, 0.018, 0.070, 0.125, M["skin"],
             rot=(math.radians(90), 0, math.radians(4 * side))),
    ]
    return up, fo

# ------------------------------------------------------------------ нога (§2.1 / культя ноги §1.1 mutilation)
def build_leg(M, side, hip, knee, ankle, stump=False, merged=False):
    """Возвращает (th_parts, sh_parts|None). merged — Ползун: всё в th."""
    s = "L" if side < 0 else "R"
    if stump:  # культя ~45% бедра + кожаный отрез + кость (mutilation §7.3)
        end = tuple(Vector(hip) + (Vector(knee) - Vector(hip)) * 0.45)
        skin_end = tuple(Vector(end) + Vector((0, 0, -0.045)))
        parts = [
            tcyl(f"LegStump{s}", hip, end, 0.092, 0.070, M["pants"]),
            tcyl(f"LegStumpSkin{s}", end, skin_end, 0.068, 0.057, M["skin"]),
            disc(f"LegStumpBone{s}", tuple(Vector(skin_end) + Vector((0, 0, -0.005))),
                 0.023, 0.010, (0, 0, -1), M["bone"]),
        ]
        return parts, None
    th = [tcyl(f"Thigh{s}", hip, knee, 0.092, 0.067, M["pants"])]
    boot = tbox(f"Boot{s}", (ankle[0], ankle[1] - 0.055, 0.050),
                0.140, 0.320, 0.118, 0.300, 0.098, M["shoe"])
    sh = [tcyl(f"Shin{s}", knee, ankle, 0.063, 0.045, M["pants"]), boot]
    if merged:
        return th + sh, None
    return th, sh

# ------------------------------------------------------------------ торс стоячего (§2.2, §2.3, §2.5, §3)
def build_torso_standing(M, dx=0.0):
    skin = [
        tbox("Waist", (dx, 0, 1.10), 0.290, 0.200, 0.335, 0.220, 0.32, M["skin"]),
        tcyl("Neck", (dx, 0, 1.745), (dx, 0, 1.845), 0.049, 0.049, M["skin"]),
        # пятна распада — объёмом, только перед/бока (y <= -0.10: фронт -Y)
        blob("Decay1", (dx + 0.10, -0.150, 1.36), 0.092, (1, 0.42, 1), M["livor"]),
        blob("Decay2", (dx - 0.205, -0.030, 1.20), 0.088, (0.42, 1, 1), M["decay"]),
        blob("Decay3", (dx - 0.07, -0.135, 1.10), 0.085, (1, 0.42, 1), M["decay"]),
        # рана на шее справа (§3) + рёбра в разрыве рубашки (§2.5)
        blob("NeckWound", (dx + 0.052, -0.030, 1.775), 0.060, (0.6, 0.6, 1), M["blood"]),
    ]
    for i, dz in enumerate((1.285, 1.325, 1.365)):
        skin.append(tbox(f"Rib{i}", (dx + 0.01 * i, -0.163, dz),
                         0.108, 0.020, 0.108, 0.020, 0.013, M["bone"]))
    cloth = [
        tbox("Pelvis", (dx, 0, 0.97), 0.345, 0.225, 0.390, 0.250, 0.18, M["pants"]),
        tbox("Chest", (dx, 0, 1.40), 0.390, 0.240, 0.455, 0.260, 0.39, M["shirt"]),
        tbox("Jacket", (dx, 0, 1.28), 0.540, 0.325, 0.475, 0.280, 0.65, M["jacket"]),
        tbox("LapelL", (dx - 0.105, -0.152, 1.475), 0.095, 0.016, 0.080, 0.014, 0.27,
             M["jacket"], rot=(math.radians(-6), 0, math.radians(14))),
        tbox("LapelR", (dx + 0.105, -0.150, 1.475), 0.095, 0.016, 0.080, 0.014, 0.27,
             M["jacket"], rot=(math.radians(-4), 0, math.radians(-10))),
        tbox("ShirtTri", (dx, -0.158, 1.45), 0.170, 0.012, 0.130, 0.010, 0.235, M["shirt"]),
        tbox("Tie", (dx + 0.018, -0.168, 1.375), 0.034, 0.010, 0.028, 0.009, 0.19,
             M["tie"], rot=(math.radians(8), 0, 0)),
        tbox("Belt", (dx, 0, 0.935), 0.400, 0.260, 0.400, 0.260, 0.05, M["shoe"]),
        tbox("Hem", (dx + 0.17, -0.06, 0.905), 0.200, 0.015, 0.180, 0.013, 0.115,
             M["jacket"], rot=(0, 0, math.radians(6))),
    ]
    return skin, cloth

# ------------------------------------------------------------------ стоячие варианты
def build_standing(variant, missing_arm=None, missing_leg=None):
    """missing_arm: None|'L'|'both'; missing_leg: None|'L'."""
    clean_scene()
    M = materials()
    dx = 0.035 if missing_leg else 0.0  # опора на целую ногу: корпус над ней

    pivots = {
        "body": (dx, 0, 1.03), "head": (dx, 0, 1.80),
        "shL": (dx - 0.27, 0, 1.73), "shR": (dx + 0.27, 0, 1.73),
        "elL": (dx - 0.29, -0.36, 1.68), "elR": (dx + 0.29, -0.36, 1.68),
        "hipL": (-0.12, 0, 0.94), "hipR": (0.12, 0, 0.94),
        "kneeL": (-0.12, 0, 0.47), "kneeR": (0.12, 0, 0.47),
    }
    if missing_leg:  # руки-балансиры разведены шире (mutilation §1.2)
        pivots["shL"] = (dx - 0.30, 0, 1.73)
        pivots["shR"] = (dx + 0.30, 0, 1.73)
        pivots["elL"] = (dx - 0.36, -0.34, 1.68)
        pivots["elR"] = (dx + 0.36, -0.34, 1.68)
        pivots["hipR"] = (0.10, 0, 0.94)
        pivots["kneeR"] = (0.09, 0, 0.47)

    groups = {}   # mesh_name -> (parts, pivot_name)
    upper_parts = []

    skin, cloth = build_torso_standing(M, dx)
    groups["bodySkin"] = (skin, "body")
    groups["bodyCloth"] = (cloth, "body")
    upper_parts += skin + cloth

    hskin, hdetail = build_head(M, (dx, 0, 1.843), pivots["head"])
    groups["headSkin"] = (hskin, "head")
    groups["headDetail"] = (hdetail, "head")
    upper_parts += hskin + hdetail

    for side, sname in ((-1, "L"), (1, "R")):
        sh, el = pivots[f"sh{sname}"], pivots[f"el{sname}"]
        wr = (el[0] + 0.01 * side, -0.64, 1.64)
        if missing_leg:
            wr = (el[0] + 0.01 * side, -0.62, 1.64)
        is_stump = (missing_arm == "both" or missing_arm == sname)
        up, fo = build_arm(M, side, sh, el, wr, stump=is_stump)
        groups[f"armUp{sname}"] = (up, f"sh{sname}")
        upper_parts += up
        if fo is not None:
            groups[f"armFo{sname}"] = (fo, f"el{sname}")
            upper_parts += fo

    for side, sname in ((-1, "L"), (1, "R")):
        hip, knee = pivots[f"hip{sname}"], pivots[f"knee{sname}"]
        ankle = (knee[0], 0, 0.10)
        is_stump = (missing_leg == sname)
        th, sh = build_leg(M, side, hip, knee, ankle, stump=is_stump)
        groups[f"legTh{sname}"] = (th, f"hip{sname}")
        if sh is not None:
            groups[f"legSh{sname}"] = (sh, f"knee{sname}")

    if missing_arm == "L":
        # статичный крен body 3° в сторону отсутствующей руки (§2.6) — позой
        rotate_parts(upper_parts, pivots["body"], 'Y', -3.0)

    meshes = {}
    for name, (parts, pivot_name) in groups.items():
        meshes[name] = pivot_name
        join_group(parts, name, pivots[pivot_name])

    make_hierarchy(variant, pivots, PARENTS, meshes)
    return export_fbx(os.path.join(STAGE, f"{variant}.fbx"))

# ------------------------------------------------------------------ Ползун (§5)
def build_crawler():
    clean_scene()
    M = materials()
    pivots = {
        "body": (0, 0.05, 0.26), "head": (0, -0.40, 0.29),
        "shL": (-0.26, -0.28, 0.27), "shR": (0.26, -0.28, 0.27),
        "elL": (-0.31, -0.54, 0.12), "elR": (0.31, -0.54, 0.12),
        "hipL": (-0.11, 0.38, 0.15), "hipR": (0.11, 0.38, 0.15),
        "kneeL": (-0.12, 0.66, 0.09), "kneeR": (0.12, 0.66, 0.09),
    }
    groups = {}
    # торс-клин: задний шире/выше, передний уже и ниже; голова ниже плеч
    cloth = [
        tbox("TorsoRear", (0, 0.20, 0.26), 0.50, 0.55, 0.46, 0.50, 0.26, M["shirt"]),
        tbox("PelvisC", (0, 0.44, 0.22), 0.42, 0.24, 0.40, 0.22, 0.22, M["pants"]),
        tbox("FlapL", (-0.21, 0.22, 0.375), 0.30, 0.32, 0.28, 0.30, 0.02,
             M["shirt"], rot=(0, 0, math.radians(12))),
        tbox("FlapR", (0.21, 0.22, 0.375), 0.30, 0.32, 0.28, 0.30, 0.02,
             M["shirt"], rot=(0, 0, math.radians(-12))),
    ]
    skin = [
        tbox("TorsoFront", (0, -0.16, 0.235), 0.40, 0.30, 0.44, 0.32, 0.24, M["skin"]),
        blob("BackAbrasion", (0, 0.22, 0.395), 0.09, (1, 1, 0.3), M["scar"]),
        blob("DecayC", (0.20, -0.05, 0.30), 0.07, (0.4, 1, 1), M["decay"]),
    ]
    groups["bodyCloth"] = (cloth, "body")
    groups["bodySkin"] = (skin, "body")

    hskin, hdetail = build_head(M, (0, -0.50, 0.29), pivots["head"], detail_mouth=True)
    # голова ползуна меньше/короче базы: перемасштаб частей вокруг пивота
    rotate_parts(hskin + hdetail, pivots["head"], 'X', 20.0)  # наклон вперёд-вниз 20°
    groups["headSkin"] = (hskin, "head")
    groups["headDetail"] = (hdetail, "head")

    for side, sname in ((-1, "L"), (1, "R")):
        sh, el = pivots[f"sh{sname}"], pivots[f"el{sname}"]
        wr = (el[0] + 0.01 * side, -0.78, 0.05)
        up = [tcyl(f"CArmUp{sname}", sh, el, 0.056, 0.048, M["skin"]),
              tcyl(f"CSleeve{sname}", sh, tuple(Vector(sh) + (Vector(el) - Vector(sh)) * 0.8),
                   0.067, 0.059, M["jacket"])]
        fo = [tcyl(f"CArmFo{sname}", el, wr, 0.048, 0.039, M["skin"]),
              blob(f"ElbowScab{sname}", (el[0], el[1], el[2] + 0.045), 0.045,
                   (1, 1, 0.5), M["scar"]),
              tbox(f"CHand{sname}", (wr[0], wr[1] - 0.07, 0.035),
                   0.080, 0.20, 0.075, 0.19, 0.025, M["skin"])]
        groups[f"armUp{sname}"] = (up, f"sh{sname}")
        groups[f"armFo{sname}"] = (fo, f"el{sname}")

    for side, sname in ((-1, "L"), (1, "R")):
        hip, knee = pivots[f"hip{sname}"], pivots[f"knee{sname}"]
        ankle = (knee[0], 0.88, 0.07)
        th, _ = build_leg(M, side, hip, knee, ankle, merged=True)
        # у ползуна ботинок смотрит назад (+Y): build_leg ставит носок на -Y —
        # заменяем ботинок своим, повёрнутым на 180° (объект удаляем из сцены)
        boots = [p for p in th if p.name.startswith("Boot")]
        th = [p for p in th if not p.name.startswith("Boot")]
        for b in boots:
            bpy.data.objects.remove(b, do_unlink=True)
        th.append(tbox(f"CBoot{sname}", (knee[0], 0.92, 0.05),
                       0.118, 0.30, 0.140, 0.32, 0.098, M["shoe"]))
        groups[f"legTh{sname}"] = (th, f"hip{sname}")

    meshes = {}
    for name, (parts, pivot_name) in groups.items():
        meshes[name] = pivot_name
        join_group(parts, name, pivots[pivot_name])

    make_hierarchy("ZombieCrawler", pivots, PARENTS, meshes)
    return export_fbx(os.path.join(STAGE, "ZombieCrawler.fbx"))

# ------------------------------------------------------------------ main
def build_all():
    os.makedirs(STAGE, exist_ok=True)
    results = {}
    results["ZombieBase"] = build_standing("ZombieBase")
    results["ZombieOneArm"] = build_standing("ZombieOneArm", missing_arm="L")
    results["ZombieNoArms"] = build_standing("ZombieNoArms", missing_arm="both")
    results["ZombieOneLeg"] = build_standing("ZombieOneLeg", missing_leg="L")
    results["ZombieCrawler"] = build_crawler()
    for k, (meshes, tris) in results.items():
        print(f"[LF-ZOMBIE] {k}: meshes={meshes} tris={tris}")
    return results


if __name__ == "__main__":
    build_all()
