# -*- coding: utf-8 -*-
"""
Герой v3 — Егор Савин, 41 год, инструктор и оружейник учебного центра.
Рост тела РОВНО 1,80 м (макушка головы-яйца; кепка выше, до ~1,875 — по спеке).

Источники геометрии: hero-model-final.md (ПРИОРИТЕТ, ведомость мешей §4.2/§4.3,
пивоты §2, пропорции §1/§3) + hero-final-design.md (drag handle §3.1, клипса
рации §3.1, овальные чашки наушников §4, клапан подсумка §3.2, пряжка §3.3).

Конвенция v3 (НЕ спековая +Z/Y-up): метры; персонаж ЛИЦОМ К -Y, Z — вверх.
Перевод спековых координат (x; высота h; вперёд z) -> Blender (x, -z, h):
правая сторона героя = +X, спина = +Y (к камере рендера спереди-сзади наоборот:
front-камера рендера смотрит с -Y, т.е. видит лицо; спина видна в _34/_side).

Пивоты суставов = origin'ы именованных мешей; внутри пивот-группы статичные
примитивы одного материала слиты в один меш (правило §4.1 финальной спеки).
Итоговая ведомость: 22 меша (как §4.3: голень и ботинок — разные материалы).

Сокеты: hero-спеки имён SK_*/Socket_* НЕ задают; точка оружия — Empty
`gunHolder` в группе body на (0.03; h=1.36; fwd=0.34) — имя не переименовано.

Запуск: blender -b --python build_hero.py
Экспорт: ТОЛЬКО modelling-v3/stage/Hero.fbx
"""
import os
import sys
import math

sys.path.append(os.path.dirname(os.path.abspath(__file__)))
from lf_common import *  # noqa
import bpy

# Экспорт: штатно ../Models; сборка волны v3 шла в стейджинг через LF_OUT_DIR.
OUT = (os.path.join(os.environ["LF_OUT_DIR"], "Hero.fbx") if os.environ.get("LF_OUT_DIR")
       else os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "Models", "Hero.fbx"))


# ---------------------------------------------------------------- перевод спек
def P(x, fwd, h):
    """Спековые (x, вперёд, высота) -> Blender (x, -fwd, h)."""
    return (x, -fwd, h)


def S(sx, fwd, h):
    """Спековые размеры (ширина, глубина, высота) -> Blender dimensions."""
    return (sx, fwd, h)


# ---------------------------------------------------------------- материалы
def materials():
    return {
        "cloth":   hexmat("Hero_Cloth",   "#4A5238", metallic=0.0, roughness=0.85),
        "vest":    hexmat("Hero_Vest",    "#2E3325", metallic=0.0, roughness=0.85),
        "skin":    hexmat("Hero_Skin",    "#C68863", metallic=0.0, roughness=0.65),
        "cap":     hexmat("Hero_Cap",     "#50583C", metallic=0.0, roughness=0.85),
        "glove":   hexmat("Hero_Glove",   "#26241F", metallic=0.0, roughness=0.8),
        "boot":    hexmat("Hero_Boot",    "#2B2118", metallic=0.0, roughness=0.75),
        "gear":    hexmat("Hero_Gear",    "#23261D", metallic=0.0, roughness=0.85),
        "dark":    hexmat("Hero_Dark",    "#17181A", metallic=0.1, roughness=0.5),
        "chevron": hexmat("Hero_Chevron", "#6B6A4E", metallic=0.0, roughness=0.8),
        "shadow":  hexmat("Hero_Shadow",  "#101216", metallic=0.0, roughness=1.0),
    }


# ---------------------------------------------------------------- примитивы
def sbox(name, size_spec, centre_spec, material, bevel=0.0, rot=(0, 0, 0)):
    """Бокс по спековым размеру/центру. rot — Euler Blender (радианы)."""
    o = box(name, S(*size_spec), P(*centre_spec), material, bevel=bevel, rot=rot)
    if bevel > 0:
        o.modifiers["Bevel"].segments = 1
    return o


def taper(name, pivot, length, r_top, r_bottom, material, vertices=8):
    """Таперный сегмент конечности ВНИЗ от пивота (конус, origin потом в пивот)."""
    bpy.ops.mesh.primitive_cone_add(
        vertices=vertices, radius1=r_bottom, radius2=r_top, depth=length,
        location=(pivot[0], pivot[1], pivot[2] - length / 2))
    o = bpy.context.active_object
    o.name = name
    assign(o, material)
    shade_smooth(o)
    return o


