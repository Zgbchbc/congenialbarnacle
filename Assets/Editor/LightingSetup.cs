// «Последний рубеж» — художник по свету: воспроизводимая настройка ДНЕВНОЙ сцены Game.
//
// Что делает (меню Last Frontier ▸ Lighting ▸ Apply Daylight, либо batch:
// -executeMethod LastFrontier.Editor.LightingSetup.ApplyAllBatch):
//   1) Создаёт/обновляет дневной скайбокс-материал (шейдер
//      LastFrontier/Skybox/Daylight Gradient, 4 стопа канона, диск солнца выкл.)
//      и назначает его сцене Game.
//   2) Выставляет RenderSettings по канону unity-art-direction §2.1:
//      ambient Gradient #7FB2E0/#BCCBD8/#8A7F70 ×1.0, туман Linear 34/95 #C3D5E4,
//      отражения = Skybox ×1.0.
//   3) Солнце «Sun»: цвет #FFF3DC, intensity 3.0, rotation (50, -30, 0).
//      Это БУКВАЛЬНЫЙ канон §2.1: он писан под камеру, смотрящую в +Z, —
//      после фикса ориентации кадра (2026-12-03, камера yaw 180 → 0)
//      именно так камера Game и смотрит. Прежний yaw 150 был компенсацией
//      под зеркальную камеру -Z и больше не нужен. Намерение канона
//      сохранено 1:1 по экрану: солнце за спиной камеры сверху-справа,
//      тени падают влево-вперёд (unity-textures-design-daylight §3.1/§9).
//      Расчёт — scene-orientation-fix.md §3.
//   4) Создаёт Volume Profile дня (ACES, Post Exposure 0.15 ≈ ×1.25,
//      White Balance -4, Bloom 1.0/0.25, Vignette 0.18) и глобальный Volume
//      в сцене; включает post-processing на Main Camera.
//   5) Настраивает URP-ступени: High — канон (2048, 2 каскада, 40 м, soft),
//      Medium — СТУПЕНЬ ПОСТАВКИ на A55 (Android default = Medium), поэтому её
//      тени подняты до 2048/2 каскада (иначе кадр на устройстве Wright не
//      соответствует канону), Low — без теней (канон, blob-подложки).
//      Additional Lights — Off и Per Object Limit 0 на всех ступенях (канон:
//      в сцене один направленный свет; вспышки/дуги/прожекторы — emissive).
//   6) Ставит Reflection Probe дня (Realtime/OnAwake, 128) на поле боя:
//      Environment Reflections = Skybox уже дают небо, probe добавляет
//      локальные отражения земли/зданий в металл и мокрый асфальт.
//   7) Пытается назначить LightingSettings без GI (сцена полностью динамическая;
//      шаг опционален и не может уронить остальные).
//
// Геометрию и геймплей НЕ трогает. Идемпотентно: повторный прогон обновляет
// существующие ассеты/объекты, а не плодит дубли.

