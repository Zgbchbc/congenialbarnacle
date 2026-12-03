# -*- coding: utf-8 -*-
"""
Арбалет «Тихий зуб» — рекурсивный Barnett (unity-weapons-firearms.md §7).
Заказное моделирование: блоков/эксцентриков НЕТ; плечи — рекурсив S-профилем
в плане (сегмент 1: +20°, сегмент 2: ещё +25°); тетива — ДВА отдельных меша
на пивотах у концов плеч, никогда не одним прямым мешем.
Запуск: blender -b -P build_crossbow.py
"""
import math
import os
import sys

sys.path.append(os.path.dirname(os.path.abspath(__file__)))
from lf_common import *  # noqa

OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "Models", "Crossbow.fbx")

UP_LIMB = 0.03   # высота плеч над origin


def P(x, f, up=UP_LIMB):
    """План-точка: x — вбок, f — вперёд от origin."""
    return (x, -f, up)


def build():
    clean_scene()
    wood = hexmat("Bow_DarkWood", "#3A2A1E", metallic=0.0, roughness=0.65)
    steel = hexmat("Bow_Steel", "#6A6E72", metallic=0.8, roughness=0.35)
    burgundy = hexmat("Bow_Burgundy", "#8A2A36", metallic=0.1, roughness=0.6)
    dark = hexmat("Bow_DarkMetal", "#33322E", metallic=0.6, roughness=0.45)

    # Ложе 0,80 м: от приклада f=-0,35 до носа f=+0,45
    box("Stock", (0.05, 0.80, 0.055), P(0, 0.05, 0), wood, bevel=0.008)
    # Приклад-утолщение сзади
    box("Butt", (0.055, 0.22, 0.13), P(0, -0.26, -0.03), wood, bevel=0.012)
    # Направляющая сверху
    box("Rail", (0.02, 0.62, 0.012), P(0, 0.14, 0.036), dark, bevel=0.002)
    # Рукоять под замком
    box("Grip", (0.03, 0.10, 0.03), P(0, -0.02, -0.07), dark, bevel=0.006)
    # Прицел-планка (не кольцо — по спеке)
    box("SightBar", (0.008, 0.16, 0.02), P(0, -0.12, 0.055), dark, bevel=0.002)

    # Плечи: S-профиль в плане. Сегмент 1 под +20° к поперечной оси, сегмент 2 — +45°.
    tips = {}
    for side, s in (("L", -1), ("R", 1)):
        base = P(0.03 * s, 0.40)
        a1 = math.radians(20)
        mid = P(s * (0.03 + 0.24 * math.cos(a1)), 0.40 + 0.24 * math.sin(a1))
        a2 = math.radians(45)
        tip = P(s * (abs(mid[0]) + 0.25 * math.cos(a2)), 0.40 + 0.24 * math.sin(a1) + 0.25 * math.sin(a2))
        # tip в координатах плана: пересчёт f из blender-y
        tip_f = -tip[1]
        tip = (s * 0.403, tip[1], UP_LIMB)
        tips[side] = tip
        cyl_between(f"Limb_{side}1", base, mid, 0.015, steel, vertices=24)
        seg2 = cyl_between(f"Moving_Limb_{side}2", mid, tip, 0.012, steel, vertices=24)
        set_pivot(seg2, mid)  # догнутие выстрела — поворот сегмента 2 на 3-4°

    # Тетива: две ветви отдельными мешами, пивоты у концов плеч.
    # В покое — почти прямая, лёгкая V к центру f=0,60.
    string_center = P(0, 0.60)
    for side in ("L", "R"):
        st = cyl_between(f"Moving_String_{side}", tips[side], string_center,
                         0.0028, burgundy, vertices=10)
        set_pivot(st, tips[side])

    # Замок-фиксатор (микродвижение)
    lock = box("Moving_Lock", (0.024, 0.03, 0.02), P(0, 0.02, 0.045), dark, bevel=0.002)
    set_pivot(lock, P(0, 0.02, 0.036))

    # Стремя-петля у дула (точка упора при взводе)
    torus("Stirrup", P(0, 0.47, -0.045), 0.045, 0.006, steel, rot=(0, 0, 0))

    root = root_and_parent("Crossbow")
    empty("SK_Muzzle", P(0, 0.50, 0.036), parent=root)       # конец направляющей
    empty("SK_Bolt", P(0, 0.35, 0.045), parent=root)         # болт на направляющей
    empty("SK_ReloadHand", P(0, 0.47, -0.05), parent=root)   # стремя
    empty("Socket_Grip_R", P(0, -0.02, -0.075), parent=root)
    empty("Socket_Showcase", (0, 0, 0), parent=root)
    return export_fbx(os.path.abspath(OUT))


if __name__ == "__main__":
    build()
