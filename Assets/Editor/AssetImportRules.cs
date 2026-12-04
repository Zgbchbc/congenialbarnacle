// «Последний рубеж» — правила импорта ассетов (технический художник).
//
// Зачем: ассеты приходят из конвейера Tools/Blender и от разных авторов CC0;
// без единых правил проект получит разный масштаб, RGB-нормали и несжатые
// текстуры на Android. Этот постпроцессор навязывает стандарт автоматически
// при каждом импорте/реимпорте:
//
//   ТЕКСТУРЫ (unity-art-direction.md §7 — texel density):
//     герой/боссы 512 px/м (max 2048, ASTC 4x4), толпа 256 px/м (max 1024,
//     атласы 2048, ASTC 6x6), оружие max 1024 ASTC 4x4 (ствол — крупный план),
//     окружение max 1024 ASTC 6x6, пропсы max 512. Дороги/земля — анизотропия 8.
//     Normal-карты: суффиксы _N/_Normal/_NRM или папка Normals -> тип NormalMap,
//     линейный цвет, ASTC 4x4. Mask-карты (_Mask/_MSO/_Metal/_Rough/_AO) —
//     линейные. Albedo/Emissive — sRGB. Везде mipmaps + streaming.
//
//   МОДЕЛИ (unity-models-zombies.md / unity-models-hero.md):
//     globalScale = 1 (метры обеспечивает Blender-конвейер), камеры/свет не
//     импортируем, материалы — ImportStandard (URP Lit назначит арт-директор).
//     Аватар: Hero/Helpers -> Humanoid (общий ретаргет Mixamo),
//     Zombies/Bosses -> Generic (особые кости Jaw/Throat/Belly, ragdoll).
//     Сжатие мешей: персонажи Off (скиннинг), окружение Medium.
//
//   МЕНЮ LF/Assets:
//     Validate Texel Density — отчёт по минимальным размерам текстур классов;
//     Build LOD Group — собрать LODGroup на выбранном корне из мешей
//     _LOD0/_LOD1/_LOD2 (пороги 0.55 / 0.22 / 0.06 — unity-art-direction §8).

