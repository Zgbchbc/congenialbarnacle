# -*- coding: utf-8 -*-
"""
«Пекло» — РПО-А «Шмель» (unity-weapons-heavy.md §2).
Собственная модель команды: герметичная труба 0,92 м, калибр 93 мм.
Запуск: blender -b -P build_peklo.py
"""
import os
import sys

sys.path.append(os.path.dirname(os.path.abspath(__file__)))
from lf_common import *  # noqa

OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "Models", "Peklo.fbx")

F_BREECH = -0.25   # казённый торец позади origin (точка хвата)
F_MUZZLE = 0.67    # дульный торец; суммарная длина 0.92 м
R_TUBE = 0.055     # 0,066 юн. спеки = 93-мм труба с толщиной стенки силуэта


def build():
    clean_scene()
    steel = hexmat("Peklo_SteelOlive", "#5A5F4C", metallic=0.35, roughness=0.5)
    dark = hexmat("Peklo_DarkMetal", "#33322E", metallic=0.6, roughness=0.45)
    red = hexmat("Peklo_RedMark", "#B03030", metallic=0.1, roughness=0.5)

    # Основная труба
    cyl_fwd("Tube", 0, F_BREECH, F_MUZZLE, 0, R_TUBE, steel, vertices=48)
    # Дульный торец — лёгкое утолщение-кольцо
    cyl_fwd("MuzzleRing", 0, F_MUZZLE - 0.03, F_MUZZLE + 0.005, 0, R_TUBE + 0.004, dark, vertices=48)
    # Кольца теплоизоляции на 30% и 70% длины (цилиндры, не торы — по спеке)
    for frac in (0.30, 0.70):
        f = F_BREECH + 0.92 * frac
        cyl_fwd(f"HeatRing_{int(frac*100)}", 0, f - 0.03, f + 0.03, 0, 0.0585, dark, vertices=48)
    # Красные кольца-метки капсулы у казны (геометрией: читаются без текстуры)
    for i, df in enumerate((0.02, 0.045)):
        cyl_fwd(f"RedMark_{i}", 0, F_BREECH + df, F_BREECH + df + 0.012, 0, R_TUBE + 0.002, red, vertices=48)

    # Крышка казённого торца — подвижная (вставка капсулы)
    cap = cyl_fwd("Moving_Cap", 0, F_BREECH - 0.018, F_BREECH + 0.002, 0, R_TUBE + 0.006, dark, vertices=48)
    set_pivot(cap, (R_TUBE + 0.006, -F_BREECH, 0))  # петля сбоку торца

    # Откидной диоптрический прицел у дула — подвижная стойка, пивот в основании
    post = box("Moving_Sight", (0.012, 0.03, 0.055),
               (0, -(F_MUZZLE - 0.10), R_TUBE + 0.026), dark, bevel=0.002)
    ring = torus("Moving_Sight_Ring", (0, -(F_MUZZLE - 0.10), R_TUBE + 0.062),
                 0.016, 0.0035, dark, rot=(0, 0, 0))
    set_pivot(post, (0, -(F_MUZZLE - 0.10), R_TUBE))
    set_pivot(ring, (0, -(F_MUZZLE - 0.10), R_TUBE))
    ring.name = "Moving_SightRing"

    # Рукоять и спусковая скоба снизу у origin
    box("Grip", (0.03, 0.11, 0.035), (0, 0.01, -R_TUBE - 0.045), dark, bevel=0.006)
    box("TriggerGuard", (0.008, 0.07, 0.012), (0, -0.09, -R_TUBE - 0.02), dark, bevel=0.002)
    # Плечевой упор у казны
    box("ShoulderPad", (0.075, 0.03, 0.11), (0, -(F_BREECH + 0.01), -0.01), dark, bevel=0.008)

    root = root_and_parent("Peklo")
    empty("Socket_Muzzle", (0, -F_MUZZLE, 0), parent=root)
    empty("Socket_Reload", (0, -F_BREECH, 0), parent=root)   # казённый торец (аудит)
    empty("Socket_Grip_R", (0, 0, -R_TUBE - 0.05), parent=root)
    empty("Socket_Showcase", (0, 0, 0), parent=root)
    return export_fbx(os.path.abspath(OUT))


if __name__ == "__main__":
    build()
