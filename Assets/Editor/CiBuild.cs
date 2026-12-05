// «Последний рубеж» — CI-сборка Android APK.
// Вызывается из GitHub Actions: game-ci/unity-builder, buildMethod =
// LastFrontier.Editor.CiBuild.BuildAndroid (см. .github/workflows/build.yml).
//
// Зачем нужен: у игрока нет ПК, проект никто руками в редакторе не «дожимает»,
// поэтому ВСЕ критичные PlayerSettings фиксируются здесь перед каждой сборкой:
// IL2CPP, только ARM64, minSdk 24 / targetSdk 34, портретная ориентация,
// bundle id, версия и подпись из секретов (переменные окружения).
//
// Подпись: keystore приходит base64-строкой в ANDROID_KEYSTORE_BASE64,
// декодируется во временный файл Library/ (в репозиторий НЕ попадает).

using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace LastFrontier.Editor
{
    public static class CiBuild
    {
        private const string OutputDir = "build/Android";
        private const string ApkName = "LastFrontier.apk";
        private const string BundleId = "com.wright.lastfrontier";

        public static void BuildAndroid()
        {
            ApplyPlayerSettings();
            ApplySigning();

            string[] scenes = EditorBuildSettings.scenes
                .Where(s => s.enabled && !string.IsNullOrEmpty(s.path))
                .Select(s => s.path)
                .ToArray();

            if (scenes.Length == 0)
            {
                // Сцен в Build Settings пока нет: честно падаем с понятной причиной,
                // а не собираем пустой APK. См. чек-лист в unity-cloud-build.md.
                throw new InvalidOperationException(
                    "CiBuild: в EditorBuildSettings нет ни одной включённой сцены. " +
                    "Добавьте главную сцену (Assets/Scenes) в Build Settings и закоммитьте " +
                    "ProjectSettings/EditorBuildSettings.asset.");
            }

            Directory.CreateDirectory(OutputDir);
            string outputPath = Path.Combine(OutputDir, ApkName);

            var options = new BuildPlayerOptions
            {
                scenes = scenes,
                locationPathName = outputPath,
                target = BuildTarget.Android,
                targetGroup = BuildTargetGroup.Android,
                options = BuildOptions.None,
            };

            BuildReport report = BuildPipeline.BuildPlayer(options);
            if (report.summary.result != BuildResult.Succeeded)
            {
                throw new InvalidOperationException(
                    $"CiBuild: сборка завершилась со статусом {report.summary.result}, " +
                    $"ошибок: {report.summary.totalErrors}. См. лог запуска GitHub Actions.");
            }

            Debug.Log($"CiBuild: OK — {outputPath}, размер {report.summary.totalSize} байт, " +
                      $"версия {PlayerSettings.bundleVersion} (code {PlayerSettings.Android.bundleVersionCode}).");
        }

        private static void ApplyPlayerSettings()
        {
            PlayerSettings.companyName = "Wright";
            PlayerSettings.productName = "Last Frontier";
            PlayerSettings.SetApplicationIdentifier(BuildTargetGroup.Android, BundleId);

            // Версия: имя — из LF_VERSION_NAME, код — номер запуска Actions (всегда растёт).
            string versionName = System.Environment.GetEnvironmentVariable("LF_VERSION_NAME");
            if (!string.IsNullOrEmpty(versionName))
                PlayerSettings.bundleVersion = versionName;

            string versionCode = System.Environment.GetEnvironmentVariable("LF_VERSION_CODE");
            if (int.TryParse(versionCode, out int code) && code > 0)
                PlayerSettings.Android.bundleVersionCode = code;

            // Производительность и совместимость: IL2CPP + только ARM64
            // (Google Play требует 64 бита; Mono/ARMv7 не используем).
            PlayerSettings.SetScriptingBackend(BuildTargetGroup.Android, ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;

            PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel24;
            PlayerSettings.Android.targetSdkVersion = AndroidSdkVersions.AndroidApiLevel34;

            // Игра — строго портретная, в одну руку.
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.Portrait;
            PlayerSettings.allowedAutorotateToPortrait = true;
            PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
            PlayerSettings.allowedAutorotateToLandscapeLeft = false;
            PlayerSettings.allowedAutorotateToLandscapeRight = false;

            // URP: линейное цветовое пространство фиксируем в проекте, не в CI.
            PlayerSettings.Android.useAPKExpansionFiles = false;
        }

        private static void ApplySigning()
        {
            string base64 = System.Environment.GetEnvironmentVariable("ANDROID_KEYSTORE_BASE64");
            string storePass = System.Environment.GetEnvironmentVariable("ANDROID_KEYSTORE_PASS");
            string alias = System.Environment.GetEnvironmentVariable("ANDROID_KEY_ALIAS");
            string aliasPass = System.Environment.GetEnvironmentVariable("ANDROID_KEY_ALIAS_PASS");

            if (string.IsNullOrEmpty(base64) || string.IsNullOrEmpty(storePass) ||
                string.IsNullOrEmpty(alias) || string.IsNullOrEmpty(aliasPass))
            {
                throw new InvalidOperationException(
                    "CiBuild: не заданы секреты подписи ANDROID_KEYSTORE_BASE64 / " +
                    "ANDROID_KEYSTORE_PASS / ANDROID_KEY_ALIAS / ANDROID_KEY_ALIAS_PASS. " +
                    "См. unity-cloud-build.md, раздел 5.");
            }

            string keystorePath = Path.GetFullPath(Path.Combine("Library", "ci-keystore.keystore"));
            File.WriteAllBytes(keystorePath, Convert.FromBase64String(base64));

            PlayerSettings.Android.useCustomKeystore = true;
            PlayerSettings.Android.keystoreName = keystorePath;
            PlayerSettings.Android.keystorePass = storePass;
            PlayerSettings.Android.keyaliasName = alias;
            PlayerSettings.Android.keyaliasPass = aliasPass;
        }
    }
}