using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace LastFrontier.Editor
{
    public class AssetImportRules : AssetPostprocessor
    {
        private enum TexelClass { Hero, Crowd, Weapon, Vehicle, Environment, Ground, Props, Default }

        // ---------------- Текстуры ----------------

        private void OnPreprocessTexture()
        {
            var importer = (TextureImporter)assetImporter;
            string path = assetPath.Replace('\\', '/');
            string file = System.IO.Path.GetFileNameWithoutExtension(path);
            TexelClass cls = Classify(path);

            // Суффиксы сверяем по нижнему регистру и ПОЛНЫМ именам карт:
            // фактическая номенклатура проекта — _MaskMap/_Roughness/_Metalness
            // и нижний регистр боеприпасов (_maskmap/_rough). Прежний список
            // ("_Mask", "_Rough") их не ловил — карты данных уезжали в sRGB.
            string low = file.ToLowerInvariant();
            bool isNormal = low.EndsWith("_n") || low.EndsWith("_normal") || low.EndsWith("_nrm")
                            || path.Contains("/Normals/");
            bool isMask = low.EndsWith("_maskmap") || low.EndsWith("_mask") || low.EndsWith("_mso")
                          || low.EndsWith("_metalness") || low.EndsWith("_metal")
                          || low.EndsWith("_roughness") || low.EndsWith("_rough") || low.EndsWith("_ao");
            bool isEmissive = low.EndsWith("_e") || low.EndsWith("_emissive");
            // Иконки знаков (художник иконок): единственный класс со Sprite —
            // WeaponIconSet. Без этой ветки правило ниже перетёрло бы тип
            // в Default при любом реимпорте и спрайты бы исчезли из ассета.
            bool isIcon = path.Contains("/Art/Icons/");

            if (isIcon)
            {
                importer.textureType = TextureImporterType.Sprite;
                importer.spriteImportMode = SpriteImportMode.Single;
                importer.sRGBTexture = true;
                importer.alphaIsTransparency = true;
                importer.spritePixelsPerUnit = 256f; // 256 px = 1 м знака при scale 1
            }
            else if (isNormal)
            {
                importer.textureType = TextureImporterType.NormalMap;
                importer.sRGBTexture = false;
            }
            else if (isMask)
            {
                importer.textureType = TextureImporterType.Default;
                importer.sRGBTexture = false;
            }
            else
            {
                importer.textureType = TextureImporterType.Default;
                importer.sRGBTexture = true; // albedo и emissive
            }
            if (isEmissive && !isIcon)
                importer.sRGBTexture = true;

            importer.mipmapEnabled = true;
            importer.streamingMipmaps = true;
            importer.anisoLevel = AnisoFor(cls);

            var android = importer.GetPlatformTextureSettings("Android");
            android.overridden = true;
            android.maxTextureSize = EffectiveMaxSize(cls, path, importer);
            if (isIcon) android.maxTextureSize = 256; // иконки родные 256 px, кап = размер
            android.format = isNormal || cls == TexelClass.Hero || cls == TexelClass.Weapon
                ? TextureImporterFormat.ASTC_4x4
                : TextureImporterFormat.ASTC_6x6;
            android.compressionQuality = 100;
            importer.SetPlatformTextureSettings(android);
            importer.SetPlatformTextureSettings(new TextureImporterPlatformSettings
            {
                name = "Standalone",
                overridden = true,
                maxTextureSize = EffectiveMaxSize(cls, path, importer),
                format = TextureImporterFormat.Automatic,
            });
        }

        private static TexelClass Classify(string path)
        {
            if (path.Contains("/Characters/Hero/") || path.Contains("/Characters/Bosses/"))
                return TexelClass.Hero;
            if (path.Contains("/Characters/"))
                return TexelClass.Crowd;
            if (path.Contains("/Weapons/"))
                return TexelClass.Weapon;
            if (path.Contains("/Vehicles/"))
                return TexelClass.Vehicle;
            if (path.Contains("/Environment/Props/"))
                return TexelClass.Props;
            string lower = path.ToLowerInvariant();
            if (lower.Contains("road") || lower.Contains("asphalt") || lower.Contains("ground"))
                return TexelClass.Ground;
            if (path.Contains("/Environment/"))
                return TexelClass.Environment;
            return TexelClass.Default;
        }

        private static int MaxSizeFor(TexelClass cls, string path)
        {
            switch (cls)
            {
                case TexelClass.Hero: return 2048;
                case TexelClass.Crowd: return path.Contains("/Atlases/") ? 2048 : 1024;
                case TexelClass.Weapon: return 1024;
                case TexelClass.Vehicle: return 1024;
                case TexelClass.Environment: return 1024;
                case TexelClass.Ground: return 1024;
                case TexelClass.Props: return 512;
                default: return 1024;
            }
        }

        // Wright — «оптимизация без потери графики»: капы классов ограничивают
        // НОВЫЕ импорты, но не вправе резать ниже уже авторского maxTextureSize
        // .meta (дороги сданы в 2048 при капе Ground 1024 — даунскейл запрещён,
        // расхождение канона §7 с фактом сдачи фиксируем, а не «чиним» молча).
        private static int EffectiveMaxSize(TexelClass cls, string path, TextureImporter importer)
        {
            return Mathf.Max(MaxSizeFor(cls, path), importer.maxTextureSize);
        }

        private static int AnisoFor(TexelClass cls)
        {
            switch (cls)
            {
                case TexelClass.Hero: return 8;
                case TexelClass.Ground: return 8;
                case TexelClass.Props: return 2;
                default: return 4;
            }
        }

        // ---------------- Модели ----------------

        private void OnPreprocessModel()
        {
            var importer = (ModelImporter)assetImporter;
            string path = assetPath.Replace('\\', '/');

            importer.globalScale = 1f; // метры — ответственность Blender-конвейера
            importer.importCameras = false;
            importer.importLights = false;
            importer.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
            importer.sortHierarchyByName = true;

            bool isCharacter = path.Contains("/Characters/");
            if (path.Contains("/Characters/Hero/") || path.Contains("/Characters/Helpers/"))
            {
                importer.animationType = ModelImporterAnimationType.Human;
                importer.importBlendShapes = path.Contains("/Characters/Hero/");
            }
            else if (isCharacter)
            {
                importer.animationType = ModelImporterAnimationType.Generic;
                importer.importBlendShapes = false;
            }
            else
            {
                importer.animationType = ModelImporterAnimationType.Generic;
            }

            importer.meshCompression = isCharacter
                ? ModelImporterMeshCompression.Off
                : path.Contains("/Environment/")
                    ? ModelImporterMeshCompression.Medium
                    : ModelImporterMeshCompression.Low;
            importer.optimizeMeshPolygons = !isCharacter;
            importer.optimizeMeshVertices = !isCharacter;

            // LOD-комплекты измерены по сырым FBX (IoU) — не пережимать и не оптимизировать.
            // (tech-artist-2-report §4.3, патч №1 волны №4.)
            if (path.Contains("_LOD") || path.Contains("/LOD/"))
            {
                importer.meshCompression = ModelImporterMeshCompression.Off;
                importer.optimizeMeshPolygons = false;
                importer.optimizeMeshVertices = false;
            }
        }
    }

    /// <summary>Ручные инструменты конвейера: меню LF/Assets.</summary>
    public static class AssetPipelineTools
    {
        // Минимально допустимые размеры текстур по классам (texel density §7:
        // карта персонажа толпы не может быть 256 — лицо/одежда растворятся).
        private static readonly (string marker, int minSize, string label)[] TexelMinimums =
        {
            ("/Characters/Hero/", 1024, "герой"),
            ("/Characters/Bosses/", 1024, "боссы"),
            ("/Characters/", 512, "толпа/помощники"),
            ("/Weapons/", 512, "оружие"),
            ("/Vehicles/", 512, "машины"),
            ("/Environment/", 512, "окружение"),
        };

        [MenuItem("LF/Assets/Validate Texel Density")]
        public static void ValidateTexelDensity()
        {
            int checkedCount = 0, warnings = 0;
            foreach (string guid in AssetDatabase.FindAssets("t:Texture2D", new[] { "Assets/Art" }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
                if (tex == null) continue;
                checkedCount++;
                foreach (var (marker, minSize, label) in TexelMinimums)
                {
                    if (!path.Contains(marker)) continue;
                    if (Mathf.Max(tex.width, tex.height) < minSize)
                    {
                        Debug.LogWarning(
                            $"[LF Texel] {path}: {tex.width}x{tex.height} < минимума {minSize} для класса «{label}» " +
                            "(unity-art-direction.md §7). Перевыпечь карту или вынести в атлас.");
                        warnings++;
                    }
                    break;
                }
            }
            Debug.Log($"[LF Texel] Проверено текстур: {checkedCount}, предупреждений: {warnings}.");
        }

        // Пороги LODGroup по классам моделей (tech-artist-2-report §2.2, lodBias 0.8):
        // оружие / римские колонны / окружение. Последнее значение — cull.
        private static float[] LodHeightsFor(string rootName)
        {
            if (rootName.StartsWith("RomanColumn")) return new[] { 0.088f, 0.030f, 0.012f };
            if (rootName.StartsWith("Peklo") || rootName.StartsWith("Moroz") || rootName.StartsWith("Teneta")
                || rootName.StartsWith("Rzhavchina") || rootName.StartsWith("Crossbow"))
                return new[] { 0.020f, 0.010f, 0.004f };
            return new[] { 0.045f, 0.020f, 0.008f }; // окружение: Transformer, BusbarBridge, фермы
        }

        [MenuItem("LF/Assets/Build LOD Group")]
        public static void BuildLodGroup()
        {
            var root = Selection.activeGameObject;
            if (root == null)
            {
                Debug.LogWarning("[LF LOD] Выберите корневой объект модели в сцене или префабе.");
                return;
            }
            var byLevel = new Dictionary<int, List<Renderer>>();
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
            {
                for (int level = 0; level <= 2; level++)
                {
                    if (r.name.EndsWith("_LOD" + level))
                    {
                        if (!byLevel.TryGetValue(level, out var list))
                            byLevel[level] = list = new List<Renderer>();
                        list.Add(r);
                    }
                }
            }
            if (!byLevel.TryGetValue(0, out var lod0) || lod0.Count == 0)
            {
                Debug.LogWarning("[LF LOD] Мешей *_LOD0 под корнем не найдено — сначала стадия 03_lod конвейера.");
                return;
            }
            // Пороги — tech-artist-2-report §2.2 под реальную камеру сцены (lodBias 0.8).
            // Старые [0.55/0.22/0.06] при этой камере отключали (cull) всё привязанное оружие.
            var heights = LodHeightsFor(root.name);
            var lods = new List<LOD>();
            for (int level = 0; level <= 2; level++)
            {
                if (byLevel.TryGetValue(level, out var renderers) && renderers.Count > 0)
                    lods.Add(new LOD(heights[level], renderers.ToArray()));
            }
            var group = root.GetComponent<LODGroup>() ?? root.AddComponent<LODGroup>();
            group.SetLODs(lods.ToArray());
            group.RecalculateBounds();
            EditorUtility.SetDirty(root);
            Debug.Log($"[LF LOD] {root.name}: собрано уровней {lods.Count} " +
                      $"({string.Join(", ", lods.Select((l, i) => $"LOD{i}={l.renderers.Length}"))}).");
        }
    }
}
