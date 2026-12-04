using UnityEditor;
using UnityEngine;
using LastFrontier.UI;
using LastFrontier.Weapons;

namespace LastFrontier.Editor
{
    /// <summary>
    /// Художник иконок: перепроверяет и чинит набор силуэтов знаков колонн.
    /// 1) Импорт каждой PNG в Assets/Art/Icons: TextureImporter = Sprite
    ///    (Single, sRGB, alphaIsTransparency, PPU 256 — 256 px = 1 м знака
    ///    при scale 1, как у процедурных спрайтов ColumnRewardSign),
    ///    мипмапы вкл., Android — ASTC 6x6 / max 256 / quality 100.
    ///    (AssetImportRules знает ветку /Art/Icons/ и тип не перетирает;
    ///    TextureImportSetup папку пропускает — импорт иконок ведёт этот фиксер.)
    /// 2) WeaponIconSet.asset: entries = ровно 21 пара WeaponId → спрайт
    ///    по порядку WeaponId + 4 поля бонусов (helper/heal/attackSpeed/damage).
    /// Прогон после импорта обязан дать 0 исправлений.
    /// Меню: Last Frontier/Integration/Weapon Icon Set Apply + Verify.
    /// </summary>
    public static class WeaponIconSetSetup
    {
        private const string IconsDir = "Assets/Art/Icons";
        private const string IconSetPath = "Assets/ScriptableObjects/WeaponIconSet.asset";

        // Порядок — WeaponId 1..21; имя файла = Icon_<WeaponId>.png.
        private static readonly WeaponId[] WeaponOrder =
        {
            WeaponId.RustyPistol, WeaponId.DualRevolvers, WeaponId.Zhalo,
            WeaponId.Grom, WeaponId.Barrier, WeaponId.QuietTooth,
            WeaponId.Fakel, WeaponId.Iskra, WeaponId.Kometa,
            WeaponId.Polaris, WeaponId.Prygun, WeaponId.Moroz,
            WeaponId.Circular, WeaponId.Shveyka, WeaponId.Stupa,
            WeaponId.Igla, WeaponId.Rust, WeaponId.Yakir,
            WeaponId.Teneta, WeaponId.Peklo, WeaponId.Klyuch,
        };

        // Поле WeaponIconSet -> файл бонуса (метафоры = ColumnRewardSign).
        private static readonly (string Field, string File)[] BonusOrder =
        {
            ("helperIcon", "Icon_Bonus_Helpers.png"),
            ("healIcon", "Icon_Bonus_Heal.png"),
            ("attackSpeedIcon", "Icon_Bonus_AttackSpeed.png"),
            ("damageIcon", "Icon_Bonus_Damage.png"),
        };

        [MenuItem("Last Frontier/Integration/Weapon Icon Set Apply + Verify")]
        public static void ApplyMenu()
        {
            Debug.Log($"[WeaponIconSetSetup] исправлений: {ApplyAll()}");
        }

        public static int ApplyAllBatch()
        {
            return ApplyAll();
        }