def vcyl(name, centre, radius, height, material, vertices=12):
    """Вертикальный цилиндр (ось Z Blender = высота)."""
    return cyl_between(name, (centre[0], centre[1], centre[2] - height / 2),
                       (centre[0], centre[1], centre[2] + height / 2),
                       radius, material, vertices=vertices)


def merge_group(objs, name, pivot):
    """Слияние статичных примитивов одной пивот-группы в один меш;
    origin результата = пивот группы. Bevel-модификаторы применяются до слияния."""
    for o in objs:
        bpy.ops.object.select_all(action='DESELECT')
        o.select_set(True)
        bpy.context.view_layer.objects.active = o
        for m in list(o.modifiers):
            if m.type == 'BEVEL':
                bpy.ops.object.modifier_apply(modifier=m.name)
    bpy.ops.object.select_all(action='DESELECT')
    for o in objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    bpy.ops.object.join()
    joined = bpy.context.active_object
    joined.name = name
    set_pivot(joined, pivot)
    return joined


def parent_keep(obj, parent):
    bpy.context.view_layer.update()
    obj.parent = parent
    obj.matrix_parent_inverse = parent.matrix_world.inverted()
    bpy.context.view_layer.update()


def apply_rot_scale(o):
    bpy.ops.object.select_all(action='DESELECT')
    o.select_set(True)
    bpy.context.view_layer.objects.active = o
    bpy.ops.object.transform_apply(location=False, rotation=True, scale=True)
    return o


