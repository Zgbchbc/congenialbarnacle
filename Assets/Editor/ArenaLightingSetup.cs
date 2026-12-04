// «Последний рубеж» — художник по окружению и свету №4: пресеты света арен
// в проектных файлах (env-lighting-2-arenas.md §0.3; закон — unity-art-direction §2.2).
//
// Что делает (меню Last Frontier ▸ Lighting ▸ Arena Presets Apply + Verify,
// batch: -executeMethod LastFrontier.Editor.ArenaLightingSetup.ApplyAllBatch):
//   1) Создаёт/обновляет Assets/ScriptableObjects/ArenaLightingCatalog.asset —
//      8 пресетов (City + 7 арен) с числами §0.3. Цвета строятся тем же Hex()
//      (ColorUtility.TryParseHtmlString), что и в LightingSetup, — представление
//      значений в проекте единообразно; повторный прогон даёт «исправлений: 0».
//   2) Создаёт/обновляет акцентные emissive-материалы арен в Assets/Materials/Arena/
//      (только те акценты, что заданы схемами: линзы прожекторов и круг света
//      Танцора, грибы Сеятеля, тлеющие точки Комбата; у остальных арен emissive-
//      акцентов схема не задаёт — акцент там albedo/частицы, не материалы света).
//      Новых Light-объектов НЕ создаёт (канон §0.1: акценты — emissive/частицы).
//   3) Раздаёт пресеты по ArenaGroup сцены Game (улица — City, арены — по BossId),
//      если группы в сцене есть; отсутствие групп — не ошибка, а честный лог:
//      декор арен ещё не собран, пресеты ждут групп в каталоге.
//   4) BeamCone Танцора (аддитивный конус луча из пула VFX, риггер №3) создаётся
//      здесь же: URP Unlit, Additive, — материалом, а не Light-объектом.
//
// Пост-обработку арен НЕ трогает: Volume дня — городской на всех аренах (§0.1).
// Идемпотентно.

using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using LastFrontier.Bosses;
using LastFrontier.Environment;

namespace LastFrontier.Editor
{
    public static class ArenaLightingSetup
    {
        private const string GameScenePath = "Assets/Scenes/Game.unity";
        private const string CatalogPath = "Assets/ScriptableObjects/ArenaLightingCatalog.asset";
        private const string ArenaMaterialsDir = "Assets/Materials/Arena";

        // ---------- Канон §0.3 (hex sRGB; Equator/Ground — производные §0.2) ----------
        private sealed class Row
        {
            public string Id, Name, Fog, Sun, Sky, Equator, Ground;
            public float SunIntensity;
        }

        private static readonly Row[] Rows =
        {
            new Row { Id = "City",         Name = "Улица (база)",   Fog = "#C3D5E4", Sun = "#FFF3DC", SunIntensity = 3.0f, Sky = "#7FB2E0", Equator = "#BCCBD8", Ground = "#8A7F70" },
            new Row { Id = "Dancer",       Name = "Танцор",         Fog = "#D8C4C6", Sun = "#FFF0DC", SunIntensity = 2.8f, Sky = "#8FB4DC", Equator = "#C6C9D2", Ground = "#776A5A" },
            new Row { Id = "Hammer",       Name = "Молотобоец",     Fog = "#D5CFBE", Sun = "#FFF6E0", SunIntensity = 3.2f, Sky = "#86B0D8", Equator = "#C5CCCF", Ground = "#8A8377" },
            new Row { Id = "Sower",        Name = "Сеятель",        Fog = "#C8D8BC", Sun = "#F6FFDF", SunIntensity = 2.8f, Sky = "#84B4D4", Equator = "#C0D0CE", Ground = "#6E6456" },
            new Row { Id = "Kombat",       Name = "Комбат",         Fog = "#D0D6D8", Sun = "#FFF2DC", SunIntensity = 3.0f, Sky = "#82B0DA", Equator = "#C3CFD8", Ground = "#736D63" },
            new Row { Id = "Razdelshchik", Name = "Раздельщик",     Fog = "#D3DEE4", Sun = "#F4F9FF", SunIntensity = 3.0f, Sky = "#88B2DC", Equator = "#C4D2DC", Ground = "#98938A" },
            new Row { Id = "Fazan",        Name = "Фазан",          Fog = "#C9D9EA", Sun = "#FFF3DC", SunIntensity = 3.0f, Sky = "#7CAEDE", Equator = "#C1D0DE", Ground = "#857B6E" },
            new Row { Id = "Glavvrach",    Name = "Главврач",       Fog = "#DCE8DE", Sun = "#F8FFF4", SunIntensity = 3.0f, Sky = "#8AB6DC", Equator = "#C7D5DA", Ground = "#9B988A" },
        };

