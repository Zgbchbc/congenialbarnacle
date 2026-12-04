using UnityEditor;
using UnityEngine;

namespace LastFrontier.Editor
{
    /// <summary>
    /// Агент производительности (безпотерьная оптимизация): сверка и чинка
    /// настроек импорта ВСЕХ текстур проекта с политикой Android из
    /// AssetImportRules (unity-art-direction.md §7):
    ///   Android-оверрайд обязателен: ASTC 4x4 (нормали, герой, оружие) /
    ///   ASTC 6x6 (остальное), compressionQuality 100, mipmaps + streaming
    ///   включены, aniso по классу (Ground/Hero 8, Props 2, прочие 4),
    ///   sRGB только у albedo/emissive, тип NormalMap у нормалей.
    ///   maxTextureSize Android = max(кап класса, авторский max .meta) —
    ///   разрешение НИКОГДА не снижается (правило Wright).
    /// AssetImportRules навязывает то же при импорте; этот скрипт — аудитный
    /// проход по уже лежащим .meta: прогон после импорта обязан дать 0.
    /// Меню: Last Frontier/Integration/Texture Import Apply + Verify.
    /// </summary>
    public static class TextureImportSetup
    {
        [MenuItem("Last Frontier/Integration/Texture Import Apply + Verify")]
        public static void ApplyMenu()
        {
            Debug.Log($"[TextureImportSetup] исправлений: {ApplyAll()}");
        }

        public static int ApplyAllBatch()
        {
            return ApplyAll();
        }

        private enum TexelClass { Hero, Crowd, Weapon, Vehicle, Environment, Ground, Props, Default }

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

        public static int ApplyAll()
        {
            int fixes = 0;
            string[] guids = AssetDatabase.FindAssets("t:Texture2D", new[] { "Assets" });
            foreach (string guid in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var importer = AssetImporter.GetAtPath(path) as TextureImporter;
                if (importer == null) continue; // не растровая текстура с импортером
                if (importer.textureType == TextureImporterType.Sprite) continue; // иконки/UI — не 3D-текстуры (tech-artist-2-report §4.4, патч №2 волны №4)
                // Иконки знаков — спрайты WeaponIconSet: их импорт ведёт
                // WeaponIconSetSetup, здесь не трогаем (иначе тип Sprite
                // будет затёрт в Default этим же аудитом).
                if (path.Contains("/Art/Icons/")) continue;

                string file = System.IO.Path.GetFileNameWithoutExtension(path);
                string low = file.ToLowerInvariant();
                TexelClass cls = Classify(path);
                bool isNormal = low.EndsWith("_n") || low.EndsWith("_normal") || low.EndsWith("_nrm")
                                || path.Contains("/Normals/");
                bool isMask = low.EndsWith("_maskmap") || low.EndsWith("_mask") || low.EndsWith("_mso")
                              || low.EndsWith("_metalness") || low.EndsWith("_metal")
                              || low.EndsWith("_roughness") || low.EndsWith("_rough") || low.EndsWith("_ao");

                bool dirty = false;
                var wantType = isNormal ? TextureImporterType.NormalMap : TextureImporterType.Default;
                if (importer.textureType != wantType) { importer.textureType = wantType; dirty = true; }
                bool wantSrgb = !isNormal && !isMask;
                if (importer.sRGBTexture != wantSrgb) { importer.sRGBTexture = wantSrgb; dirty = true; }
                if (!importer.mipmapEnabled) { importer.mipmapEnabled = true; dirty = true; }
                if (!importer.streamingMipmaps) { importer.streamingMipmaps = true; dirty = true; }
                int wantAniso = AnisoFor(cls);
                if (importer.anisoLevel != wantAniso) { importer.anisoLevel = wantAniso; dirty = true; }

                var android = importer.GetPlatformTextureSettings("Android");
                var wantFormat = isNormal || cls == TexelClass.Hero || cls == TexelClass.Weapon
                    ? TextureImporterFormat.ASTC_4x4
                    : TextureImporterFormat.ASTC_6x6;
                int wantMax = Mathf.Max(MaxSizeFor(cls, path), importer.maxTextureSize);
                if (!android.overridden || android.format != wantFormat
                    || android.maxTextureSize != wantMax || android.compressionQuality != 100)
                {
                    android.overridden = true;
                    android.format = wantFormat;
                    android.maxTextureSize = wantMax;
                    android.compressionQuality = 100;
                    importer.SetPlatformTextureSettings(android);
                    dirty = true;
                }

                if (dirty)
                {
                    fixes++;
                    importer.SaveAndReimport();
                }
            }
            AssetDatabase.SaveAssets();
            return fixes;
        }
    }
}
