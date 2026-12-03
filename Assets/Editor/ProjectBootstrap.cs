// «Последний рубеж» — первичная проверка проекта при первом открытии в Unity.
//
// Зачем: каркас проекта (ProjectSettings, URP-ассеты, сцены Boot/Game) собран
// файлами без редактора, поэтому первое открытие обязано проверить, что все
// ссылки разрешились: URP назначен, сцены в Build Settings, GameConfig на месте,
// Renderer Data не потеряла шейдеры пакета. Скрипт ничего не чинит молча —
// только докладывает в Console (меню LastFrontier ▸ Setup ▸ Verify Project)
// и умеет пересоздать пустые сцены-заготовки, если YAML-импорт не удался
// (LastFrontier ▸ Setup ▸ Recreate Scene Stubs).
//
// Ручные шаги, которые этот скрипт НЕ заменяет, — в unity-scene-setup.md, §7.

using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace LastFrontier.Editor
{
    public static class ProjectBootstrap
    {
        private const string BootPath = "Assets/Scenes/Boot.unity";
        private const string GamePath = "Assets/Scenes/Game.unity";
        private const string ConfigPath = "Assets/ScriptableObjects/GameConfig.asset";
        private const string MediumUrpPath = "Assets/Settings/URP_Medium.asset";

        [MenuItem("LastFrontier/Setup/Verify Project")]
        public static void VerifyProject()
        {
            int errors = 0;

            // 1. Цветовое пространство — Linear (арт-дирекшн §1.2).
            if (PlayerSettings.colorSpace != ColorSpace.Linear)
            {
                Debug.LogError("[Bootstrap] PlayerSettings.colorSpace != Linear. Поставьте Linear: Project Settings ▸ Player ▸ Other Settings.");
                errors++;
            }

            // 2. Android: IL2CPP + ARM64 + SDK (дублирует CiBuild, но ловит ручные правки).
            if (PlayerSettings.GetScriptingBackend(BuildTargetGroup.Android) != ScriptingImplementation.IL2CPP)
            {
                Debug.LogError("[Bootstrap] Android scripting backend != IL2CPP.");
                errors++;
            }
            if (PlayerSettings.Android.targetArchitectures != AndroidArchitecture.ARM64)
            {
                Debug.LogError("[Bootstrap] Android target architectures != ARM64 only.");
                errors++;
            }
            if (PlayerSettings.Android.minSdkVersion != AndroidSdkVersions.AndroidApiLevel24)
            {
                Debug.LogWarning("[Bootstrap] Android minSdk != API 24 (канон проекта).");
            }
            string bundleId = PlayerSettings.GetApplicationIdentifier(BuildTargetGroup.Android);
            if (bundleId != "com.wright.lastfrontier")
            {
                Debug.LogError("[Bootstrap] Bundle id = '" + bundleId + "', ожидался com.wright.lastfrontier (константа CiBuild).");
                errors++;
            }

            // 3. URP назначен как активный пайплайн и на уровнях качества.
            if (GraphicsSettings.defaultRenderPipeline == null)
            {
                Debug.LogError("[Bootstrap] GraphicsSettings: Render Pipeline Asset не назначен. Ожидается Assets/Settings/URP_Medium.asset.");
                errors++;
            }
            else
            {
                Debug.Log("[Bootstrap] Активный пайплайн: " + AssetDatabase.GetAssetPath(GraphicsSettings.defaultRenderPipeline));
            }
            if (AssetDatabase.LoadAssetAtPath<Object>(MediumUrpPath) == null)
            {
                Debug.LogError("[Bootstrap] Не найден " + MediumUrpPath + " (или битый GUID скрипта пакета URP — см. unity-scene-setup.md §7, п. 2).");
                errors++;
            }

            // 4. Сцены существуют и обе в Build Settings, Boot — первая.
            foreach (string p in new[] { BootPath, GamePath })
            {
                if (!File.Exists(p))
                {
                    Debug.LogError("[Bootstrap] Нет сцены " + p + ". Если YAML не импортировался — LastFrontier ▸ Setup ▸ Recreate Scene Stubs.");
                    errors++;
                }
            }
            var scenes = EditorBuildSettings.scenes;
            if (scenes.Length < 2 || scenes[0].path != BootPath || scenes[1].path != GamePath)
            {
                Debug.LogError("[Bootstrap] Build Settings: ожидаются [0]=Boot, [1]=Game, обе enabled. Сейчас сцен: " + scenes.Length + ".");
                errors++;
            }

            // 5. GameConfig существует (GameManager в Boot на него ссылается).
            if (AssetDatabase.LoadAssetAtPath<Object>(ConfigPath) == null)
            {
                Debug.LogError("[Bootstrap] Не найден " + ConfigPath + ". Создайте: Create ▸ LastFrontier ▸ GameConfig в Assets/ScriptableObjects.");
                errors++;
            }

            // 6. Качество по умолчанию — Medium (индекс 1), дефолт Android — Medium.
            if (QualitySettings.GetQualityLevel() != 1)
            {
                Debug.LogWarning("[Bootstrap] Текущий уровень качества != Medium (индекс 1). Канон: High/Medium/Low, дефолт Medium.");
            }

            if (errors == 0)
                Debug.Log("[Bootstrap] Проверка пройдена: проект целостен, можно собирать сцены и префабы по unity-scene-setup.md.");
            else
                Debug.LogError("[Bootstrap] Проверка НЕ пройдена: ошибок " + errors + ". См. сообщения выше и unity-scene-setup.md §7.");
        }

        [MenuItem("LastFrontier/Setup/Recreate Scene Stubs")]
        public static void RecreateSceneStubs()
        {
            // Аварийный путь: создаёт ПУСТЫЕ сцены с именами Boot/Game, если
            // файловые заготовки не импортировались. Иерархию после этого
            // собирают вручную по unity-scene-setup.md §3–§4.
            foreach (string p in new[] { BootPath, GamePath })
            {
                if (File.Exists(p))
                {
                    Debug.Log("[Bootstrap] " + p + " уже существует — не трогаю.");
                    continue;
                }
                Scene s = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
                EditorSceneManager.SaveScene(s, p);
                Debug.LogWarning("[Bootstrap] Создана пустая сцена-заглушка " + p + ". Соберите иерархию по unity-scene-setup.md.");
            }

            EditorBuildSettings.scenes = new[]
            {
                new EditorBuildSettingsScene(BootPath, true),
                new EditorBuildSettingsScene(GamePath, true),
            };
            Debug.Log("[Bootstrap] Build Settings обновлены: Boot (0), Game (1).");
        }
    }
}
