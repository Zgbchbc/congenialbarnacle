using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using LastFrontier.Weapons;

namespace LastFrontier.Editor
{
    /// <summary>
    /// Интегратор волны №2: перепроверяет и чинит визуальные ссылки боеприпасов
    /// (WeaponData -> меши/материалы Assets/Art/Ammo), префаб PF_CasingEjector и
    /// наличие PF_Projectile. Ручные YAML-ссылки используют fileID меша по
    /// алгоритму Unity (MD4 от "Mesh"+имя); этот скрипт — страховочная сверка
    /// через AssetDatabase: прогон после импорта обязан дать 0 исправлений.
    /// Меню: Last Frontier/Integration/Ammo Apply + Verify.
    /// </summary>
    public static class AmmoIntegration
    {
        private class SubRef
        {
            public string Fbx;
            public string Mesh;
            public string Mat;
            public string[] Mats;
        }

        private class Row
        {
            public SubRef Main;
            public SubRef Net;
            public SubRef Sub;
        }

        private class CasingRow
        {
            public int Type;
            public string Fbx;
            public string Mesh;
            public string Mat;
        }

        private static readonly Dictionary<string, Row> Rows = new Dictionary<string, Row>
        {
            { "W_RustyPistol", new Row { Main = new SubRef { Fbx = "Assets/Art/Ammo/Pistol/Pistol_Bullet_9x19.fbx", Mesh = "Ammo_Pistol_Bullet", Mats = new[] { "Ammo_LeadRust" } }, Net = null, Sub = null } },
            { "W_DualRevolvers", new Row { Main = new SubRef { Fbx = "Assets/Art/Ammo/Revolvers/Revolvers_Bullet_357.fbx", Mesh = "Ammo_Revolver_Bullet", Mats = new[] { "Ammo_Copper357" } }, Net = null, Sub = null } },
            { "W_Zhalo", new Row { Main = new SubRef { Fbx = "Assets/Art/Ammo/Zhalo/Zhalo_Bullet.fbx", Mesh = "Ammo_Zhalo_Bullet", Mats = new[] { "Ammo_Brass" } }, Net = null, Sub = null } },
            { "W_Barrier", new Row { Main = new SubRef { Fbx = "Assets/Art/Ammo/Barrier/Barrier_Bullet_545.fbx", Mesh = "Ammo_Barrier_Bullet", Mats = new[] { "Ammo_Tracer", "Ammo_Brass" } }, Net = null, Sub = null } },
            { "W_Grom", new Row { Main = new SubRef { Fbx = "Assets/Art/Ammo/Grom/Grom_Pellet_00Buck.fbx", Mesh = "Ammo_Grom_Pellet", Mats = new[] { "Ammo_LeadDark" } }, Net = null, Sub = null } },
            { "W_QuietTooth", new Row { Main = new SubRef { Fbx = "Assets/Art/Ammo/Crossbow/Crossbow_Bolt.fbx", Mesh = "Ammo_Crossbow_Bolt", Mats = new[] { "Ammo_Wood", "Ammo_SteelGrey", "Ammo_Fletch" } }, Net = null, Sub = null } },
            { "W_Fakel", new Row() },
            { "W_Iskra", new Row { Main = new SubRef { Fbx = "Assets/Art/Ammo/Iskra/Iskra_Sphere.fbx", Mesh = "Ammo_Iskra_Sphere", Mats = new[] { "Ammo_SparkCore" } }, Net = null, Sub = null } },
            { "W_Kometa", new Row { Main = new SubRef { Fbx = "Assets/Art/Ammo/Kometa/Kometa_Grenade_PG7.fbx", Mesh = "Ammo_Kometa_PG7", Mats = new[] { "Ammo_PG7Nose", "Ammo_PG7Body" } }, Net = null, Sub = null } },
            { "W_Polaris", new Row { Main = new SubRef { Fbx = "Assets/Art/Ammo/Polaris/Polaris_Core.fbx", Mesh = "Ammo_Polaris_Core", Mats = new[] { "Ammo_SteelBlued", "Ammo_PolarisStripe" } }, Net = null, Sub = null } },
            { "W_Prygun", new Row { Main = new SubRef { Fbx = "Assets/Art/Ammo/Prygun/Prygun_Grenade_40mm.fbx", Mesh = "Ammo_Prygun_Grenade", Mats = new[] { "Ammo_Olive", "Ammo_SignalOrange" } }, Net = null, Sub = null } },
            { "W_Moroz", new Row { Main = new SubRef { Fbx = "Assets/Art/Ammo/Moroz/Moroz_IceNeedle.fbx", Mesh = "Ammo_Moroz_Needle", Mats = new[] { "Ammo_Ice", "Ammo_IceCore" } }, Net = null, Sub = null } },
            { "W_Circular", new Row { Main = new SubRef { Fbx = "Assets/Art/Ammo/Tsirkulyarka/Tsirkulyarka_Disc.fbx", Mesh = "Ammo_Disc", Mats = new[] { "Ammo_DiscSteel", "Ammo_RedPaint" } }, Net = null, Sub = null } },
            { "W_Shveyka", new Row { Main = new SubRef { Fbx = "Assets/Art/Ammo/Shveyka/Shveyka_Nail.fbx", Mesh = "Ammo_Shveyka_Nail", Mats = new[] { "Ammo_SteelDark" } }, Net = null, Sub = null } },
            { "W_Stupa", new Row { Main = new SubRef { Fbx = "Assets/Art/Ammo/Stupa/Stupa_Mine.fbx", Mesh = "Ammo_Stupa_Mine", Mats = new[] { "Ammo_CastIron", "Ammo_Phosphor", "Ammo_SteelGrey" } }, Net = null, Sub = null } },
            { "W_Igla", new Row() },
            { "W_Rust", new Row { Main = new SubRef { Fbx = "Assets/Art/Ammo/Rzhavchina/Rzhavchina_Drop.fbx", Mesh = "Ammo_Rzhavchina_Drop", Mats = new[] { "Ammo_Acid" } }, Net = null, Sub = null } },
            { "W_Yakir", new Row { Main = new SubRef { Fbx = "Assets/Art/Ammo/Yakor/Yakor_Harpoon.fbx", Mesh = "Ammo_Yakor_Harpoon", Mats = new[] { "Ammo_SteelPolished", "Ammo_SteelDark" } }, Net = null, Sub = null } },
            { "W_Teneta", new Row { Main = new SubRef { Fbx = "Assets/Art/Ammo/Teneta/Teneta_Capsule.fbx", Mesh = "Ammo_Teneta_Capsule", Mats = new[] { "Ammo_SignalOrange" } }, Net = new SubRef { Fbx = "Assets/Art/Ammo/Teneta/Teneta_Net_Deployed.fbx", Mesh = "Ammo_Teneta_Net", Mat = "Ammo_NetCord" }, Sub = null } },
            { "W_Peklo", new Row { Main = new SubRef { Fbx = "Assets/Art/Ammo/Peklo/Peklo_Canister.fbx", Mesh = "Ammo_Peklo_Canister", Mats = new[] { "Ammo_Canister", "Ammo_RedPaint" } }, Net = null, Sub = null } },
            { "W_Klyuch", new Row { Main = new SubRef { Fbx = "Assets/Art/Ammo/Klyuch/Klyuch_Bullet.fbx", Mesh = "Ammo_Klyuch_Bullet", Mats = new[] { "Ammo_TracerDot", "Ammo_BrassLight" } }, Net = null, Sub = new SubRef { Fbx = "Assets/Art/Ammo/Klyuch/Klyuch_Buckshot.fbx", Mesh = "Ammo_Klyuch_Buckshot", Mat = "Ammo_SteelLight" } } },
        };

