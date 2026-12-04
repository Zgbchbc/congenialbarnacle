using UnityEditor;
using UnityEngine;
using LastFrontier.Animation;

namespace LastFrontier.Editor
{
    /// <summary>
    /// Программист визуала увечий: перепроверяет и чинит проводку
    /// MutilationVisualSwitcher на PF_Zombie (якорь Visual, 5 FBX-вариантов,
    /// стороны культей). Ручные YAML-ссылки префаба используют fileID корневого
    /// GameObject FBX по алгоритму Unity (MD4 от "GameObject"+имя корня —
    /// тот же алгоритм, что интегратор верифицировал на мешах); этот скрипт —
    /// страховочная сверка через AssetDatabase: прогон после импорта обязан
    /// дать 0 исправлений.
    /// Меню: Last Frontier/Integration/Mutilation Visuals Apply + Verify.
    /// </summary>
    public static class MutilationVisualSetup
    {
        private const string ZombiePrefabPath = "Assets/Prefabs/Zombies/PF_Zombie.prefab";
        private const string NormalModelPath = "Assets/Art/Models/V3/ZombieBase.fbx";
        private const string OneArmModelPath = "Assets/Art/Models/V3/ZombieOneArm.fbx";
        private const string TwoArmsModelPath = "Assets/Art/Models/V3/ZombieNoArms.fbx";
        private const string OneLegModelPath = "Assets/Art/Models/V3/ZombieOneLeg.fbx";
        private const string CrawlerModelPath = "Assets/Art/Models/ZombieCrawler.fbx";

        [MenuItem("Last Frontier/Integration/Mutilation Visuals Apply + Verify")]
        public static void ApplyMenu()
        {
            Debug.Log($"[MutilationVisualSetup] исправлений: {ApplyAll()}");
        }

        public static int ApplyAllBatch()
        {
            return ApplyAll();
        }

        private static int SetObj(SerializedObject so, string prop, Object value)
        {
            var p = so.FindProperty(prop);
            if (p == null) { Debug.LogError($"[MutilationVisualSetup] нет поля {prop}"); return 1; }
            if (p.objectReferenceValue == value) return 0;
            p.objectReferenceValue = value;
            return 1;
        }

        private static int SetInt(SerializedObject so, string prop, int value)
        {
            var p = so.FindProperty(prop);
            if (p == null) { Debug.LogError($"[MutilationVisualSetup] нет поля {prop}"); return 1; }
            if (p.intValue == value) return 0;
            p.intValue = value;
            return 1;
        }

        private static GameObject LoadModel(string path)
        {
            var go = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (go == null) Debug.LogError($"[MutilationVisualSetup] модель не найдена: {path}");
            return go;
        }

        public static int ApplyAll()
        {
            int fixes = 0;
            var root = PrefabUtility.LoadPrefabContents(ZombiePrefabPath);
            if (root == null) { Debug.LogError("[MutilationVisualSetup] нет PF_Zombie"); return 1; }
            try
            {
                var switcher = root.GetComponent<MutilationVisualSwitcher>();
                if (switcher == null)
                {
                    switcher = root.AddComponent<MutilationVisualSwitcher>();
                    Debug.LogWarning("[MutilationVisualSetup] MutilationVisualSwitcher добавлен на PF_Zombie");
                    fixes++;
                }

                var so = new SerializedObject(switcher);

                Transform visual = null;
                for (int i = 0; i < root.transform.childCount; i++)
                {
                    var child = root.transform.GetChild(i);
                    if (child.name == "Visual") { visual = child; break; }
                }
                if (visual == null) { Debug.LogError("[MutilationVisualSetup] на PF_Zombie нет ребёнка Visual"); fixes++; }
                else fixes += SetObj(so, "VisualAnchor", visual);

                fixes += SetObj(so, "NormalModel", LoadModel(NormalModelPath));
                fixes += SetObj(so, "OneArmModel", LoadModel(OneArmModelPath));
                fixes += SetObj(so, "TwoArmsModel", LoadModel(TwoArmsModelPath));
                fixes += SetObj(so, "OneLegModel", LoadModel(OneLegModelPath));
                fixes += SetObj(so, "CrawlerModel", LoadModel(CrawlerModelPath));

                // Замер FBX скульптора: культи обоих вариантов — левые.
                fixes += SetInt(so, "OneArmModelSide", (int)ZombiePoseDriver.StumpSide.Left);
                fixes += SetInt(so, "OneLegModelSide", (int)ZombiePoseDriver.StumpSide.Left);

                so.ApplyModifiedPropertiesWithoutUndo();
                PrefabUtility.SaveAsPrefabAsset(root, ZombiePrefabPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
            AssetDatabase.SaveAssets();
            return fixes;
        }
    }
}