        private static Color Hex(string hex)
        {
            Color c;
            if (!ColorUtility.TryParseHtmlString(hex, out c))
                throw new ArgumentException("Bad hex color: " + hex);
            return c;
        }

        // ============================== Точки входа ==============================

        [MenuItem("Last Frontier/Lighting/Arena Presets Apply + Verify")]
        public static void ApplyMenu()
        {
            int fixes = RunAll(openSceneIfNeeded: true);
            AssetDatabase.SaveAssets();
            Debug.Log("[ArenaLighting] Готово, исправлений: " + fixes);
        }

        /// <summary>Batch-вход (CI / первое открытие проекта).</summary>
        public static void ApplyAllBatch()
        {
            EditorSceneManager.OpenScene(GameScenePath, OpenSceneMode.Single);
            int fixes = RunAll(openSceneIfNeeded: false);
            AssetDatabase.SaveAssets();
            Debug.Log("[ArenaLighting] ApplyAllBatch завершён, исправлений: " + fixes);
        }

        private static int RunAll(bool openSceneIfNeeded)
        {
            int fixes = 0;
            fixes += EnsureCatalog();
            fixes += EnsureAccentMaterials();
            fixes += ApplyCatalogToSceneGroups(openSceneIfNeeded);
            return fixes;
        }

        // ============================== Каталог ==============================

        private static ArenaLightingPreset PresetFromRow(Row r)
        {
            return new ArenaLightingPreset
            {
                Id = r.Id,
                DisplayName = r.Name,
                FogColor = Hex(r.Fog),
                FogNear = 34f,
                FogFar = 95f,
                SunColor = Hex(r.Sun),
                SunIntensity = r.SunIntensity,
                AmbientSky = Hex(r.Sky),
                AmbientEquator = Hex(r.Equator),
                AmbientGround = Hex(r.Ground),
                AmbientIntensity = 1.0f,
            };
        }

        private static bool SamePreset(ArenaLightingPreset a, ArenaLightingPreset b)
        {
            if (a == null || b == null) return false;
            const float e = 0.004f;
            return a.Id == b.Id && a.DisplayName == b.DisplayName
                && Near(a.FogColor, b.FogColor, e) && Mathf.Abs(a.FogNear - b.FogNear) < 0.01f && Mathf.Abs(a.FogFar - b.FogFar) < 0.01f
                && Near(a.SunColor, b.SunColor, e) && Mathf.Abs(a.SunIntensity - b.SunIntensity) < 0.01f
                && Near(a.AmbientSky, b.AmbientSky, e) && Near(a.AmbientEquator, b.AmbientEquator, e)
                && Near(a.AmbientGround, b.AmbientGround, e) && Mathf.Abs(a.AmbientIntensity - b.AmbientIntensity) < 0.01f;
        }

        private static bool Near(Color a, Color b, float e)
        {
            return Mathf.Abs(a.r - b.r) < e && Mathf.Abs(a.g - b.g) < e
                && Mathf.Abs(a.b - b.b) < e && Mathf.Abs(a.a - b.a) < e;
        }