        public static int ApplyAll()
        {
            int fixes = 0;

            var weaponSprites = new Sprite[WeaponOrder.Length];
            for (int i = 0; i < WeaponOrder.Length; i++)
            {
                string path = IconsDir + "/Icon_" + WeaponOrder[i] + ".png";
                fixes += EnsureImporter(path);
                weaponSprites[i] = AssetDatabase.LoadAssetAtPath<Sprite>(path);
                if (weaponSprites[i] == null)
                {
                    Debug.LogError($"[WeaponIconSetSetup] нет спрайта: {path}");
                    fixes++;
                }
            }

            var bonusSprites = new Sprite[BonusOrder.Length];
            for (int i = 0; i < BonusOrder.Length; i++)
            {
                string path = IconsDir + "/" + BonusOrder[i].File;
                fixes += EnsureImporter(path);
                bonusSprites[i] = AssetDatabase.LoadAssetAtPath<Sprite>(path);
                if (bonusSprites[i] == null)
                {
                    Debug.LogError($"[WeaponIconSetSetup] нет спрайта: {path}");
                    fixes++;
                }
            }

            var set = AssetDatabase.LoadAssetAtPath<WeaponIconSet>(IconSetPath);
            if (set == null)
            {
                Debug.LogError("[WeaponIconSetSetup] нет " + IconSetPath);
                return fixes + 1;
            }

            var so = new SerializedObject(set);

            var entries = so.FindProperty("entries");
            if (entries == null)
            {
                Debug.LogError("[WeaponIconSetSetup] в WeaponIconSet нет поля entries");
                return fixes + 1;
            }
            if (entries.arraySize != WeaponOrder.Length)
            {
                entries.arraySize = WeaponOrder.Length;
                fixes++;
            }
            for (int i = 0; i < WeaponOrder.Length; i++)
            {
                var el = entries.GetArrayElementAtIndex(i);
                var idProp = el.FindPropertyRelative("Id");
                var iconProp = el.FindPropertyRelative("Icon");
                if (idProp.intValue != (int)WeaponOrder[i])
                {
                    idProp.intValue = (int)WeaponOrder[i];
                    fixes++;
                }
                if (iconProp.objectReferenceValue != weaponSprites[i])
                {
                    iconProp.objectReferenceValue = weaponSprites[i];
                    fixes++;
                }
            }

            for (int i = 0; i < BonusOrder.Length; i++)
                fixes += SetObj(so, BonusOrder[i].Field, bonusSprites[i]);

            so.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.SaveAssets();
            return fixes;
        }

        private static int SetObj(SerializedObject so, string prop, Object value)
        {
            var p = so.FindProperty(prop);
            if (p == null)
            {
                Debug.LogError($"[WeaponIconSetSetup] нет поля {prop}");
                return 1;
            }
            if (p.objectReferenceValue == value) return 0;
            p.objectReferenceValue = value;
            return 1;
        }

        private static int EnsureImporter(string path)
        {
            var imp = AssetImporter.GetAtPath(path) as TextureImporter;
            if (imp == null)
            {
                Debug.LogError($"[WeaponIconSetSetup] нет текстуры: {path}");
                return 1;
            }
            bool dirty = false;
            if (imp.textureType != TextureImporterType.Sprite) { imp.textureType = TextureImporterType.Sprite; dirty = true; }
            if (imp.spriteImportMode != SpriteImportMode.Single) { imp.spriteImportMode = SpriteImportMode.Single; dirty = true; }
            if (!imp.sRGBTexture) { imp.sRGBTexture = true; dirty = true; }
            if (!imp.alphaIsTransparency) { imp.alphaIsTransparency = true; dirty = true; }
            if (Mathf.Abs(imp.spritePixelsPerUnit - 256f) > 0.01f) { imp.spritePixelsPerUnit = 256f; dirty = true; }
            if (!imp.mipmapEnabled) { imp.mipmapEnabled = true; dirty = true; }
            if (imp.wrapMode != TextureWrapMode.Clamp) { imp.wrapMode = TextureWrapMode.Clamp; dirty = true; }
            if (imp.filterMode != FilterMode.Bilinear) { imp.filterMode = FilterMode.Bilinear; dirty = true; }

            var android = imp.GetPlatformTextureSettings("Android");
            if (!android.overridden || android.format != TextureImporterFormat.ASTC_6x6
                || android.maxTextureSize != 256 || android.compressionQuality != 100)
            {
                android.overridden = true;
                android.format = TextureImporterFormat.ASTC_6x6;
                android.maxTextureSize = 256;
                android.compressionQuality = 100;
                imp.SetPlatformTextureSettings(android);
                dirty = true;
            }

            if (!dirty) return 0;
            imp.SaveAndReimport();
            return 1;
        }
    }
}
