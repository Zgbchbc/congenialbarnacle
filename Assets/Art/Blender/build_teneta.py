# -*- coding: utf-8 -*-
"""
«Тенёта» — сетемёт / net-gun (unity-weapons-heavy.md §7, решение критика спор Б).
Готовых моделей нет — собственная. Веер ТОЛЬКО в дешёвой форме: 4 микробокса-
грузика по ободу раструба, полноценные дула запрещены критиком.
Запуск: blender -b -P build_teneta.py
"""
import os
import sys

sys.path.append(os.path.dirname(os.path.abspath(__file__)))
from lf_common import *  # noqa

# Экспорт: штатно ../Models; сборка волны v3 шла в стейджинг через LF_OUT_DIR.
OUT = (os.path.join(os.environ["LF_OUT_DIR"], "Teneta.fbx") if os.environ.get("LF_OUT_DIR")
       else os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "Models", "Teneta.fbx"))

F_BREECH = -0.24        # зад патронника позади origin
F_BARREL_END = 0.16     # конец толстого ствола (0,30 м от -0,14)
F_FUNNEL_END = 0.37     # срез раструба; суммарная длина 0,70 м от -0,33..0,37


def build():
    clean_scene()
    polymer = hexmat("Teneta_Polymer", "#1E1E20", metallic=0.05, roughness=0.6)
    steel = hexmat("Teneta_Steel", "#6A6E72", metallic=0.8, roughness=0.35)
    dark = hexmat("Teneta_DarkMetal", "#33322E", metallic=0.6, roughness=0.45)

    # Патронник-бокс за стволом: 0,09 x 0,12 x 0,24
    box("BreechBox", (0.09, 0.24, 0.12), (0, -(-0.12), 0), polymer, bevel=0.01)
    # Приклад за патронником: суммарная длина ствола доводится до 0,70 м спеки
    box("Stock", (0.055, 0.09, 0.15), (0, 0.285, -0.01), polymer, bevel=0.01)
    # Толстый короткий ствол r=0,06 (в метрах спеки 0,06 юн. -> силуэтный 0,05)
    cyl_fwd("Barrel", 0, -0.02, F_BARREL_END, 0, 0.05, steel, vertices=48)
    # Раструб-коллектор: конус 0,05 -> 0,13 (Т-1 сравнителя №1: срез r=0,13), длина 0,21
    cone_fwd("Funnel", 0, F_BARREL_END, F_FUNNEL_END, 0, 0.05, 0.13, polymer, vertices=48)
    # Обод среза раструба r=0,131 (Т-1)
    cyl_fwd("FunnelRim", 0, F_FUNNEL_END - 0.015, F_FUNNEL_END + 0.003, 0, 0.131, dark, vertices=48)

    # 4 грузика по ободу среза (Т-3, вариант «а»): каждый сидит в короткой
    # трубке-гнезде геометрией, а не висит микробоксом в воздухе.
    import math
    for i in range(4):
        a = math.radians(45 + i * 90)
        x = math.cos(a) * 0.115
        up = math.sin(a) * 0.115
        cyl_fwd(f"WeightSocket_{i}", x, F_FUNNEL_END - 0.028, F_FUNNEL_END + 0.022, up,
                0.019, dark, vertices=20)
        g = box(f"NetWeight_{i}", (0.024, 0.036, 0.024),
                (x, -(F_FUNNEL_END + 0.012), up), steel, bevel=0.004)
        g.rotation_euler = (0, 0, 0)

    # Баллон CO2 сбоку патронника под углом (Т-2): r=0,030, длина ~0,178 — читаемый элемент
    co2 = cyl_between("CO2_Bottle", (0.07, 0.14, -0.03), (0.085, -0.01, 0.065),
                      0.030, steel, vertices=28)

    # Крышка патронника — подвижная, пивот у казны (перезарядка у патронника!)
    cover = box("Moving_BreechCover", (0.095, 0.02, 0.125),
                (0, -(-0.245), 0), dark, bevel=0.004)
    set_pivot(cover, (0.048, 0.245, 0))

    # Рукояти: основная у origin, передняя — под раструбом (левая кисть)
    box("Grip", (0.03, 0.11, 0.035), (0, 0.03, -0.085), polymer, bevel=0.006)
    box("FrontGrip", (0.028, 0.09, 0.03), (0, -0.26, -0.075), polymer, bevel=0.006)

    root = root_and_parent("Teneta")
    empty("Socket_Muzzle", (0, -F_FUNNEL_END, 0), parent=root)  # центр среза раструба
    empty("Socket_Reload", (0, 0.24, 0), parent=root)           # у патронника
    empty("Socket_Grip_R", (0, -0.03, -0.09), parent=root)
    empty("Socket_Grip_L", (0, -0.26, -0.08), parent=root)
    empty("Socket_Showcase", (0, 0, 0), parent=root)
    return export_fbx(os.path.abspath(OUT))


if __name__ == "__main__":
    build()