        private static int EnsureCatalog()
        {
            var catalog = AssetDatabase.LoadAssetAtPath<ArenaLightingCatalog>(CatalogPath);
            if (catalog == null)
            {
                catalog = ScriptableObject.CreateInstance<ArenaLightingCatalog>();
                var list = new List<ArenaLightingPreset>();
                foreach (var r in Rows) list.Add(PresetFromRow(r));
                catalog.Presets = list.ToArray();
                AssetDatabase.CreateAsset(catalog, CatalogPath);
                Debug.Log("[ArenaLighting] Каталог создан: " + CatalogPath + " (пресетов: " + list.Count + ")");
                return 1;
            }

            int fixes = 0;
            var current = new List<ArenaLightingPreset>(catalog.Presets ?? new ArenaLightingPreset[0]);
            foreach (var r in Rows)
            {
                var want = PresetFromRow(r);
                int idx = current.FindIndex(p => p != null && p.Id == r.Id);
                if (idx < 0) { current.Add(want); fixes++; }
                else if (!SamePreset(current[idx], want)) { current[idx] = want; fixes++; }
            }
            if (fixes > 0 || current.Count != (catalog.Presets?.Length ?? 0))
            {
                catalog.Presets = current.ToArray();
                EditorUtility.SetDirty(catalog);
            }
            return fixes;
        }

        // ====================== Акцентные материалы арен ======================

        private sealed class Accent
        {
            public string File, BaseHex;
            public float Metallic, Smoothness;
            public string EmissionHex;   // null — без эмиссии
            public float EmissionIntensity;
        }

        private static readonly Accent[] Accents =
        {
            // Танцор: линзы прожекторов — тёплый свет из корпуса; свет в пятне даёт
            // не Light, а круг света (след. материал) + конус луча (BeamCone ниже).
            new Accent { File = "M_Arena_Dancer_SpotLens", BaseHex = "#232527", Metallic = 0.2f, Smoothness = 0.6f, EmissionHex = "#FFEDBE", EmissionIntensity = 1.6f },
            // Круг света на настиле: читается albedo и при emissive = 0 (КР7),
            // эмиссия 0.35 — только чтобы bloom слегка поднял пятно.
            new Accent { File = "M_Arena_Dancer_LightCircle", BaseHex = "#E8DCC4", Metallic = 0.0f, Smoothness = 0.35f, EmissionHex = "#FFE9B8", EmissionIntensity = 0.35f },
            // Сеятель: грибы — единственный emissive-акцент арены (§2.2).
            new Accent { File = "M_Arena_Sower_MushroomGlow", BaseHex = "#47603F", Metallic = 0.0f, Smoothness = 0.5f, EmissionHex = "#7FE08A", EmissionIntensity = 1.4f },
            // Комбат: тлеющие точки — единственное «свечение» арены (§2.2).
            new Accent { File = "M_Arena_Kombat_Ember", BaseHex = "#1F150E", Metallic = 0.0f, Smoothness = 0.4f, EmissionHex = "#E07A2E", EmissionIntensity = 1.8f },
        };

        private static int EnsureAccentMaterials()
        {
            if (!AssetDatabase.IsValidFolder(ArenaMaterialsDir))
            {
                string parent = System.IO.Path.GetDirectoryName(ArenaMaterialsDir).Replace('\\', '/');
                string leaf = System.IO.Path.GetFileName(ArenaMaterialsDir);
                AssetDatabase.CreateFolder(parent, leaf);
            }
            int fixes = 0;
            var lit = Shader.Find("Universal Render Pipeline/Lit");
            foreach (var a in Accents)
            {
                string path = ArenaMaterialsDir + "/" + a.File + ".mat";
                var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (mat == null)
                {
                    mat = new Material(lit) { name = a.File };
                    AssetDatabase.CreateAsset(mat, path);
                    fixes++;
                }
                if (SetLitAccent(mat, a)) fixes++;
            }
            fixes += EnsureBeamCone();
            return fixes;
        }

