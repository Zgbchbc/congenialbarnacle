# -*- coding: utf-8 -*-
"""
«Толстяк» v3 — две модели: ZombieFatty (рядовой) и ZombieFattyGiant (гигант потока).

Канон: comparer-1-reference-match.md §3 (С-1…С-4) — отменяет старые цифры
models-zombies-rebuild.md §4; конструкция — §4 той же спеки.
Фото: references/v3/fatty/ (профиль живота, фронтальные пропорции, бюст зомби).

Жёсткие цифры сравнивателя:
  Рядовой: рост ~1,85; торс 0,85–0,95; живот r 0,36–0,40, передняя кромка
           +0,62–0,68 вперёд от оси; центр живота z≈0,88–0,92, вертикаль ~1,0.
  Гигант:  рост 1,95–2,10; торс 1,15–1,30; живот r 0,48–0,55, кромка +0,80–0,90.
  Живот — отдельный меш ГОЛОЙ КОЖИ строго впереди торса, свисает «фартуком»,
  низ перекрывает верх штанов; фартучная складка — отдельной геометрией;
  рубашка заканчивается геометрической кромкой ВЫШЕ живота.
  Голова обычного размера (0,23–0,25), НЕ масштабируется с телом, утоплена
  (шея ≤0,03), двойной подбородок — отдельным blob-мешем. Лысая.
  Персонаж лицом к -Y (Blender), Z — вверх; «вперёд» ниже = -Y.

Запуск: blender -b -P build_fatty.py   (экспорт — только в modelling-v3/stage/)
"""
import math
import os
import sys

sys.path.append(os.path.dirname(os.path.abspath(__file__)))
from lf_common import *  # noqa
from lf_common import mat as _mat  # noqa

# Экспорт: штатно ../Models; сборка волны v3 шла в стейджинг через LF_OUT_DIR.
STAGE = (os.path.abspath(os.environ["LF_OUT_DIR"]) if os.environ.get("LF_OUT_DIR")
         else os.path.abspath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "Models")))


# ------------------------------------------------------------------ хелперы
def sphere(name, loc, radii, material, seg=12, rings=9):
    """Низкосегментная UV-сфера с неравномерным масштабом (radii = полуоси)."""
    bpy.ops.mesh.primitive_uv_sphere_add(
        segments=seg, ring_count=rings, radius=1.0, location=loc)
    o = bpy.context.active_object
    o.name = name
    o.scale = radii
    bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
    assign(o, material)
    shade_smooth(o)
    return o


def tapered_limb(name, p_top, p_bottom, r_top, r_bottom, material, verts=10):
    """Усечённый конус между двумя точками: r_top у p_top, r_bottom у p_bottom."""
    p1, p2 = Vector(p_top), Vector(p_bottom)
    mid = (p1 + p2) / 2
    depth = (p2 - p1).length
    bpy.ops.mesh.primitive_cone_add(
        vertices=verts, radius1=r_top, radius2=r_bottom,
        depth=depth, location=mid)
    o = bpy.context.active_object
    o.name = name
    direction = (p2 - p1).normalized()
    o.rotation_mode = 'QUATERNION'
    # +Z конуса (radius2, низ в локальных) направляем от p_top к p_bottom:
    # cone_add: radius1 снизу (-Z), radius2 сверху (+Z) -> +Z должен смотреть в p_bottom
    o.rotation_quaternion = Vector((0, 0, 1)).rotation_difference(direction)
    assign(o, material)
    shade_smooth(o)
    return o


def join_into(main, extra):
    bpy.ops.object.select_all(action='DESELECT')
    main.select_set(True)
    extra.select_set(True)
    bpy.context.view_layer.objects.active = main
    bpy.ops.object.join()
    return main


