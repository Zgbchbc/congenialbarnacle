using System;
using System.Collections.Generic;
using UnityEngine;

namespace LastFrontier.Combat
{
    /// <summary>
    /// События боя для VFX/SFX/UI. Боевая система ничего не рисует и не звучит
    /// сама (свет на снарядах запрещён, эффекты — из пулов модулей VFX/SFX).
    /// </summary>
    public static class CombatEvents
    {
        public static event Action<Shooter, WeaponDef> ShotFired;
        public static event Action<Shooter, WeaponDef> ReloadStarted;
        public static event Action<Shooter, WeaponDef> ReloadFinished;
        public static event Action<Shooter, IZombieTarget, float, bool, bool> Hit; // стрелок, цель, урон, крит, смерть
        public static event Action<Shooter, Vector3, IReadOnlyList<IZombieTarget>> NetDeployed;
        /// <summary>Взрыв боевого пути (WeaponMechanics.Explode): позиция, числовой Id ствола-источника (WeaponDef.Id; 0 — неизвестно).</summary>
        public static event Action<Vector3, int> Explosion;
        public static event Action<float, bool> HeroDamaged;   // урон, поглощён ли клоном
        public static event Action HelperDied;
        public static event Action HeroDied;

        public static void RaiseShot(Shooter s, WeaponDef w) => ShotFired?.Invoke(s, w);
        public static void RaiseReloadStarted(Shooter s, WeaponDef w) => ReloadStarted?.Invoke(s, w);
        public static void RaiseReloadFinished(Shooter s, WeaponDef w) => ReloadFinished?.Invoke(s, w);
        public static void RaiseHit(Shooter s, IZombieTarget z, float dmg, bool crit, bool died) => Hit?.Invoke(s, z, dmg, crit, died);
        public static void RaiseNetDeployed(Shooter s, Vector3 c, IReadOnlyList<IZombieTarget> caught) => NetDeployed?.Invoke(s, c, caught);
        public static void RaiseExplosion(Vector3 center, int weaponId) => Explosion?.Invoke(center, weaponId);
        public static void RaiseHeroDamaged(float dmg, bool absorbedByClone) => HeroDamaged?.Invoke(dmg, absorbedByClone);
        public static void RaiseHelperDied() => HelperDied?.Invoke();
        public static void RaiseHeroDied() => HeroDied?.Invoke();
    }
}
