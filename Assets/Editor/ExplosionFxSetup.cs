using System.IO;
using LastFrontier.VFX;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace LastFrontier.EditorTools
{
    /// <summary>
    /// Редакторный конвейер VFX взрывов (v3-vfx-tech §8, паттерн MaterialIntegration):
    ///  • «Create Library Asset» — создаёт ExplosionFxLibrary.asset с дефолтными
    ///    профилями §6 в Assets/ScriptableObjects/VFX/;
    ///  • «Add Director To Scene» — ставит ExplosionFxDirector на объект Managers
    ///    открытой сцены (в сцене Game это корневой объект менеджеров) и подвязывает
    ///    ассет библиотеки, если он уже создан.
    /// Только Editor-код: папка Assets/Editor в рантайм/билд не попадает.
    /// Директор полностью работает и без этих шагов (встроенные дефолты, ноль ассетов).
    /// </summary>
    public static class ExplosionFxSetup
    {
        private const string LibraryFolder = "Assets/ScriptableObjects/VFX";
        private const string LibraryPath = LibraryFolder + "/ExplosionFxLibrary.asset";
        private const string HostObjectName = "Managers";

        [MenuItem("Last Frontier/VFX/Create Library Asset")]
        public static void CreateLibraryAsset()
        {
            var existing = AssetDatabase.LoadAssetAtPath<ExplosionFxLibrary>(LibraryPath);
            if (existing != null)
            {
                Selection.activeObject = existing;
                EditorGUIUtility.PingObject(existing);
                Debug.Log("[ExplosionFx] Библиотека уже существует: " + LibraryPath);
                return;
            }

            EnsureFolder(LibraryFolder);
            var lib = ScriptableObject.CreateInstance<ExplosionFxLibrary>();
            lib.Profiles = ExplosionFxLibrary.CreateDefaults();
            AssetDatabase.CreateAsset(lib, LibraryPath);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Selection.activeObject = lib;
            EditorGUIUtility.PingObject(lib);
            Debug.Log("[ExplosionFx] Создана библиотека профилей: " + LibraryPath +
                      " (" + lib.Profiles.Count + " профилей, дефолты v3-vfx-tech §6)");
        }

        [MenuItem("Last Frontier/VFX/Add Director To Scene")]
        public static void AddDirectorToScene()
        {
            Scene scene = SceneManager.GetActiveScene();
            if (!scene.IsValid())
            {
                Debug.LogWarning("[ExplosionFx] Нет открытой сцены — откройте сцену Game и повторите.");
                return;
            }

            GameObject host = GameObject.Find(HostObjectName);
            if (host == null || host.scene != scene)
            {
                host = new GameObject(HostObjectName);
                SceneManager.MoveGameObjectToScene(host, scene);
                Debug.Log("[ExplosionFx] Объект " + HostObjectName + " не найден — создан новый.");
            }

            var director = host.GetComponent<ExplosionFxDirector>();
            if (director == null)
            {
                director = Undo.AddComponent<ExplosionFxDirector>(host);
                Debug.Log("[ExplosionFx] ExplosionFxDirector добавлен на " + HostObjectName + " (сцена " + scene.name + ").");
            }
            else
            {
                Debug.Log("[ExplosionFx] ExplosionFxDirector уже стоит на " + HostObjectName + ".");
            }

            var lib = AssetDatabase.LoadAssetAtPath<ExplosionFxLibrary>(LibraryPath);
            if (lib != null && director.Library == null)
            {
                Undo.RecordObject(director, "Assign Explosion FX Library");
                director.Library = lib;
                EditorUtility.SetDirty(director);
                Debug.Log("[ExplosionFx] Библиотека подвязана к директору: " + LibraryPath);
            }

            Selection.activeObject = host;
            EditorGUIUtility.PingObject(host);
            EditorSceneManager.MarkSceneDirty(scene);
        }

        private static void EnsureFolder(string assetFolder)
        {
            if (AssetDatabase.IsValidFolder(assetFolder)) return;
            string parent = Path.GetDirectoryName(assetFolder).Replace('\\', '/');
            string leaf = Path.GetFileName(assetFolder);
            if (!AssetDatabase.IsValidFolder(parent)) EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, leaf);
        }
    }
}