        private static readonly CasingRow[] CasingRows =
        {
            new CasingRow { Type = 1, Fbx = "Assets/Art/Ammo/Casings/Case_9x19.fbx", Mesh = "Case_9x19", Mat = "Ammo_Brass" },
            new CasingRow { Type = 2, Fbx = "Assets/Art/Ammo/Casings/Case_357.fbx", Mesh = "Case_357", Mat = "Ammo_Brass" },
            new CasingRow { Type = 3, Fbx = "Assets/Art/Ammo/Casings/Case_12ga.fbx", Mesh = "Case_12ga", Mat = "Ammo_CaseRed" },
            new CasingRow { Type = 4, Fbx = "Assets/Art/Ammo/Casings/Case_545x39.fbx", Mesh = "Case_545x39", Mat = "Ammo_Brass" },
            new CasingRow { Type = 5, Fbx = "Assets/Art/Ammo/Casings/Case_9x19.fbx", Mesh = "Case_9x19", Mat = "Ammo_BrassLight" }
        };

        private const string ProjectilePrefabPath = "Assets/Prefabs/Projectiles/PF_Projectile.prefab";
        private const string CasingPrefabPath = "Assets/Prefabs/Weapons/PF_CasingEjector.prefab";

        [MenuItem("Last Frontier/Integration/Ammo Apply + Verify")]
        public static void ApplyMenu()
        {
            Debug.Log($"[AmmoIntegration] исправлений: {ApplyAll()}");
        }

        public static int ApplyAllBatch()
        {
            return ApplyAll();
        }

        private static Mesh ResolveMesh(string fbxPath, string meshName)
        {
            foreach (var obj in AssetDatabase.LoadAllAssetsAtPath(fbxPath))
                if (obj is Mesh m && m.name == meshName)
                    return m;
            return null;
        }

        private static Material ResolveMat(string name)
        {
            return AssetDatabase.LoadAssetAtPath<Material>($"Assets/Materials/Ammo/{name}.mat");
        }

        private static int SetObj(SerializedObject so, string prop, Object value)
        {
            var p = so.FindProperty(prop);
            if (p == null) { Debug.LogError($"[AmmoIntegration] нет поля {prop}"); return 1; }
            if (p.objectReferenceValue == value) return 0;
            p.objectReferenceValue = value;
            return 1;
        }

