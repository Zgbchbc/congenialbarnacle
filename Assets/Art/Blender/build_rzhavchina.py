# -*- coding: utf-8 -*-
"""
Кислотник «Ржавчина» (unity-weapons-energy.md §5).
Прототип — садовый ранцевый опрыскиватель 16 л: ПЛОСКИЙ бак-«чемодан»
(круглый цилиндр ЗАПРЕЩЁН — это силуэт «Факела»/«Мороза»), крышка по центру
верха, рычаг насоса сбоку, длинная тонкая штанга с форсункой.
Рукоять насоса — на штанге в руках, НЕ на спинном баке (аудит анимаций).
Запуск: blender -b -P build_rzhavchina.py
"""
import os
import sys

sys.path.append(os.path.dirname(os.path.abspath(__file__)))
from lf_common import *  # noqa

OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "Models", "Rzhavchina.fbx")

TANK_F = 0.24   # бак позади origin


def build():
    clean_scene()
    yellow = hexmat("Rzh_YellowTank", "#C9A227", metallic=0.0, roughness=0.55)
    acid = hexmat("Rzh_AcidGreen", "#9AC83A", metallic=0.0, roughness=0.5)
    dark = hexmat("Rzh_DarkMetal", "#33322E", metallic=0.6, roughness=0.45)
    polymer = hexmat("Rzh_Polymer", "#2A2A2C", metallic=0.05, roughness=0.6)

    bp = empty("Backpack", (0, 0, 0))

    # Плоский бак-чемодан 0,34 x 0,45 x 0,17 со скруглёнными рёбрами (bevel!)
    tank = box("TankFlat", (0.34, 0.17, 0.45), (0, TANK_F, 0.03), yellow, bevel=0.03)
    tank.parent = bp
    # Кислотная полоса-потёк геометрией по низу бака (акцент читается без текстуры)
    stripe = box("AcidStripe", (0.345, 0.175, 0.07), (0, TANK_F, -0.155), acid, bevel=0.02)
    stripe.parent = bp
    # Крышка-цилиндр Ø0,15 по центру верха — ReloadPart (заправка откручиванием)
    cap = cyl_between("ReloadPart_Cap", (0, TANK_F, 0.255), (0, TANK_F, 0.295),
                      0.075, polymer, vertices=36)
    cap.parent = bp
    set_pivot(cap, (0, TANK_F, 0.255))
    # Ручка-скоба наверх бака
    for sx in (-0.06, 0.06):
        post = box("HandlePost", (0.015, 0.015, 0.05), (sx, TANK_F, 0.28), polymer, bevel=0.003)
        post.parent = bp
    bar = box("HandleBar", (0.135, 0.015, 0.015), (0, TANK_F, 0.305), polymer, bevel=0.003)
    bar.parent = bp
    # Рычаг насоса сбоку бака — ОТДЕЛЬНЫЙ меш, пивот в оси крепления
    lever = box("Moving_PumpLever", (0.012, 0.30, 0.02), (-0.185, TANK_F - 0.05, 0.02),
                dark, bevel=0.003)
    lever.rotation_euler = (0.5, 0, 0.15)
    set_pivot(lever, (-0.175, TANK_F, 0.10))
    lever.parent = bp

    # Штанга 0,58 м: тонкая трубка от рукояти вперёд, форсунка-конус на конце
    cyl_fwd("Wand", 0, -0.02, 0.50, 0, 0.008, dark, vertices=20)
    cone_fwd("Nozzle", 0, 0.50, 0.58, 0, 0.008, 0.02, dark, vertices=24)
    # Рукоять-«пистолет» у начала штанги
    box("Grip", (0.026, 0.095, 0.03), (0, 0.01, -0.07), polymer, bevel=0.006)
    # Рукоять насоса НА ШТАНГЕ (жест прокачки — у штанги, не на баке)
    cyl_between("PumpHandle", (0.035, -0.06, 0.01), (0.035, -0.06, 0.09),
                0.009, polymer, vertices=16)

    # Шланг от низа бака к ручке — сбоку, сегментами
    pts = [(0.14, 0.20, -0.20), (0.18, 0.13, -0.22), (0.18, 0.06, -0.16),
           (0.12, 0.02, -0.08), (0.03, 0.0, -0.04)]
    for i in range(len(pts) - 1):
        a = (pts[i][0], -pts[i][1], pts[i][2])
        b = (pts[i + 1][0], -pts[i + 1][1], pts[i + 1][2])
        cyl_between(f"Hose_{i}", a, b, 0.009, dark, vertices=14)

    root = root_and_parent("Rzhavchina")
    bp.parent = root
    empty("Socket_Muzzle", (0, -0.58, 0), parent=root)     # конец форсунки
    empty("Socket_Reload", (0, TANK_F, 0.30), parent=root)  # крышка бака
    empty("Socket_Grip_R", (0, -0.01, -0.075), parent=root)
    empty("GripFore", (0, -0.28, 0), parent=root)           # левая кисть на штанге
    empty("Socket_Showcase", (0, 0, 0), parent=root)
    return export_fbx(os.path.abspath(OUT))


if __name__ == "__main__":
    build()