# ---------------------------------------------------------------- сборка
def build():
    clean_scene()
    M = materials()

    BODY_P = (0, 0, 0.92)          # пивот body (таз)
    HEAD_P = (0, 0, 1.55)          # пивот шеи

    # ---------- shadowPad (root) ----------
    bpy.ops.mesh.primitive_circle_add(vertices=16, radius=0.55,
                                      fill_type='NGON', location=(0, 0, 0.003))
    shadow = bpy.context.active_object
    shadow.name = "shadowPad"
    assign(shadow, M["shadow"])

    # ---------- BODY: cloth (таз + талия + воротник-стойка) ----------
    pelvis = sbox("Pelvis", (0.36, 0.23, 0.20), (0, 0, 0.93), M["cloth"])
    waist = sbox("Waist", (0.33, 0.21, 0.24), (0, 0, 1.10), M["cloth"])
    collar = vcyl("Collar", (0, 0, 1.52), 0.105, 0.05, M["cloth"], vertices=12)
    body_cloth = merge_group([pelvis, waist, collar], "Body_Cloth", BODY_P)

    # ---------- BODY: vest (грудь, пластины, связки, стропы MOLLE, ЛЯМКИ, drag handle)
    vest_parts = [
        sbox("Chest", (0.44, 0.25, 0.30), (0, 0, 1.33), M["vest"], bevel=0.004),
        sbox("PlateFront", (0.46, 0.03, 0.34), (0, 0.125, 1.34), M["vest"], bevel=0.004),
        sbox("PlateBack", (0.46, 0.03, 0.34), (0, -0.125, 1.34), M["vest"], bevel=0.004),
        sbox("LinkL", (0.03, 0.22, 0.30), (-0.225, 0, 1.33), M["vest"]),
        sbox("LinkR", (0.03, 0.22, 0.30), (0.225, 0, 1.33), M["vest"]),
        # MOLLE на спине (спековый z=-0.145 -> Blender y=+0.145)
        sbox("MolleTop", (0.40, 0.012, 0.045), (0, -0.145, 1.46), M["vest"]),
        sbox("MolleLow", (0.40, 0.012, 0.045), (0, -0.145, 1.30), M["vest"]),
        sbox("MolleVert", (0.05, 0.012, 0.36), (0, -0.145, 1.38), M["vest"]),
        # ЛЯМКИ через плечи (они же лямки ранцев «Мороза»/«Ржавчины»):
        # ширина 0.07, толщина 0.025, длина (спереди-назад) 0.36, центры x=±0.14,
        # верх на высоте 1.50 — связывают переднюю и заднюю пластины.
        sbox("StrapL", (0.07, 0.36, 0.025), (-0.14, 0, 1.50), M["vest"]),
        sbox("StrapR", (0.07, 0.36, 0.025), (0.14, 0, 1.50), M["vest"]),
        # Эвакуационная петля drag handle (hero-final-design §3.1)
        sbox("DragHandle", (0.16, 0.05, 0.03), (0, -0.15, 1.50), M["vest"]),
    ]
    body_vest = merge_group(vest_parts, "Body_Vest", BODY_P)

    # ---------- BODY: gear (ремень+пряжка, подсумок+клапан, фляга, клипса рации)
    flask = cyl_between("Flask", (-0.21, 0.15, 1.13), (-0.05, 0.15, 1.13),
                        0.045, M["gear"], vertices=12)
    gear_parts = [
        sbox("Belt", (0.37, 0.24, 0.05), (0, 0, 1.00), M["gear"]),
        sbox("Buckle", (0.05, 0.01, 0.035), (0, -0.125, 1.00), M["gear"]),
        sbox("Pouch", (0.14, 0.06, 0.18), (0.12, -0.16, 1.26), M["gear"]),
        sbox("PouchFlap", (0.14, 0.065, 0.02), (0.12, -0.165, 1.36), M["gear"]),
        # клипса рации на ЛЕВОЙ лямке спереди у ключицы (final-design §3.1)
        sbox("RadioClip", (0.03, 0.02, 0.045), (-0.14, 0.14, 1.44), M["gear"]),
        flask,
    ]
    body_gear = merge_group(gear_parts, "Body_Gear", BODY_P)

    # ---------- BODY: шеврон-плашка (velcro panel, без букв — рисунок текстурой)
    chevron = sbox("Chevron", (0.10, 0.005, 0.12), (0, -0.152, 1.40), M["chevron"])
    set_pivot(chevron, BODY_P)
    chevron.name = "Body_Chevron"

    # ---------- HEAD: skin (шея, голова-яйцо, нос, надбровие, уши) ----------
    neck = vcyl("Neck", (0, 0, 1.52), 0.05, 0.10, M["skin"], vertices=10)
    bpy.ops.mesh.primitive_uv_sphere_add(segments=12, ring_count=10, radius=0.12,
                                         location=(0, 0, 1.68))
    egg = bpy.context.active_object
    egg.name = "HeadEgg"
    egg.scale = (0.63, 0.72, 1.0)   # габарит 0.15 x 0.175 x 0.24, верх РОВНО 1.80
    apply_rot_scale(egg)
    assign(egg, M["skin"])
    shade_smooth(egg)
    head_skin_parts = [
        neck, egg,
        sbox("Nose", (0.02, 0.025, 0.045), (0, 0.085, 1.66), M["skin"]),
        sbox("Brow", (0.13, 0.01, 0.02), (0, 0.078, 1.71), M["skin"]),
        sbox("EarL", (0.015, 0.03, 0.05), (-0.078, 0, 1.68), M["skin"]),
        sbox("EarR", (0.015, 0.03, 0.05), (0.078, 0, 1.68), M["skin"]),
    ]
    head_skin = merge_group(head_skin_parts, "Head_Skin", HEAD_P)
    parent_keep(head_skin, body_cloth)

    # ---------- HEAD: dark (глаза, овальные чашки наушников, колёсико, оголовье)
    dark_parts = [
        sbox("EyeL", (0.022, 0.006, 0.012), (-0.032, 0.082, 1.68), M["dark"]),
        sbox("EyeR", (0.022, 0.006, 0.012), (0.032, 0.082, 1.68), M["dark"]),
    ]
    for side, nm in ((-1, "CupL"), (1, "CupR")):
        # низкопрофильная ОВАЛЬНАЯ чашка: цилиндр ось X, scale -> овал по вертикали
        bpy.ops.mesh.primitive_cylinder_add(
            vertices=10, radius=0.042, depth=0.028,
            location=(0.085 * side, 0, 1.696),
            rotation=(0, math.radians(90), 0))
        cup = bpy.context.active_object
        cup.name = nm
        cup.scale = (1.25, 1.0, 1.0)  # local X после RotY90 = мировой Z: овал выше
        apply_rot_scale(cup)
        assign(cup, M["dark"])
        shade_smooth(cup)
        dark_parts.append(cup)
    # колёсико громкости на левой чашке (final-design §4)
    knob = cyl_between("VolumeKnob", (-0.102, 0, 1.68), (-0.096, 0, 1.68),
                       0.010, M["dark"], vertices=8)
    dark_parts.append(knob)
    # оголовье: 3 плоских бокса дугой над тульей, средний толще (подушка)
    for i, adeg in enumerate((-30, 0, 30)):
        a = math.radians(adeg)
        thick = 0.016 if i == 1 else 0.012
        band = sbox(f"Band_{i}", (0.035, 0.09, thick),
                    (0.095 * math.sin(a), 0, 1.765 + 0.095 * math.cos(a)),
                    M["dark"], rot=(0, -a, 0))
        dark_parts.append(band)
    head_dark = merge_group(dark_parts, "Head_Dark", HEAD_P)
    parent_keep(head_dark, body_cloth)

    # ---------- HEAD: cap (тулья + козырёк) ----------
    # Тулья: центр спеки 1.83 при голове-яйце даёт висящую в воздухе кепку
    # (яйцо на высоте 1.785 уже в 2 раза уже тульи) — посадка по голове
    # (rebuild B3): центр 1.815, лёгкий тапер конусом 0.090 -> 0.083.
    bpy.ops.mesh.primitive_cone_add(vertices=12, radius1=0.090, radius2=0.083,
                                    depth=0.09, location=(0, 0, 1.815))
    crown = bpy.context.active_object
    crown.name = "CapCrown"
    assign(crown, M["cap"])
    shade_smooth(crown)
    visor = sbox("CapVisor", (0.13, 0.09, 0.012), (0, 0.105, 1.775), M["cap"],
                 rot=(math.radians(8), 0, 0))  # носок козырька вниз на 8°
    head_cap = merge_group([crown, visor], "Head_Cap", HEAD_P)
    parent_keep(head_cap, body_cloth)

    # ---------- РУКИ (нейтральная стойка: сегменты вниз от пивотов) ----------
    arm_meshes = {}
    for side, tag in ((-1, "L"), (1, "R")):
        sh_p = (0.235 * side, 0, 1.47)
        el_p = (0.235 * side, 0, 1.17)
        hand_p = (0.235 * side, 0, 0.91)
        fing_p = (0.235 * side, 0, 0.81)
        upper = taper(f"UpperArm{tag}", sh_p, 0.30, 0.058, 0.046, M["cloth"])
        set_pivot(upper, sh_p); upper.name = f"Sh{tag}_UpperArm"
        fore = taper(f"Forearm{tag}", el_p, 0.26, 0.046, 0.037, M["cloth"])
        set_pivot(fore, el_p); fore.name = f"El{tag}_Forearm"
        palm = sbox(f"Palm{tag}", (0.085, 0.032, 0.10), (0.235 * side, 0, 0.86),
                    M["glove"])
        set_pivot(palm, hand_p); palm.name = f"Hand{tag}_Palm"
        fing = sbox(f"Fingers{tag}", (0.078, 0.028, 0.09), (0.235 * side, 0, 0.765),
                    M["glove"])
        set_pivot(fing, fing_p); fing.name = f"Fingers{tag}"
        parent_keep(fing, palm)
        parent_keep(palm, fore)
        parent_keep(fore, upper)
        parent_keep(upper, body_cloth)
        arm_meshes[tag] = upper

    # ---------- НОГИ ----------
    for side, tag in ((-1, "L"), (1, "R")):
        hip_p = (0.11 * side, 0, 0.90)
        knee_p = (0.11 * side, 0, 0.42)
        thigh = taper(f"Thigh{tag}", hip_p, 0.48, 0.085, 0.062, M["cloth"])
        set_pivot(thigh, hip_p); thigh.name = f"Hip{tag}_Thigh"
        shin = taper(f"Shin{tag}", knee_p, 0.36, 0.060, 0.042, M["cloth"])
        set_pivot(shin, knee_p); shin.name = f"Knee{tag}_Shin"
        boot_parts = [
            sbox(f"BootBase{tag}", (0.085, 0.26, 0.07), (0.11 * side, 0.04, 0.045),
                 M["boot"]),
            sbox(f"BootHeel{tag}", (0.08, 0.07, 0.04), (0.11 * side, -0.07, 0.02),
                 M["boot"]),
            sbox(f"BootToe{tag}", (0.08, 0.09, 0.05), (0.11 * side, 0.16, 0.036),
                 M["boot"], rot=(math.radians(-15), 0, 0)),
        ]
        for b in boot_parts:
            if "Bevel" in b.modifiers:
                b.modifiers["Bevel"].segments = 1
        boot = merge_group(boot_parts, f"Knee{tag}_Boot", knee_p)
        parent_keep(shin, thigh)
        parent_keep(boot, thigh)

    # ---------- корень и сокет оружия ----------
    root = root_and_parent("Hero")
    # gunHolder: позиция спеки в группе body (x 0.03; высота 1.36; вперёд 0.34)
    empty("gunHolder", P(0.03, 0.34, 1.36), parent=body_cloth, size=0.06)
    return export_fbx(os.path.abspath(OUT))


if __name__ == "__main__":
    build()