using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace LastFrontier.Editor
{
    public static class LightingSetup
    {
        private const string GameScenePath = "Assets/Scenes/Game.unity";
        private const string SettingsRoot = "Assets/Settings";
        private const string SkyboxMaterialPath = SettingsRoot + "/DaylightSkybox.mat";
        private const string VolumeProfilePath = SettingsRoot + "/DaylightVolumeProfile.asset";
        private const string LightingSettingsPath = "Assets/Scenes/GameLightingSettings.lighting";
        private const string SkyboxShaderName = "LastFrontier/Skybox/Daylight Gradient";

        // ---------- Канон дня (unity-art-direction §2.1, daylight §1) ----------
        private static readonly Color SunColor = Hex("#FFF3DC");
        private const float SunIntensity = 3.0f;
        private static readonly Vector3 SunEuler = new Vector3(50f, -30f, 0f); // см. шапку файла про yaw

        private static readonly Color AmbientSky = Hex("#7FB2E0");
        private static readonly Color AmbientEquator = Hex("#BCCBD8");
        private static readonly Color AmbientGround = Hex("#8A7F70");
        private const float AmbientIntensity = 1.0f;

        private static readonly Color FogColorCity = Hex("#C3D5E4");
        private const float FogStart = 34f;
        private const float FogEnd = 95f;

        private static readonly Color SkyZenith = Hex("#5E9BD6");
        private static readonly Color SkyMid = Hex("#8FB9DF");
        private static readonly Color SkyLow = Hex("#C3D5E4"); // == туман: сшивка неба и дымки
        private static readonly Color SkyHorizon = Hex("#CFE0EC");

        private const float PostExposure = 0.15f;   // ≈ ×1.25 линейно (канон)
        private const float WhiteBalanceTemp = -4f; // канон daylight §1
        private const float BloomThreshold = 1.0f;
        private const float BloomIntensity = 0.25f;
        private const float VignetteIntensity = 0.18f;
        private const float VignetteSmoothness = 0.4f;

        private static Color Hex(string hex)
        {
            Color c;
            if (!ColorUtility.TryParseHtmlString(hex, out c))
                throw new ArgumentException("Bad hex color: " + hex);
            return c;
        }

        // ============================== Точки входа ==============================

        [MenuItem("Last Frontier/Lighting/Apply Daylight to Game Scene")]
        public static void ApplyDaylightMenu()
        {
            Scene scene = SceneManager.GetActiveScene();
            if (scene.path != GameScenePath)
            {
                Debug.LogError("[Lighting] Активна не сцена Game (" + scene.path + "). Откройте " + GameScenePath + " и повторите.");
                return;
            }
            ApplyToActiveScene();
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
            Debug.Log("[Lighting] Дневной свет применён к сцене Game и сохранён.");
        }

        /// <summary>Batch-вход для CI/ручного прогона без GUI.</summary>
        public static void ApplyAllBatch()
        {
            Scene scene = EditorSceneManager.OpenScene(GameScenePath, OpenSceneMode.Single);
            ApplyToActiveScene();
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
            Debug.Log("[Lighting] ApplyAllBatch завершён.");
        }

        [MenuItem("Last Frontier/Lighting/Configure URP Tiers Only")]
        public static void ConfigureTiersMenu()
        {
            ConfigureUrpTiers();
            AssetDatabase.SaveAssets();
            Debug.Log("[Lighting] URP-ступени настроены.");
        }

        // ============================== Сцена ==============================

        public static void ApplyToActiveScene()
        {
            Material skybox = EnsureSkyboxMaterial();
            ConfigureRenderSettings(skybox);
            Light sun = ConfigureSun();
            if (sun != null)
                RenderSettings.sun = sun;
            EnsureGlobalVolume();
            ConfigureMainCamera();
            EnsureReflectionProbe();
            TryAssignLightingSettings();
            ConfigureUrpTiers();
        }

        private static Material EnsureSkyboxMaterial()
        {
            Shader shader = Shader.Find(SkyboxShaderName);
            if (shader == null)
                throw new InvalidOperationException("[Lighting] Не найден шейдер " + SkyboxShaderName + " (Assets/Shaders/DaylightSkybox.shader).");

            Material mat = AssetDatabase.LoadAssetAtPath<Material>(SkyboxMaterialPath);
            if (mat == null)
            {
                mat = new Material(shader) { name = "DaylightSkybox" };
                AssetDatabase.CreateAsset(mat, SkyboxMaterialPath);
            }
            else if (mat.shader != shader)
            {
                mat.shader = shader;
            }

            // Цвета материала — в линейном пространстве проекта: hex (sRGB) -> Color.linear.
            mat.SetColor("_ZenithColor", SkyZenith.linear);
            mat.SetColor("_MidColor", SkyMid.linear);
            mat.SetColor("_LowColor", SkyLow.linear);
            mat.SetColor("_HorizonColor", SkyHorizon.linear);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static void ConfigureRenderSettings(Material skybox)
        {
            RenderSettings.skybox = skybox;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = AmbientSky;
            RenderSettings.ambientEquatorColor = AmbientEquator;
            RenderSettings.ambientGroundColor = AmbientGround;
            RenderSettings.ambientIntensity = AmbientIntensity;
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Skybox;
            RenderSettings.reflectionIntensity = 1.0f;

            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = FogColorCity;
            RenderSettings.fogStartDistance = FogStart;
            RenderSettings.fogEndDistance = FogEnd;
        }

        private static Light ConfigureSun()
        {
            Light sun = null;
            foreach (Light l in UnityEngine.Object.FindObjectsOfType<Light>())
            {
                if (l.type == LightType.Directional && l.gameObject.name == "Sun")
                {
                    sun = l;
                    break;
                }
            }
            if (sun == null)
            {
                foreach (Light l in UnityEngine.Object.FindObjectsOfType<Light>())
                {
                    if (l.type == LightType.Directional)
                    {
                        sun = l;
                        break;
                    }
                }
            }
            if (sun == null)
            {
                Debug.LogWarning("[Lighting] Directional Light в сцене не найден — солнце не настроено.");
                return null;
            }

            sun.transform.rotation = Quaternion.Euler(SunEuler);
            sun.color = SunColor;
            sun.intensity = SunIntensity;
            sun.shadows = LightShadows.Soft;
            sun.shadowBias = 0.5f;       // пара к m_ShadowDepthBias URP-ассетов
            sun.shadowNormalBias = 1.0f; // пара к m_ShadowNormalBias URP-ассетов
            EditorUtility.SetDirty(sun);
            EditorUtility.SetDirty(sun.transform);
            return sun;
        }

        private static VolumeProfile EnsureVolumeProfile()
        {
            VolumeProfile profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(VolumeProfilePath);
            if (profile == null)
            {
                profile = ScriptableObject.CreateInstance<VolumeProfile>();
                AssetDatabase.CreateAsset(profile, VolumeProfilePath);
            }

            Tonemapping tonemapping;
            if (!profile.TryGet(out tonemapping))
                tonemapping = profile.Add<Tonemapping>(true);
            tonemapping.active = true;
            tonemapping.mode.overrideState = true;
            tonemapping.mode.value = TonemappingMode.ACES;

            ColorAdjustments colorAdj;
            if (!profile.TryGet(out colorAdj))
                colorAdj = profile.Add<ColorAdjustments>(true);
            colorAdj.active = true;
            colorAdj.postExposure.overrideState = true;
            colorAdj.postExposure.value = PostExposure;

            WhiteBalance whiteBalance;
            if (!profile.TryGet(out whiteBalance))
                whiteBalance = profile.Add<WhiteBalance>(true);
            whiteBalance.active = true;
            whiteBalance.temperature.overrideState = true;
            whiteBalance.temperature.value = WhiteBalanceTemp;

            Bloom bloom;
            if (!profile.TryGet(out bloom))
                bloom = profile.Add<Bloom>(true);
            bloom.active = true;
            bloom.threshold.overrideState = true;
            bloom.threshold.value = BloomThreshold;
            bloom.intensity.overrideState = true;
            bloom.intensity.value = BloomIntensity;

            Vignette vignette;
            if (!profile.TryGet(out vignette))
                vignette = profile.Add<Vignette>(true);
            vignette.active = true;
            vignette.intensity.overrideState = true;
            vignette.intensity.value = VignetteIntensity;
            vignette.smoothness.overrideState = true;
            vignette.smoothness.value = VignetteSmoothness;

            EditorUtility.SetDirty(profile);
            return profile;
        }

        private static void EnsureGlobalVolume()
        {
            VolumeProfile profile = EnsureVolumeProfile();
            Volume volume = null;
            foreach (Volume v in UnityEngine.Object.FindObjectsOfType<Volume>())
            {
                if (v.isGlobal)
                {
                    volume = v;
                    break;
                }
            }
            if (volume == null)
            {
                var go = new GameObject("Global Volume");
                volume = go.AddComponent<Volume>();
                volume.isGlobal = true;
            }
            volume.priority = 0f;
            volume.sharedProfile = profile;
            EditorUtility.SetDirty(volume);
        }

        private static void ConfigureMainCamera()
        {
            Camera cam = Camera.main;
            if (cam == null)
            {
                Debug.LogWarning("[Lighting] Main Camera не найдена — post-processing не включён.");
                return;
            }
            var data = cam.GetComponent<UniversalAdditionalCameraData>();
            if (data == null)
                data = cam.gameObject.AddComponent<UniversalAdditionalCameraData>();
            data.renderPostProcessing = true;
            data.antialiasing = AntialiasingMode.None; // MSAA берётся из URP-ассета ступени, SMAA/FXAA каноном запрещены
            EditorUtility.SetDirty(data);
        }

        private static void EnsureReflectionProbe()
        {
            ReflectionProbe probe = null;
            foreach (ReflectionProbe p in UnityEngine.Object.FindObjectsOfType<ReflectionProbe>())
            {
                if (p.gameObject.name == "Daylight Reflection Probe")
                {
                    probe = p;
                    break;
                }
            }
            if (probe == null)
            {
                var go = new GameObject("Daylight Reflection Probe");
                go.transform.position = new Vector3(0f, 3f, -10f); // центр поля боя
                probe = go.AddComponent<ReflectionProbe>();
            }
            probe.mode = ReflectionProbeMode.Realtime;
            probe.refreshMode = ReflectionProbeRefreshMode.OnAwake; // один рендер куба на старт забега
            probe.resolution = 128;
            probe.hdr = true;
            probe.boxProjection = false;
            probe.size = new Vector3(40f, 14f, 48f);
            probe.center = Vector3.zero;
            probe.nearClipPlane = 0.3f;
            probe.farClipPlane = 120f;
            probe.intensity = 1.0f;
            EditorUtility.SetDirty(probe);
        }

        private static void TryAssignLightingSettings()
        {
            try
            {
                LightingSettings settings = AssetDatabase.LoadAssetAtPath<LightingSettings>(LightingSettingsPath);
                if (settings == null)
                {
                    settings = ScriptableObject.CreateInstance<LightingSettings>();
                    AssetDatabase.CreateAsset(settings, LightingSettingsPath);
                }
                // Сцена полностью динамическая: запечённый и realtime GI не используются.
                var so = new SerializedObject(settings);
                SetBoolIfPresent(so, "m_EnableBakedLightmaps", false);
                SetBoolIfPresent(so, "m_EnableRealtimeLightmaps", false);
                SetBoolIfPresent(so, "m_AutoGenerate", false);
                so.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(settings);
                Lightmapping.SetLightingSettingsForScene(SceneManager.GetActiveScene(), settings);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Lighting] LightingSettings не назначен (не критично): " + e.Message);
            }
        }

        private static void SetBoolIfPresent(SerializedObject so, string property, bool value)
        {
            SerializedProperty p = so.FindProperty(property);
            if (p != null)
                p.boolValue = value;
        }

        // ============================== URP-ступени ==============================

        private static void ConfigureUrpTiers()
        {
            // High — канон арт-дирекшна §1 без изменений.
            ConfigureTier(SettingsRoot + "/URP_High.asset",
                mainLightShadows: true, shadowmapResolution: 2048, shadowDistance: 40f,
                cascadeCount: 2, softShadows: true, msaa: 4);
            // Medium — ступень поставки на Samsung A55 (QualitySettings: Android default = 1 = Medium).
            // Тени подняты до уровня канона High (2048 / 2 каскада), иначе финальный
            // дневной кадр на устройстве Wright не соответствует канону. Soft — выкл.
            // (цена + телеграф-тень машины Гиганта читается резче, daylight §3.3).
            ConfigureTier(SettingsRoot + "/URP_Medium.asset",
                mainLightShadows: true, shadowmapResolution: 2048, shadowDistance: 40f,
                cascadeCount: 2, softShadows: false, msaa: 2);
            // Low — канон: без shadow map (контакт дают blob-подложки геймплея).
            ConfigureTier(SettingsRoot + "/URP_Low.asset",
                mainLightShadows: false, shadowmapResolution: 512, shadowDistance: 40f,
                cascadeCount: 1, softShadows: false, msaa: 1);
        }

        private static void ConfigureTier(string assetPath, bool mainLightShadows, int shadowmapResolution,
            float shadowDistance, int cascadeCount, bool softShadows, int msaa)
        {
            var asset = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(assetPath);
            if (asset == null)
            {
                Debug.LogWarning("[Lighting] URP-ассет не найден: " + assetPath);
                return;
            }
            var so = new SerializedObject(asset);
            SetBoolIfPresent(so, "m_SupportsHDR", true);
            SetBoolIfPresent(so, "m_MainLightShadowsSupported", mainLightShadows);
            SetBoolIfPresent(so, "m_AnyShadowsSupported", mainLightShadows);
            SetBoolIfPresent(so, "m_SoftShadowsSupported", softShadows);
            SetIntIfPresent(so, "m_MainLightShadowmapResolution", shadowmapResolution);
            SetIntIfPresent(so, "m_ShadowCascadeCount", cascadeCount);
            SetIntIfPresent(so, "m_AdditionalLightsRenderingMode", 0); // Disabled: один направленный свет (канон)
            SetIntIfPresent(so, "m_AdditionalLightsPerObjectLimit", 0);
            SetIntIfPresent(so, "m_MSAA", msaa); // enum MsaaQuality: 1=Off, 2=2x, 4=4x
            SerializedProperty dist = so.FindProperty("m_ShadowDistance");
            if (dist != null)
                dist.floatValue = shadowDistance;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(asset);
        }

        private static void SetIntIfPresent(SerializedObject so, string property, int value)
        {
            SerializedProperty p = so.FindProperty(property);
            if (p != null)
                p.intValue = value;
        }
    }
}