        private static bool SetLitAccent(Material mat, Accent a)
        {
            bool changed = false;
            Color baseCol = Hex(a.BaseHex);
            if (mat.GetColor("_BaseColor") != baseCol) { mat.SetColor("_BaseColor", baseCol); changed = true; }
            if (mat.GetColor("_Color") != baseCol) { mat.SetColor("_Color", baseCol); changed = true; }
            if (!Mathf.Approximately(mat.GetFloat("_Metallic"), a.Metallic)) { mat.SetFloat("_Metallic", a.Metallic); changed = true; }
            if (!Mathf.Approximately(mat.GetFloat("_Smoothness"), a.Smoothness)) { mat.SetFloat("_Smoothness", a.Smoothness); changed = true; }
            Color emission = a.EmissionHex != null ? Hex(a.EmissionHex) * a.EmissionIntensity : Color.black;
            if (mat.GetColor("_EmissionColor") != emission) { mat.SetColor("_EmissionColor", emission); changed = true; }
            if (a.EmissionHex != null && !mat.IsKeywordEnabled("_EMISSION")) { mat.EnableKeyword("_EMISSION"); changed = true; }
            if (a.EmissionHex == null && mat.IsKeywordEnabled("_EMISSION")) { mat.DisableKeyword("_EMISSION"); changed = true; }
            if (changed) EditorUtility.SetDirty(mat);
            return changed;
        }

        /// <summary>Конус луча прожектора Танцора: аддитивный Unlit, не Light-объект.</summary>
        private static int EnsureBeamCone()
        {
            string path = ArenaMaterialsDir + "/M_Arena_Dancer_BeamCone.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat != null) return 0;
            var unlit = Shader.Find("Universal Render Pipeline/Unlit");
            if (unlit == null) { Debug.LogWarning("[ArenaLighting] URP Unlit не найден — BeamCone не создан."); return 0; }
            mat = new Material(unlit) { name = "M_Arena_Dancer_BeamCone" };
            Color beam = Hex("#FFEFC0"); beam.a = 0.16f;
            mat.SetColor("_BaseColor", beam);
            mat.SetFloat("_Surface", 1f);                 // Transparent
            mat.SetFloat("_Blend", 2f);                    // Additive (URP Unlit: 0 Alpha, 1 Premultiply, 2 Additive, 3 Multiply)
            mat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            mat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.One);
            mat.SetFloat("_ZWrite", 0f);
            mat.renderQueue = 3100;
            AssetDatabase.CreateAsset(mat, path);
            Debug.Log("[ArenaLighting] Создан материал конуса луча: " + path);
            return 1;
        }

        // ==================== Раздача пресетов по группам сцены ====================

        private static int ApplyCatalogToSceneGroups(bool openSceneIfNeeded)
        {
            var catalog = AssetDatabase.LoadAssetAtPath<ArenaLightingCatalog>(CatalogPath);
            if (catalog == null) return 0;

            var scene = EditorSceneManager.GetActiveScene();
            if (scene.path != GameScenePath)
            {
                if (!openSceneIfNeeded) return 0;
                scene = EditorSceneManager.OpenScene(GameScenePath, OpenSceneMode.Single);
            }

            var groups = UnityEngine.Object.FindObjectsOfType<ArenaGroup>();
            if (groups.Length == 0)
            {
                // Честно: декор арен в сцене ещё не собран (ArenaManager стоит пустой).
                // Пресеты живут в каталоге и разойдутся по группам при их появлении.
                Debug.Log("[ArenaLighting] ArenaGroup в сцене Game нет — пресеты остались в каталоге, раздавать некому.");
                return 0;
            }

            int fixes = 0;
            foreach (var g in groups)
            {
                string id = g.IsStreet ? "City" : g.Boss.ToString();
                var preset = catalog.Find(id);
                if (preset == null) { Debug.LogWarning("[ArenaLighting] Нет пресета для группы " + g.name + " (" + id + ")"); continue; }
                if (!preset.MatchesGroup(g))
                {
                    preset.ApplyToGroup(g);
                    EditorUtility.SetDirty(g);
                    fixes++;
                }
            }
            if (fixes > 0) EditorSceneManager.SaveScene(scene);
            return fixes;
        }
    }
}
