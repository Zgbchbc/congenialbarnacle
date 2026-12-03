#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace LastFrontier.Weapons.Editor
{
    /// <summary>
    /// Генератор ScriptableObject-ассетов из эталонной таблицы чисел
    /// WeaponStatsTable (источник чисел — balance-spec-agent.md и
    /// new-weapons-2-spec.md; в ассеты руками цифры не вносят).
    ///
    /// Меню:
    /// • Last Frontier ▸ Build Weapon Assets — создать/обновить
    ///   Assets/Data/Weapons/W_*.asset (21 шт.) и WeaponDatabase.asset.
    /// • Last Frontier ▸ Validate Weapon Balance — сверить DPS каждого
    ///   ствола с контрольными значениями спек и потолками коридора
    ///   (пиковый ≤ 60 — «Барьер», устойчивый ≤ 45).
    /// </summary>
    public static class WeaponAssetBuilder
    {
        private const string DataFolder = "Assets/Data/Weapons";
        private const string DatabasePath = DataFolder + "/WeaponDatabase.asset";

        [MenuItem("Last Frontier/Build Weapon Assets")]
        public static void BuildAssets()
        {
            if (!Directory.Exists(DataFolder))
                Directory.CreateDirectory(DataFolder);

            var database = AssetDatabase.LoadAssetAtPath<WeaponDatabase>(DatabasePath);
            if (database == null)
            {
                database = ScriptableObject.CreateInstance<WeaponDatabase>();
                AssetDatabase.CreateAsset(database, DatabasePath);
            }

            var list = new List<WeaponData>();
            foreach (WeaponStatsTable.Row row in WeaponStatsTable.All)
            {
                string path = $"{DataFolder}/W_{row.Id}.asset";
                var data = AssetDatabase.LoadAssetAtPath<WeaponData>(path);
                if (data == null)
                {
                    data = ScriptableObject.CreateInstance<WeaponData>();
                    AssetDatabase.CreateAsset(data, path);
                }
                ApplyRow(data, row);
                EditorUtility.SetDirty(data);
                list.Add(data);
            }

            list.Sort((a, b) => a.Id.CompareTo(b.Id));
            database.Weapons = list;
            EditorUtility.SetDirty(database);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log($"[LastFrontier] Weapon assets built: {list.Count} " +
                      $"(TOTAL_WEAPONS = {WeaponCollection.TotalWeapons}).");
            ValidateBalance();
        }

        [MenuItem("Last Frontier/Validate Weapon Balance")]
        public static void ValidateBalance()
        {
            bool ok = true;
            foreach (WeaponStatsTable.Row row in WeaponStatsTable.All)
            {
                var probe = ScriptableObject.CreateInstance<WeaponData>();
                ApplyRow(probe, row);
                float peak = probe.PeakDps;
                float sustained = probe.SustainedDps;
                Object.DestroyImmediate(probe);

                if (peak > 60.01f)
                {
                    Debug.LogError($"[Balance] {row.Id}: пиковый DPS {peak:F1} выше потолка 60.");
                    ok = false;
                }
                if (sustained > 45.01f)
                {
                    Debug.LogError($"[Balance] {row.Id}: устойчивый DPS {sustained:F1} выше потолка 45.");
                    ok = false;
                }
                if (Mathf.Abs(peak - row.ExpectedPeakDps) > 1.6f ||
                    Mathf.Abs(sustained - row.ExpectedSustainedDps) > 1.6f)
                {
                    Debug.LogWarning($"[Balance] {row.Id}: расчёт пик {peak:F1} / уст {sustained:F1} " +
                                     $"расходится со спекой {row.ExpectedPeakDps:F1} / {row.ExpectedSustainedDps:F1} " +
                                     "(для особых механик расхождение допустимо — проверить вручную).");
                }
            }
            if (ok)
                Debug.Log("[Balance] Все 21 ствол в коридоре: пик ≤ 60, устойчивый ≤ 45.");
        }

        private static void ApplyRow(WeaponData data, WeaponStatsTable.Row r)
        {
            data.Id = r.Id;
            data.DisplayName = r.DisplayName;
            data.Tier = r.Tier;
            data.Mechanic = r.Mechanic;
            data.Damage = r.Damage;
            data.FireRate = r.FireRate;
            data.MagazineSize = r.MagazineSize;
            data.ReloadTime = r.ReloadTime;
            data.ProjectilesPerShot = r.ProjectilesPerShot;
            data.Falloff = r.Falloff;
            data.MaxRange = r.MaxRange;
            data.FullRange = r.FullRange;
            data.SpreadMidMissChance = r.SpreadMidMissChance;
            data.SpreadFarMissChance = r.SpreadFarMissChance;
            data.ProjectileSpeed = r.ProjectileSpeed;
            data.PelletCountNear = r.PelletCountNear;
            data.PelletDamageNear = r.PelletDamageNear;
            data.PelletCountMid = r.PelletCountMid;
            data.PelletDamageMid = r.PelletDamageMid;
            data.PelletCountFar = r.PelletCountFar;
            data.PelletDamageFar = r.PelletDamageFar;
            data.ExplosionDamage = r.ExplosionDamage;
            data.ExplosionFullRadius = r.ExplosionFullRadius;
            data.ExplosionMaxRadius = r.ExplosionMaxRadius;
            data.BurnDps = r.BurnDps;
            data.BurnDuration = r.BurnDuration;
            data.PoisonDps = r.PoisonDps;
            data.PoisonDuration = r.PoisonDuration;
            data.SlowPercent = r.SlowPercent;
            data.SlowDuration = r.SlowDuration;
            data.ChainCount = r.ChainCount;
            data.ChainDamageFactor = r.ChainDamageFactor;
            data.ChainRange = r.ChainRange;
            data.FrostSlowPerStack = r.FrostSlowPerStack;
            data.FrostMaxStacks = r.FrostMaxStacks;
            data.FreezeDuration = r.FreezeDuration;
            data.FrostStackDecayTime = r.FrostStackDecayTime;
            data.FocusEveryNHit = r.FocusEveryNHit;
            data.FocusBonusDamage = r.FocusBonusDamage;
            data.Pierce = r.Pierce;
            data.RicochetMaxHits = r.RicochetMaxHits;
            data.RicochetDamageFactors = r.RicochetDamageFactors ?? new float[0];
            data.RicochetRange = r.RicochetRange;
            data.UnarmedDamageFactor = r.UnarmedDamageFactor;
            data.ArmAfterFieldFraction = r.ArmAfterFieldFraction;
            data.ProjectileGravity = r.ProjectileGravity;
            data.TelegraphTime = r.TelegraphTime;
            data.HeatCapacity = r.HeatCapacity;
            data.CooldownTime = r.CooldownTime;
            data.ChargeRatePerSecond = r.ChargeRatePerSecond;
            data.ChargeMax = r.ChargeMax;
            data.KnockbackDistance = r.KnockbackDistance;
            data.KnockbackFattyDistance = r.KnockbackFattyDistance;
            data.CollisionDamage = r.CollisionDamage;
            data.CollisionStaggerTime = r.CollisionStaggerTime;
            data.BossDamageFactor = r.BossDamageFactor;
            data.NetRadius = r.NetRadius;
            data.NetDeployRange = r.NetDeployRange;
            data.NetImmobilizeDuration = r.NetImmobilizeDuration;
            data.NetFattyImmobilizeDuration = r.NetFattyImmobilizeDuration;
            data.NetFattyPullDistance = r.NetFattyPullDistance;
            data.NetPullDuration = r.NetPullDuration;
            data.NetBossSlowPercent = r.NetBossSlowPercent;
            data.CloudRadius = r.CloudRadius;
            data.CloudLifetime = r.CloudLifetime;
            data.SubPellets = r.SubPellets;
            data.SubPelletDamage = r.SubPelletDamage;
            data.SubCharges = r.SubCharges;
            data.SubReloadTime = r.SubReloadTime;
            data.SubTriggerRange = r.SubTriggerRange;
        }
    }
}
#endif
