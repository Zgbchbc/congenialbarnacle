// «Последний рубеж» — редакторный конвейер сценных VFX-объектов (волна №4).
//
// Закрывает долги vfx-artist-2-report §7.1/§7.4, которые нельзя честно
// сериализовать руками в YAML сцены:
//   • «Add Shooting Fx To Scene» — объект ShootingFx с ShootingFxDirector
//     под Managers сцены Game (директор строит эмиттеры/квады сам, §7.4.1).
//     В сцене Game объект уже вставлен волной №4 — пункт идемпотентен.
//   • «Add Debris Dust To Scene» — дочерний объект DebrisDust с
//     ParticleSystem по точным параметрам §7.1 у объекта DebrisPool и
//     назначение PS в поле DebrisPool.dustParticles (без него EmitDust
//     выходил по null-check и пыли разрушения в игре не было).
//   • ApplyAllBatch — то же для batchmode:
//     -executeMethod LastFrontier.EditorTools.VfxSceneSetup.ApplyAllBatch
// Только Editor-код: папка Assets/Editor в рантайм/билд не попадает.

using System.IO;
using LastFrontier.Destruction;
using LastFrontier.VFX;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace LastFrontier.EditorTools
{
    public static class VfxSceneSetup
    {
        private const string GameScenePath = "Assets/Scenes/Game.unity";
        private const string DustTexturePath = "Assets/Art/Textures/Effects/DebrisDust_SoftCircle.png";
        private const string DustMaterialPath = "Assets/Materials/Effects/M_DebrisDust.mat";

        [MenuItem("Last Frontier/VFX/Add Shooting Fx To Scene")]
        public static void AddShootingFxToScene()
        {
            EnsureShootingFx();
            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
        }

        [MenuItem("Last Frontier/VFX/Add Debris Dust To Scene")]
        public static void AddDebrisDustToScene()
        {
            EnsureDebrisDust();
            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
        }

        /// <summary>Точка входа для batchmode: открывает Game, ставит оба объекта, сохраняет.</summary>
        public static void ApplyAllBatch()
        {
            Scene scene = EditorSceneManager.OpenScene(GameScenePath, OpenSceneMode.Single);
            EnsureShootingFx();
            EnsureDebrisDust();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log("[VfxSceneSetup] ShootingFx + DebrisDust применены к сцене Game.");
        }

        // ---------------- ShootingFx (§7.4.1) ----------------

        private static void EnsureShootingFx()
        {
            if (Object.FindObjectOfType<ShootingFxDirector>() != null) return;
            GameObject host = GameObject.Find("Managers");
            if (host == null)
            {
                Debug.LogError("[VfxSceneSetup] В сцене нет объекта Managers.");
                return;
            }
            var go = new GameObject("ShootingFx");
            go.transform.SetParent(host.transform, false);
            go.AddComponent<ShootingFxDirector>();
            Debug.Log("[VfxSceneSetup] ShootingFx создан под Managers.");
        }

        // ---------------- DebrisDust (§7.1) ----------------

        private static void EnsureDebrisDust()
        {
            DebrisPool pool = Object.FindObjectOfType<DebrisPool>();
            if (pool == null)
            {
                Debug.LogError("[VfxSceneSetup] В сцене нет DebrisPool.");
                return;
            }
            Transform existing = pool.transform.Find("DebrisDust");
            GameObject dust = existing != null ? existing.gameObject : new GameObject("DebrisDust");
            if (existing == null) dust.transform.SetParent(pool.transform, false);
            dust.transform.localPosition = Vector3.zero;

            var ps = dust.GetComponent<ParticleSystem>();
            if (ps == null) ps = dust.AddComponent<ParticleSystem>();
            ConfigureDust(ps);

            var so = new SerializedObject(pool);
            var prop = so.FindProperty("dustParticles");
            if (prop != null)
            {
                prop.objectReferenceValue = ps;
                so.ApplyModifiedProperties();
            }
            else
            {
                Debug.LogError("[VfxSceneSetup] Поле dustParticles у DebrisPool не найдено.");
            }
            Debug.Log("[VfxSceneSetup] DebrisDust настроен и назначен в DebrisPool.dustParticles.");
        }

        private static void ConfigureDust(ParticleSystem ps)
        {
            var main = ps.main;
            main.duration = 1.0f;
            main.loop = true;
            main.playOnAwake = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.5f, 0.9f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.4f, 1.0f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.18f, 0.35f);
            // #B9B2A4, alpha 0.55
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(185f / 255f, 178f / 255f, 164f / 255f, 0.55f));
            main.gravityModifier = 0.10f;
            main.maxParticles = 400;
            main.simulationSpace = ParticleSystemSimulationSpace.World;

            var emission = ps.emission;
            emission.rateOverTime = 0f; // эмиссия только Emit() из кода DebrisPool

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.10f;

            var color = ps.colorOverLifetime;
            color.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
            color.color = new ParticleSystem.MinMaxGradient(grad);

            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f,
                new AnimationCurve(new Keyframe(0f, 0.7f), new Keyframe(1f, 1.8f)));

            var rotation = ps.rotationOverLifetime;
            rotation.enabled = true;
            rotation.z = new ParticleSystem.MinMaxCurve(-Mathf.PI / 2f, Mathf.PI / 2f); // ±90°/с

            var lights = ps.lights;
            lights.enabled = false;
            var trails = ps.trails;
            trails.enabled = false;
            var collision = ps.collision;
            collision.enabled = false;

            var renderer = ps.GetComponent<ParticleSystemRenderer>();
            if (renderer != null)
            {
                renderer.renderMode = ParticleSystemRenderMode.Billboard;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                renderer.sharedMaterial = LoadOrCreateDustMaterial();
            }
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        }

        private static Material LoadOrCreateDustMaterial()
        {
            var mat = AssetDatabase.LoadAssetAtPath<Material>(DustMaterialPath);
            if (mat != null) return mat;

            EnsureFolder(Path.GetDirectoryName(DustMaterialPath).Replace('\\', '/'));
            EnsureFolder(Path.GetDirectoryName(DustTexturePath).Replace('\\', '/'));

            // Процедурный soft-circle: радиальный градиент 64x64 (до атласа текстурных агентов).
            if (!File.Exists(DustTexturePath))
            {
                var tex = new Texture2D(64, 64, TextureFormat.RGBA32, false);
                var px = new Color32[64 * 64];
                for (int y = 0; y < 64; y++)
                for (int x = 0; x < 64; x++)
                {
                    float d = Vector2.Distance(new Vector2(x, y), new Vector2(31.5f, 31.5f)) / 31.5f;
                    float a = Mathf.Clamp01(1f - d);
                    a = a * a * (3f - 2f * a); // smoothstep
                    px[y * 64 + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255f));
                }
                tex.SetPixels32(px);
                tex.Apply();
                File.WriteAllBytes(DustTexturePath, tex.EncodeToPNG());
                Object.DestroyImmediate(tex);
                AssetDatabase.ImportAsset(DustTexturePath);
            }

            Shader shader = Shader.Find("Particles/Standard Unlit");
            if (shader == null) shader = Shader.Find("Sprites/Default");
            mat = new Material(shader) { name = "M_DebrisDust" };
            var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(DustTexturePath);
            if (texture != null)
            {
                mat.SetTexture("_MainTex", texture);
                mat.mainTexture = texture;
            }
            mat.renderQueue = 2995; // ниже телеграфов (3000) — §7.1
            AssetDatabase.CreateAsset(mat, DustMaterialPath);
            AssetDatabase.SaveAssets();
            return mat;
        }

        private static void EnsureFolder(string assetFolder)
        {
            if (AssetDatabase.IsValidFolder(assetFolder)) return;
            string parent = Path.GetDirectoryName(assetFolder).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(assetFolder));
        }
    }
}
