using UnityEditor;
using UnityEngine;
using LastFrontier.Destruction;

namespace LastFrontier.Editor
{
    /// <summary>
    /// Программист визуала стадий колонны: перепроверяет и чинит проводку
    /// ColumnStageVisualSwitcher на PF_RewardColumn (якорь
    /// VisualSlot_RomanColumnS0, 4 FBX-стадии RomanColumn_S0..S3).
    /// Ручные YAML-ссылки префаба используют fileID корневого GameObject FBX
    /// по алгоритму Unity для fileIdsGeneration 2 (int64 LE первых 8 байт
    /// MD4 от "GameObject"+имя корня; для всех четырёх стадий корень —
    /// «RomanColumn», fileID один и тот же, различаются только GUID) —
    /// этот скрипт — страховочная сверка через AssetDatabase: прогон после
    /// импорта обязан дать 0 исправлений.
    /// Меню: Last Frontier/Integration/Column Stage Visuals Apply + Verify.
    /// </summary>
    public static class ColumnStageVisualSetup
    {
        private const string ColumnPrefabPath = "Assets/Prefabs/Gameplay/PF_RewardColumn.prefab";
        private const string StageS0ModelPath = "Assets/Art/Models/RomanColumn_S0.fbx";
        private const string StageS1ModelPath = "Assets/Art/Models/RomanColumn_S1.fbx";
        private const string StageS2ModelPath = "Assets/Art/Models/RomanColumn_S2.fbx";
        private const string StageS3ModelPath = "Assets/Art/Models/RomanColumn_S3.fbx";
        private const string AnchorName = "VisualSlot_RomanColumnS0";

        [MenuItem("Last Frontier/Integration/Column Stage Visuals Apply + Verify")]
        public static void ApplyMenu()
        {
            Debug.Log($"[ColumnStageVisualSetup] исправлений: {ApplyAll()}");
        }

        public static int ApplyAllBatch()
        {
            return ApplyAll();
        }

        private static int SetObj(SerializedObject so, string prop, Object value)
        {
            var p = so.FindProperty(prop);
            if (p == null) { Debug.LogError($"[ColumnStageVisualSetup] нет поля {prop}"); return 1; }
            if (p.objectReferenceValue == value) return 0;
            p.objectReferenceValue = value;
            return 1;
        }

        private static GameObject LoadModel(string path)
        {
            var go = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (go == null) Debug.LogError($"[ColumnStageVisualSetup] модель не найдена: {path}");
            return go;
        }

        private static Transform FindDeep(Transform root, string name)
        {
            if (root.name == name) return root;
            for (int i = 0; i < root.childCount; i++)
            {
                var hit = FindDeep(root.GetChild(i), name);
                if (hit != null) return hit;
            }
            return null;
        }

        public static int ApplyAll()
        {
            int fixes = 0;
            var root = PrefabUtility.LoadPrefabContents(ColumnPrefabPath);
            if (root == null) { Debug.LogError("[ColumnStageVisualSetup] нет PF_RewardColumn"); return 1; }
            try
            {
                var switcher = root.GetComponent<ColumnStageVisualSwitcher>();
                if (switcher == null)
                {
                    switcher = root.AddComponent<ColumnStageVisualSwitcher>();
                    Debug.LogWarning("[ColumnStageVisualSetup] ColumnStageVisualSwitcher добавлен на PF_RewardColumn");
                    fixes++;
                }

                var so = new SerializedObject(switcher);

                Transform anchor = FindDeep(root.transform, AnchorName);
                if (anchor == null) { Debug.LogError("[ColumnStageVisualSetup] на PF_RewardColumn нет якоря " + AnchorName); fixes++; }
                else fixes += SetObj(so, "VisualAnchor", anchor);

                fixes += SetObj(so, "StageS0Model", LoadModel(StageS0ModelPath));
                fixes += SetObj(so, "StageS1Model", LoadModel(StageS1ModelPath));
                fixes += SetObj(so, "StageS2Model", LoadModel(StageS2ModelPath));
                fixes += SetObj(so, "StageS3Model", LoadModel(StageS3ModelPath));

                so.ApplyModifiedPropertiesWithoutUndo();
                PrefabUtility.SaveAsPrefabAsset(root, ColumnPrefabPath);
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