        public static int ApplyAll()
        {
            int fixes = 0;
            foreach (var kv in Rows)
            {
                var path = $"Assets/Data/Weapons/{kv.Key}.asset";
                var data = AssetDatabase.LoadAssetAtPath<WeaponData>(path);
                if (data == null) { Debug.LogError($"[AmmoIntegration] нет ассета {path}"); fixes++; continue; }
                var row = kv.Value;
                if (row.Main == null) continue;
                var so = new SerializedObject(data);
                var mesh = ResolveMesh(row.Main.Fbx, row.Main.Mesh);
                if (mesh == null) { Debug.LogError($"[AmmoIntegration] меш не найден: {row.Main.Fbx} :: {row.Main.Mesh}"); fixes++; continue; }
                fixes += SetObj(so, "ProjectileMesh", mesh);
                var mats = row.Main.Mats.Select(ResolveMat).ToArray();
                if (mats.Any(m => m == null)) { Debug.LogError($"[AmmoIntegration] материал не найден для {kv.Key}"); fixes++; continue; }
                fixes += SetObj(so, "ProjectileMaterial", mats[0]);
                var arr = so.FindProperty("ProjectileMaterials");
                bool same = arr.arraySize == mats.Length;
                if (same)
                    for (int i = 0; i < mats.Length; i++)
                        if (arr.GetArrayElementAtIndex(i).objectReferenceValue != mats[i]) { same = false; break; }
                if (!same)
                {
                    arr.arraySize = mats.Length;
                    for (int i = 0; i < mats.Length; i++)
                        arr.GetArrayElementAtIndex(i).objectReferenceValue = mats[i];
                    fixes++;
                }
                if (row.Net != null)
                {
                    fixes += SetObj(so, "NetMesh", ResolveMesh(row.Net.Fbx, row.Net.Mesh));
                    fixes += SetObj(so, "NetMaterial", ResolveMat(row.Net.Mat));
                }
                if (row.Sub != null)
                {
                    fixes += SetObj(so, "SubProjectileMesh", ResolveMesh(row.Sub.Fbx, row.Sub.Mesh));
                    fixes += SetObj(so, "SubProjectileMaterial", ResolveMat(row.Sub.Mat));
                }
                so.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(data);
            }
            fixes += EnsureProjectilePrefab();
            fixes += EnsureCasingPrefab();
            AssetDatabase.SaveAssets();
            return fixes;
        }

        private static int EnsureProjectilePrefab()
        {
            if (AssetDatabase.LoadAssetAtPath<GameObject>(ProjectilePrefabPath) != null) return 0;
            var root = new GameObject("PF_Projectile");
            root.AddComponent<WeaponProjectile>();
            var visual = new GameObject("Visual");
            visual.transform.SetParent(root.transform, false);
            var mf = visual.AddComponent<MeshFilter>();
            mf.sharedMesh = Resources.GetBuiltinResource<Mesh>("Sphere.fbx");
            var mr = visual.AddComponent<MeshRenderer>();
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            visual.AddComponent<ProjectileVisual>();
            PrefabUtility.SaveAsPrefabAsset(root, ProjectilePrefabPath);
            Object.DestroyImmediate(root);
            Debug.LogWarning("[AmmoIntegration] PF_Projectile создан заново");
            return 1;
        }

        private static int EnsureCasingPrefab()
        {
            var root = PrefabUtility.LoadPrefabContents(CasingPrefabPath);
            if (root == null) { Debug.LogError("[AmmoIntegration] нет PF_CasingEjector"); return 1; }
            int fixes = 0;
            try
            {
                var ejector = root.GetComponent<CasingEjector>();
                if (ejector == null) { Debug.LogError("[AmmoIntegration] на PF_CasingEjector нет CasingEjector"); return 1; }
                var so = new SerializedObject(ejector);
                var arr = so.FindProperty("Casings");
                if (arr.arraySize != CasingRows.Length) { arr.arraySize = CasingRows.Length; fixes++; }
                for (int i = 0; i < CasingRows.Length; i++)
                {
                    var el = arr.GetArrayElementAtIndex(i);
                    var r = CasingRows[i];
                    var tp = el.FindPropertyRelative("Type");
                    if (tp.intValue != r.Type) { tp.intValue = r.Type; fixes++; }
                    var mesh = ResolveMesh(r.Fbx, r.Mesh);
                    var mp = el.FindPropertyRelative("Mesh");
                    if (mp.objectReferenceValue != mesh) { mp.objectReferenceValue = mesh; fixes++; }
                    var mat = ResolveMat(r.Mat);
                    var ap = el.FindPropertyRelative("Material");
                    if (ap.objectReferenceValue != mat) { ap.objectReferenceValue = mat; fixes++; }
                    var sp = el.FindPropertyRelative("Scale");
                    if (sp.vector3Value != Vector3.one) { sp.vector3Value = Vector3.one; fixes++; }
                }
                so.ApplyModifiedPropertiesWithoutUndo();
                PrefabUtility.SaveAsPrefabAsset(root, CasingPrefabPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
            return fixes;
        }
    }
}
