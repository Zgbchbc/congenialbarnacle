# -*- coding: utf-8 -*-
"""
Сборка ВСЕХ собственных моделей «Последнего рубежа» одним запуском.
Запуск:  blender -b -P build_all.py
Результат: FBX в ../Models/ (Peklo, Teneta, Crossbow, Moroz, Rzhavchina,
TrussTower, TrussBeam, TowerCrane, Transformer, BusbarBridge,
Hero, ZombieFatty, ZombieFattyGiant, ZombieBase, ZombieOneArm,
ZombieNoArms, ZombieOneLeg, ZombieCrawler, RomanColumn_S0/S1/S2/S3/
Fragments/LOD). В стейджинг v3 — через env LF_OUT_DIR.
"""
import os
import sys

sys.path.append(os.path.dirname(os.path.abspath(__file__)))

import build_peklo
import build_teneta
import build_crossbow
import build_moroz
import build_rzhavchina
import build_arena_props
import build_fatty
import build_zombie
import build_roman_column
import build_hero

if __name__ == "__main__":
    results = {}
    results["Peklo"] = build_peklo.build()
    results["Teneta"] = build_teneta.build()
    results["Crossbow"] = build_crossbow.build()
    results["Moroz"] = build_moroz.build()
    results["Rzhavchina"] = build_rzhavchina.build()
    for b in build_arena_props.BUILDERS:
        b()
    results["Fatty"] = build_fatty.build()
    results["Zombie"] = build_zombie.build_all()
    for _name, _fn in build_roman_column.BUILDERS:
        _fn()
    results["Hero"] = build_hero.build()
    print("[LF] ALL DONE:", results)
