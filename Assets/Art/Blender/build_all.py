# -*- coding: utf-8 -*-
"""
Сборка ВСЕХ собственных моделей «Последнего рубежа» одним запуском.
Запуск:  blender -b -P build_all.py
Результат: FBX в ../Models/ (Peklo, Teneta, Crossbow, Moroz, Rzhavchina,
TrussTower, TrussBeam, TowerCrane, Transformer, BusbarBridge).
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

if __name__ == "__main__":
    results = {}
    results["Peklo"] = build_peklo.build()
    results["Teneta"] = build_teneta.build()
    results["Crossbow"] = build_crossbow.build()
    results["Moroz"] = build_moroz.build()
    results["Rzhavchina"] = build_rzhavchina.build()
    for b in build_arena_props.BUILDERS:
        b()
    print("[LF] ALL DONE:", results)