# ------------------------------------------------------------------ сборка
def build_fatty(root_name, P):
    clean_scene()
    skin = hexmat("Fatty_Skin", "#A9A695", roughness=0.75)        # бледно-серая кожа
    skin_dark = hexmat("Fatty_SkinShadow", "#847F6E", roughness=0.85)
    shirt = hexmat("Fatty_Shirt", "#8F887A", roughness=0.9)       # грязная светлая рубашка
    pants = hexmat("Fatty_Pants", "#33302B", roughness=0.95)      # обычные тёмные штаны
    shoe = hexmat("Fatty_Shoe", "#4A4238", roughness=0.9)

    H = P["height"]
    tw = P["torso_w"]            # ширина торса
    br = P["belly_r"]            # радиус живота
    belly_front = P["belly_front"]
    belly_cz = P["belly_cz"]
    belly_cy = -(belly_front - br)   # центр живота по Y (вперёд = -Y)

    # --- Торс: единая масса грудь+плечи, талии НЕТ (рубашка натянута) ---
    torso_cz = belly_cz + P["torso_dz"]
    body = sphere("Body", (0, 0.02, torso_cz),
                  (tw / 2, P["torso_depth"] / 2, P["torso_h"] / 2),
                  shirt, seg=14, rings=10)

    # --- Таз / верх штанов (штаны сидят низко, под животом) ---
    pelvis = sphere("Pelvis", (0, 0.01, P["pelvis_cz"]),
                    (P["pelvis_w"] / 2, P["pelvis_depth"] / 2, P["pelvis_h"] / 2),
                    pants, seg=12, rings=8)

    # --- Живот: ОТДЕЛЬНЫЙ меш, голая кожа, свисает фартуком ---
    # вертикаль НЕ сплющивать (scale z = 1.0); ширина 0,75–0,85 ширины торса
    belly = sphere("Belly", (0, belly_cy, belly_cz),
                   (br * 1.02, br, br), skin, seg=10, rings=8)

    # --- Фартучная складка: ОТДЕЛЬНАЯ геометрия (тор-сегмент под животом) ---
    # Тор утоплен в живот/таз: наружу выходит только передняя дуга у низа живота,
    # боковые точки кольца остаются внутри силуэта таза.
    fold_z = belly_cz - br * 0.78
    dz = fold_z - belly_cz
    horiz = math.sqrt(max(br * br - dz * dz, 0.001))
    fold = torus("BellyFold", (0, belly_cy - 0.03, fold_z),
                 horiz * 0.86, P["fold_minor"], skin_dark,
                 major_segments=16, minor_segments=5)
    fold.scale = (1.0, 1.0, 0.5)
    bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)

    # --- Кромка рубашки ВЫШЕ живота: короткая полоса по низу груди ---
    # Радиус полосы = сечение торса-сферы на её высоте (не шире торса).
    edge_cz = belly_cz + br - 0.03
    t = (edge_cz - torso_cz) / (P["torso_h"] / 2)
    cross = math.sqrt(max(1.0 - t * t, 0.05))
    bpy.ops.mesh.primitive_cylinder_add(
        vertices=16, radius=0.40, depth=0.09, location=(0, 0.0, edge_cz))
    edge = bpy.context.active_object
    edge.name = "ShirtEdge"
    edge.scale = ((tw / 2 * cross * 1.01) / 0.40,
                  (P["torso_depth"] / 2 * cross * 1.01) / 0.40, 1.0)
    bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
    assign(edge, shirt)
    shade_smooth(edge)

    # --- Голова: ОБЫЧНОГО размера, утоплена (шеи почти нет), лысая ---
    head_r = 0.12
    head_cz = H - head_r * 1.02
    head = sphere("Head", (0, -0.01, head_cz),
                  (head_r * 0.85, head_r * 0.80, head_r * 1.02),
                  skin, seg=12, rings=9)
    set_pivot(head, (0, -0.01, head_cz - head_r * 0.85))  # пивот в «шее»

    # --- Двойной подбородок: отдельный blob под челюстью (перекрыт головой) ---
    chin = sphere("Chin", (0, -0.045, head_cz - head_r * 0.70),
                  (0.072, 0.062, 0.050), skin, seg=8, rings=6)
    set_pivot(chin, (0, -0.01, head_cz - head_r * 0.85))

    # --- Руки: толстые, висят вдоль живота, развод 6–10°, пивот в плече ---
    for side, sgn in (("L", -1), ("R", 1)):
        sh_x = sgn * (tw / 2 - 0.03)
        sh = (sh_x, -0.02, P["shoulder_cz"])
        hand = (sh_x + sgn * P["arm_spread"], -0.13, P["shoulder_cz"] - P["arm_len"])
        arm = tapered_limb(f"Arm{side}", sh, hand,
                           P["arm_r"], P["arm_r"] * 0.72, skin, verts=10)
        palm = box(f"Hand{side}", (0.095, 0.05, 0.21),
                   (hand[0], hand[1], hand[2] - 0.07), skin, bevel=0.0)
        arm = join_into(arm, palm)
        arm.name = f"Arm{side}"
        set_pivot(arm, sh)

    # --- Ноги: толстые, штаны; ступни крупные; пивот в бедре ---
    for side, sgn in (("L", -1), ("R", 1)):
        hip = (sgn * P["hip_x"], 0.0, P["hip_cz"])
        ankle = (sgn * P["ankle_x"], -0.01, 0.10)
        leg = tapered_limb(f"Leg{side}", hip, ankle,
                           P["leg_r"], P["leg_r"] * 0.62, pants, verts=10)
        foot = box(f"Foot{side}", (0.15, 0.28, 0.085),
                   (ankle[0], -0.085, 0.043), shoe, bevel=0.0)
        leg = join_into(leg, foot)
        leg.name = f"Leg{side}"
        set_pivot(leg, hip)

    root_and_parent(root_name)
    out = os.path.join(STAGE, root_name + ".fbx")
    return export_fbx(out)


# Рядовой: рост 1,85, торс 0,90, живот r=0,38, кромка +0,65, центр живота 0,90
FATTY = dict(
    height=1.85, torso_w=0.90, torso_depth=0.54, torso_h=0.80, torso_dz=0.34,
    belly_r=0.38, belly_front=0.65, belly_cz=0.90,
    pelvis_w=0.72, pelvis_depth=0.46, pelvis_h=0.40, pelvis_cz=0.74,
    fold_minor=0.032,
    shoulder_cz=1.52, arm_len=0.60, arm_r=0.082, arm_spread=0.09,
    hip_x=0.17, hip_cz=0.74, ankle_x=0.20, leg_r=0.135,
)

# Гигант: рост 2,02, торс 1,22, живот r=0.51, кромка +0,85, голова та же
FATTY_GIANT = dict(
    height=2.02, torso_w=1.22, torso_depth=0.72, torso_h=0.88, torso_dz=0.38,
    belly_r=0.51, belly_front=0.85, belly_cz=0.98,
    pelvis_w=0.94, pelvis_depth=0.60, pelvis_h=0.44, pelvis_cz=0.80,
    fold_minor=0.042,
    shoulder_cz=1.66, arm_len=0.66, arm_r=0.10, arm_spread=0.11,
    hip_x=0.23, hip_cz=0.80, ankle_x=0.27, leg_r=0.17,
)


def build():
    os.makedirs(STAGE, exist_ok=True)
    r1 = build_fatty("ZombieFatty", FATTY)
    print(f"[LF] ZombieFatty meshes={r1[0]} tris={r1[1]}")
    r2 = build_fatty("ZombieFattyGiant", FATTY_GIANT)
    print(f"[LF] ZombieFattyGiant meshes={r2[0]} tris={r2[1]}")
    return r1, r2


if __name__ == "__main__":
    build()
