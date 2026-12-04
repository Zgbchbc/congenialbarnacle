# -*- coding: utf-8 -*-
"""
Криомет «Мороз» (unity-weapons-energy.md §4).
Собирательный образ сосуда Дьюара: ОДИН баллон-термос на спине (главный
различитель тройки ранцевых), в руках — только трубка с соплом-воронкой.
Клапан/быстросъём — у поясницы (локально up ~ -0,33 от origin хвата):
рука за спину выше не достаёт (аудит анимаций).
Запуск: blender -b -P build_moroz.py
"""
import os
import sys

sys.path.append(os.path.dirname(os.path.abspath(__file__)))
from lf_common import *  # noqa

# Экспорт: штатно ../Models; сборка волны v3 шла в стейджинг через LF_OUT_DIR.
OUT = (os.path.join(os.environ["LF_OUT_DIR"], "Moroz.fbx") if os.environ.get("LF_OUT_DIR")
       else os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "Models", "Moroz.fbx"))

TANK_F = 0.22      # баллон позади origin (f отрицательный = за спиной)
TANK_R = 0.0925    # М-1 сравнителя №1: было 0,108
TANK_H = 0.525     # М-1: было 0,60


def build():
    clean_scene()
    metal = hexmat("Moroz_LightMetal", "#9AA0A4", metallic=0.9, roughness=0.35)
    dark = hexmat("Moroz_DarkMetal", "#33322E", metallic=0.6, roughness=0.45)
    frame_m = hexmat("Moroz_Frame", "#4A4D4A", metallic=0.4, roughness=0.6)

    bp = empty("Backpack", (0, 0, 0))

    # Рама-спинка
    fr = box("Frame", (0.30, 0.05, 0.55), (0, TANK_F + 0.09, 0.02), frame_m, bevel=0.01)
    fr.parent = bp
    # Баллон-термос: вертикальный цилиндр + сферическое дно (цилиндр с bevel-эффектом)
    tank = cyl_between("Tank", (0, TANK_F, -TANK_H / 2 + 0.05), (0, TANK_F, TANK_H / 2 + 0.05),
                       TANK_R, metal, vertices=48)
    tank.parent = bp
    # Крышка-стакан сверху (радиус пересчитан от нового TANK_R, М-1)
    cap = cyl_between("TankCap", (0, TANK_F, TANK_H / 2 + 0.03), (0, TANK_F, TANK_H / 2 + 0.13),
                      TANK_R * 0.815, dark, vertices=40)
    cap.parent = bp
    # 2 обруча вокруг баллона
    for i, z in enumerate((-0.12, 0.16)):
        h = torus(f"Hoop_{i}", (0, TANK_F, z), TANK_R + 0.003, 0.006, dark)
        h.parent = bp
    # Клапанный быстросъём у поясницы — ReloadPart (фитинг шланга, отдельный меш)
    fit = cyl_between("ReloadPart_Fitting", (0.10, TANK_F, -0.33), (0.16, TANK_F, -0.33),
                      0.018, dark, vertices=20)
    fit.parent = bp

    # Трубка-«пистолет» в руках: ствол r=0,014 -> сопло-воронка до r=0,045
    cyl_fwd("Wand", 0, -0.05, 0.38, 0, 0.014, dark, vertices=32)
    cone_fwd("Nozzle", 0, 0.38, 0.50, 0, 0.014, 0.045, dark, vertices=40)
    box("Grip", (0.028, 0.10, 0.032), (0, 0.0, -0.075), frame_m, bevel=0.006)
    # Вентиль-колесо сбоку у рукояти — ОТДЕЛЬНЫЙ меш, пивот по оси колеса
    wheel = torus("Moving_ValveWheel", (0.045, -0.02, 0.035), 0.028, 0.005, metal,
                  rot=(0, 1.5708, 0))
    set_pivot(wheel, (0.045, -0.02, 0.035))
    # Спицы колеса — тонкие боксы в той же подвижной группе (отдельные меши, общий пивот)
    for i, rz in enumerate((0.0, 1.047, 2.094)):
        sp = box(f"Moving_ValveSpoke_{i}", (0.003, 0.05, 0.003),
                 (0.045, -0.02, 0.035), metal, bevel=0.0)
        sp.rotation_euler = (rz, 1.5708, 0)
        set_pivot(sp, (0.045, -0.02, 0.035))

    # Шланг сбоку (x +0,16, НЕ через торс): 6 сегментов от поясного фитинга к рукояти
    pts = [(0.16, 0.20, -0.33), (0.20, 0.14, -0.30), (0.21, 0.08, -0.22),
           (0.19, 0.04, -0.13), (0.12, 0.01, -0.06), (0.04, 0.0, -0.03)]
    pts = [(x, f, up) for (x, f, up) in pts]
    for i in range(len(pts) - 1):
        a = (pts[i][0], -pts[i][1], pts[i][2])
        b = (pts[i + 1][0], -pts[i + 1][1], pts[i + 1][2])
        cyl_between(f"Hose_{i}", a, b, 0.011, dark, vertices=16)

    root = root_and_parent("Moroz")
    bp.parent = root
    empty("Socket_Muzzle", (0, -0.50, 0), parent=root)   # конец сопла-воронки
    empty("Socket_Reload", (0.13, TANK_F, -0.33), parent=root)  # быстросъём у поясницы
    empty("Socket_Grip_R", (0, 0, -0.08), parent=root)
    empty("Socket_Showcase", (0, 0, 0), parent=root)
    return export_fbx(os.path.abspath(OUT))


if __name__ == "__main__":
    build()
