// «Последний рубеж» — сборщик сцены Game в компоновке v3.
//
// Что делает (меню Last Frontier ▸ Scene V3 ▸ Build Game Scene V3, либо batch:
// -executeMethod LastFrontier.Editor.SceneBuilderV3.BuildSceneBatch):
//   0) СЛОИ: заводит Enemy(8) / World(9) / ZoneBounds(10) в TagManager —
//      ПЕРВЫМ шагом (аудит код-тестера: маски снарядов и стены зоны имеют
//      смысл только поверх существующих слоёв; ZoneBoundsWalls резолвит слой
//      по имени в Awake и без слоя молча падает на Default).
//   1) Убирает компоновку v2: объекты Column (стенд слева) и Gates из World,
//      компонент ColumnGateLink — из всей сцены (ColumnExhaustedLink удалён
//      из проекта: EXHAUSTED в v3 — зона колоды/очереди наград)
//      (ColumnGateLink.Awake перехватывал AimController.ColumnTarget под
//      старые объекты; в v3 прицелом владеет AimController через
//      RewardColumnRow.ActiveColumnChanged).
//   2) Ставит системы v3: SquadCoordinator, RewardRow (RewardColumnRow +
//      RewardGranter), ZoneBounds + ZoneBoundsWalls + видимый Divider,
//      ExplosionFxDirector на Managers (+библиотека профилей), BossHealthBar
//      под Canvas, Daylight Reflection Probe (спека LightingSetup).
//   3) Собирает префаб PF_RewardColumn (RewardColumn + коллайдер 0.95×3.4 +
//      ColumnGroup/ColumnStatic + гнездо визуала с RomanColumn_S0 +
//      ColumnRewardSign + точки фрагментов + префабы фрагментов).
//   4) Включает и связывает существующие компоненты (AimController,
//      WeaponCollection+Database, DebrisPool, HudController), назначает
//      WeaponIconSet в CheatPanel и знак колонны.
//   5) Материализует визуалы кадра: FrameCast (герой, 20 помощников по
//      SlotOffsets SquadCoordinator, зомби трёх трасс, гигантский Толстяк,
//      6 колонн ряда) и постройки арены (Transformer ×2 и BusbarBridge —
//      инстансы FBX; TrussTower/TrussBeam/TowerCrane до прохождения гейта —
//      пустые якоря SLOT_*, см. п.11) — посадка на землю ПО НИЖНЕЙ ТОЧКЕ
//      bounds (ноль парящих объектов;
//      на тротуарах groundY = 0.06 — высота квадов MaterialIntegration).
//   6) BuildSceneBatch после сборки вызывает LightingSetup.ApplyAllBatch —
//      дневной свет/скайбокс/пост — часть того же кадра.
//   7) ОРИЕНТАЦИЯ КАДРА (фикс P0 целостного критика, проход №2, 2026-12-03):
//      камера смотрит в +Z (yaw 0, позиция z=-11.6), поэтому экранное право =
//      мировой +X: ряд колонн (x +4.35) — СПРАВА, трассы зомби — СЛЕВА, как в
//      каноне Wright. Игровая математика при этом НЕ зеркалится: HeroZ +6.2 и
//      ZombieSpawnZ -17 — это ИГРОВЫЕ координаты рантайма (герой «дальний» по
//      +Z в мире, но ближний к камере по кадру). FrameCast — стенд: его якоря
//      зеркалятся по Z относительно игровых координат (слот 0 ряда стоит на
//      z=-4.6, спавн-маркеры на +17), X и все константы GameConfig/CombatConfig
//      не тронуты. Солнце при этой камере — буквальный канон (50, -30, 0).
//      EnsureGameCamera и зеркальные Z в BuildAnchorSpecs/маркерах/разделителе
//      держат это воспроизводимо; подробности — scene-orientation-fix.md.
//   8) ВОЛНА ИНТЕГРАЦИИ №2 (смена сборщика №3, 2026-12-04): PF_Projectile
//      подключается в GameManager сцены Boot (_projectilePrefab; пул
//      "projectile" регистрируется в Awake GameManager) — Boot открывается
//      аддитивно, правится и сохраняется, Game при этом не трогается.
//      CasingEjector: префабов стрелков (WeaponController) в проекте пока
//      НЕТ — шаг сканирует Assets/Prefabs и ставит эжектор рядом с
//      контроллером, копируя записи гильз из шаблона PF_CasingEjector;
//      при пустом скане честно логирует, что ставить некуда.
//      BusbarBridge: вместо одиночного визуала якорь получает LODGroup
//      (final/LOD1/LOD2, пороги 0.55/0.22/0.06 — unity-art-direction §8,
//      как в AssetImportRules.BuildLodGroup). Transformer после замены
//      FBX (высота 2.250, низ на нуле) отдельной правки не требует:
//      EnsureFrameCast перезаземляет визуал по bounds текущего FBX.
//   9) СПАВНЕР СУЩНОСТЕЙ (смена сборщика №4, 2026-12-04): EntitySpawner
//      ставится в сцену Game под Managers — рядом с SquadCoordinator.
//      Его XML-док обещает «сцену Boot», но по факту проекта это невозможно:
//      _squad и _aim живут только в Game (AimController держит сериализованные
//      ссылки на RewardColumnRow/WeaponCollection сцены Game и в Boot не
//      переносится), а Start() спавнера при пустом _squad умирает целиком.
//      _pools при этом — PoolManager самой сцены боя (док класса PoolManager:
//      «один на сцену боя»): шаг заводит PoolManager под Managers сцены Game;
//      PoolManager сцены Boot остаётся личным реестром GameManager
//      (пулы projectile/particle), потребителей по ключам между реестрами нет.
//      _heroPrefab/_helperPrefab = PF_Hero/PF_Helper (сборщик префабов);
//      _zombiePrefab/_giantPrefab = PF_Zombie/PF_ZombieGiant (сборщик
//      префабов зомби, 2026-12-04): шаг назначает их, когда ассеты есть,
//      и не трогает поля, если ассетов нет (ручное назначение не сбивается).
//  10) ГИГАНТ С МАШИНОЙ (интеграция, 2026-12-04): GiantDirector +
//      BossWorldAdapter (единственная реализация IBossWorld) под Managers.
//      Директор — ЕДИНЫЙ путь спавна Гиганта-с-машиной (событие: не раньше
//      270 с, никогда при активном боссе); адаптер по OnRunStarted зовёт
//      GiantDirector.Initialize(this), по OnRunEnded — ResetRun. BossManager
//      адаптер НЕ инициализирует (арены сцены пусты — см. BossWorldAdapter).
//      Визуал PF_GiantZombie в якорь Visual ставит EnsureGiantVisuals
//      (ZombieFattyGiant.fbx — плейсхолдер до финальной модели Гиганта).
//  11) ПЕРЕДЕЛКА СЦЕНЫ (приказ Wright «И сцену переделать надо», 2026-12-04;
//      порог приёмки сцены — 80% у целостного критика/скриншот-контроля):
//      камера отодвинута вдоль оси взгляда на 6 м и сдвинута на +0.35 по X,
//      FOV 60 -> 68: ряд колонн читается с ближней колонны (слот 0: центр
//      NDCx +1.57 -> +0.78, знак +1.88 -> +0.88), головы спавна и дальние
//      знаки вернулись в кадр по вертикали; игровые константы не тронуты —
//      меняется только вид (EnsureGameCamera ставит также FOV компонента).
//      Постройки, НЕ прошедшие гейт моделей (TrussTower/TrussBeam/
//      TowerCrane), из кадра убраны: их места держат пустые якоря
//      SLOT_* (Model = null) — замена встанет тем же прогоном, когда
//      модели пройдут гейт; примитивами слоты не затыкаются. Добавлен
//      второй Transformer слева (BLD_Transformer_L) — парная глубина фона
//      к правому. Подробности и таблицы NDC — scene-rework-report.md.
//
// Идемпотентность: повторный прогон ничего не дублирует (поиск по именам,
// визуал в якоре не пересоздаётся, если уже стоит). Финальные модели
// интегратор подставляет заменой FBX по тем же путям Assets/Art/Models —
// якоря и префаб при этом не пересобираются.

using System;
using System.Collections.Generic;
using LastFrontier.Bosses;
using LastFrontier.Combat;
using LastFrontier.Config;
using LastFrontier.Core;
using LastFrontier.Destruction;
using LastFrontier.Entities;
using LastFrontier.Gameplay;
using LastFrontier.Pooling;
using LastFrontier.UI;
using LastFrontier.VFX;
using LastFrontier.Weapons;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace LastFrontier.Editor
{
    public static class SceneBuilderV3
    {
        private const string GameScenePath = "Assets/Scenes/Game.unity";
        private const string GameConfigPath = "Assets/ScriptableObjects/GameConfig.asset";
        private const string WeaponDatabasePath = "Assets/ScriptableObjects/WeaponDatabase.asset";
        private const string IconSetPath = "Assets/ScriptableObjects/WeaponIconSet.asset";
        private const string FxLibraryPath = "Assets/ScriptableObjects/VFX/ExplosionFxLibrary.asset";
        private const string ColumnPrefabPath = "Assets/Prefabs/Gameplay/PF_RewardColumn.prefab";
        private const string BootScenePath = "Assets/Scenes/Boot.unity";
        private const string ProjectilePrefabPath = "Assets/Prefabs/Projectiles/PF_Projectile.prefab";
        private const string CasingTemplatePath = "Assets/Prefabs/Weapons/PF_CasingEjector.prefab";
        private const string HeroPrefabPath = "Assets/Prefabs/Characters/PF_Hero.prefab";
        private const string HelperPrefabPath = "Assets/Prefabs/Characters/PF_Helper.prefab";
        private const string ZombiePrefabPath = "Assets/Prefabs/Zombies/PF_Zombie.prefab";
        private const string GiantPrefabPath = "Assets/Prefabs/Zombies/PF_ZombieGiant.prefab";
        private const string GiantZombiePrefabPath = "Assets/Prefabs/Zombies/PF_GiantZombie.prefab";
        private const string ZombieModelPath = ModelRoot + "/ZombieBase.fbx";
        private const string GiantModelPath = ModelRoot + "/ZombieFattyGiant.fbx";
        private const string HeroModelPath = ModelRoot + "/Hero.fbx";
        private const string BusbarLod1Path = ModelRoot + "/BusbarBridge_LOD1.fbx";
        private const string BusbarLod2Path = ModelRoot + "/BusbarBridge_LOD2.fbx";
        // Пороги LODGroup — unity-art-direction §8 (как AssetImportRules.BuildLodGroup).
        private static readonly float[] LodHeights = { 0.55f, 0.22f, 0.06f };
        private const string FragFolder = "Assets/Prefabs/Gameplay";
        private const string ModelRoot = "Assets/Art/Models";
        private const string ConcreteMatPath = "Assets/Materials/Props/M_ConcreteBase.mat";

        public const int LayerEnemy = 8;
        public const int LayerWorld = 9;
        public const int LayerZoneBounds = 10;

        private const float SidewalkY = 0.06f; // квады тротуаров MaterialIntegration

        // ---------------- точки входа ----------------

        [MenuItem("Last Frontier/Scene V3/Build Game Scene V3")]
        public static void BuildGameSceneMenu()
        {
            BuildGameScene();
            Debug.Log("[SceneV3] Сцена Game собрана в компоновке v3 и сохранена.");
        }

        /// <summary>Batch/Pre-Export: сборка сцены v3 + дневной свет одной цепочкой.</summary>
        public static void BuildSceneBatch()
        {
            BuildGameScene();
            try
            {
                LightingSetup.ApplyAllBatch();
            }
            catch (Exception e)
            {
                Debug.LogError("[SceneV3] LightingSetup.ApplyAllBatch упал (сцена v3 при этом собрана): " + e);
                throw;
            }
            Debug.Log("[SceneV3] BuildSceneBatch завершён: сцена v3 + дневной свет.");
        }

        public static void BuildGameScene()
        {
            EnsureLayers();
            // Boot правится ДО открытия Game в Single (Single закрыл бы
            // аддитивно открытую Boot); метод сам открывает/сохраняет/закрывает.
            EnsureBootProjectilePrefab();
            EnsureCasingEjectors();
            EnsureShooterVisuals();
            EnsureZombieVisuals();
            EnsureGiantVisuals();

            Scene scene = EditorSceneManager.OpenScene(GameScenePath, OpenSceneMode.Single);

            var iconSet = EnsureIconSet();
            var fxLibrary = EnsureFxLibrary();

            RemoveV2(scene);
            EnsureSun();
            EnsureGameCamera(scene);

            var managers = FindRoot(scene, "Managers");
            var canvas = FindRoot(scene, "Canvas");
            var squad = EnsureSquadCoordinator(managers);
            EnsureEntitySpawner(managers, squad);
            var giantDirector = EnsureGiantDirector(managers);
            EnsureBossWorldAdapter(managers, squad, giantDirector);
            var fxDirector = EnsureFxDirector(managers, fxLibrary);
            var row = EnsureRewardRow(scene, squad);
            EnsureZoneBounds(scene);
            EnsureBossHealthBar(canvas);
            EnsureStartScreen(canvas);
            EnsureReflectionProbe(scene);
            EnsureSpawnMarkers(scene);
            WireAndEnable(scene, row, squad, iconSet);
            EnsureColumnPrefab(iconSet);
            EnsureFrameCast(scene);

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
        }

        // ---------------- 0. Слои ----------------

        public static void EnsureLayers()
        {
            var tm = AssetDatabase.LoadAssetAtPath<UnityEngine.Object>("ProjectSettings/TagManager.asset");
            if (tm == null)
            {
                Debug.LogError("[SceneV3] Нет ProjectSettings/TagManager.asset — слои завести некуда.");
                return;
            }
            var so = new SerializedObject(tm);
            var layers = so.FindProperty("layers");
            if (layers == null || !layers.isArray || layers.arraySize < 32)
            {
                Debug.LogError("[SceneV3] TagManager.layers повреждён (ожидался массив из 32).");
                return;
            }
            SetLayer(layers, LayerEnemy, "Enemy");
            SetLayer(layers, LayerWorld, "World");
            SetLayer(layers, LayerZoneBounds, "ZoneBounds");
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(tm);
        }

        private static void SetLayer(SerializedProperty layers, int index, string layerName)
        {
            var el = layers.GetArrayElementAtIndex(index);
            if (el.stringValue != layerName)
            {
                if (!string.IsNullOrEmpty(el.stringValue))
                    Debug.LogWarning("[SceneV3] Слой " + index + " занят именем '" + el.stringValue +
                                     "' — перезаписываю на '" + layerName + "' (канон v3).");
                el.stringValue = layerName;
            }
        }

        // ---------------- ассеты ----------------

        private static WeaponIconSet EnsureIconSet()
        {
            var set = AssetDatabase.LoadAssetAtPath<WeaponIconSet>(IconSetPath);
            if (set != null) return set;
            set = ScriptableObject.CreateInstance<WeaponIconSet>();
            AssetDatabase.CreateAsset(set, IconSetPath);
            Debug.Log("[SceneV3] Создан пустой WeaponIconSet.asset (силуэты — за отделом оружия/UI).");
            return set;
        }

        private static ExplosionFxLibrary EnsureFxLibrary()
        {
            var lib = AssetDatabase.LoadAssetAtPath<ExplosionFxLibrary>(FxLibraryPath);
            if (lib == null)
            {
                LastFrontier.EditorTools.ExplosionFxSetup.CreateLibraryAsset();
                lib = AssetDatabase.LoadAssetAtPath<ExplosionFxLibrary>(FxLibraryPath);
            }
            return lib;
        }

        // ---------------- 1. Снос v2 ----------------

        private static void RemoveV2(Scene scene)
        {
            var world = FindRoot(scene, "World");
            if (world != null)
            {
                foreach (string victim in new[] { "Column", "Gates" })
                {
                    var t = world.transform.Find(victim);
                    if (t != null)
                    {
                        Debug.Log("[SceneV3] Удаляю v2-объект " + victim + " из World.");
                        UnityEngine.Object.DestroyImmediate(t.gameObject);
                    }
                }
            }
            foreach (var link in UnityEngine.Object.FindObjectsOfType<ColumnGateLink>(true))
                UnityEngine.Object.DestroyImmediate(link);
            // ColumnExhaustedLink: класс удалён из проекта (фиксер сценовой
            // связки) — в v3 EXHAUSTED 21/21 обрабатывают колода и очередь
            // наград, отдельного компонента-тонульщика колонны v2 нет.
        }

        private static void EnsureSun()
        {
            foreach (var light in UnityEngine.Object.FindObjectsOfType<Light>())
            {
                if (light.gameObject.name == "Sun")
                {
                    // Канон LightingSetup: (50, -30, 0) — буквальный канон
                    // арт-дирекшна под камеру, смотрящую в +Z (фикс ориентации
                    // 2026-12-03): солнце за спиной камеры сверху-справа,
                    // тени падают влево-вперёд по экрану.
                    light.transform.rotation = Quaternion.Euler(50f, -30f, 0f);
                    return;
                }
            }
        }

        /// <summary>
        /// Игровая камера кадра v3 (фикс P0 зеркальности, проход критика №2 +
        /// переделка сцены 2026-12-04): позиция (0.35, 14.23, -15.29), поворот
        /// (52, 0, 0), FOV 68 — смотрит в +Z и вниз. Экранное право = мировой
        /// +X (колонны справа), герой по кадру внизу (стендовый якорь z=-6.2 —
        /// ближний к камере край). Отъезд вдоль оси взгляда на 6 м от исходной
        /// (0, 9.5, -11.6)/FOV 60 + сдвиг +0.35 по X закрывает P0-2 видимости
        /// ряда: слот 0 целиком в кадре (центр NDCx +0.78, правый край +0.88,
        /// знак +0.88), слоты 1–5 и их знаки — внутри по обеим осям, головы
        /// спавна (z +17) на NDCy +0.90 вместо +1.32 вне кадра. Полная таблица
        /// NDC было/стало — scene-rework-report.md. Камера — данные сцены,
        /// рантайм её не двигает, поэтому выставляется здесь идемпотентно
        /// при каждой сборке (позиция, поворот и FOV компонента Camera).
        /// </summary>
        private static void EnsureGameCamera(Scene scene)
        {
            foreach (var go in scene.GetRootGameObjects())
            {
                if (go.name != "Main Camera") continue;
                go.transform.position = new Vector3(0.35f, 14.23f, -15.29f);
                go.transform.rotation = Quaternion.Euler(52f, 0f, 0f);
                var cam = go.GetComponent<Camera>();
                if (cam != null) cam.fieldOfView = 68f;
                EditorUtility.SetDirty(go.transform);
                if (cam != null) EditorUtility.SetDirty(cam);
                return;
            }
            Debug.LogWarning("[SceneV3] Main Camera в сцене не найдена — ориентация кадра не выставлена.");
        }

        // ---------------- 2. Системы v3 ----------------

        private static SquadCoordinator EnsureSquadCoordinator(GameObject managers)
        {
            var existing = UnityEngine.Object.FindObjectOfType<SquadCoordinator>(true);
            if (existing != null) return existing;
            var go = new GameObject("SquadCoordinator");
            if (managers != null) go.transform.SetParent(managers.transform, false);
            return go.AddComponent<SquadCoordinator>();
        }

        /// <summary>
        /// PoolManager сцены боя (Game): реестр пулов зомби/помощников для
        /// EntitySpawner и SquadCoordinator. Док класса PoolManager — «один
        /// на сцену боя»; PoolManager сцены Boot при этом не трогаем: он —
        /// личный реестр GameManager (пулы projectile/particle из его Awake),
        /// потребителей по ключам между двумя реестрами в коде нет.
        /// </summary>
        private static PoolManager EnsureGamePoolManager(GameObject managers)
        {
            var existing = UnityEngine.Object.FindObjectOfType<PoolManager>(true);
            if (existing != null) return existing;
            var go = new GameObject("PoolManager");
            if (managers != null) go.transform.SetParent(managers.transform, false);
            return go.AddComponent<PoolManager>();
        }

        /// <summary>
        /// EntitySpawner в сцене Game под Managers (смена №4; обоснование
        /// размещения — пункт 9 шапки файла). Назначает по контракту класса:
        /// _heroPrefab/_helperPrefab — PF_Hero/PF_Helper сборщика префабов,
        /// _pools — PoolManager этой сцены, _squad — SquadCoordinator,
        /// _aim — AimController сцены. _zombiePrefab/_giantPrefab —
        /// PF_Zombie/PF_ZombieGiant сборщика префабов зомби (2026-12-04):
        /// назначаются, когда ассеты есть; при отсутствии ассета поле не
        /// трогается, чтобы ручное назначение из инспектора не сбивалось.
        /// GameManager спавнер берёт сам через GameManager.Instance
        /// (DontDestroyOnLoad из Boot — установленный паттерн проекта).
        /// </summary>
        private static EntitySpawner EnsureEntitySpawner(GameObject managers, SquadCoordinator squad)
        {
            if (managers == null) return null;
            var spawner = UnityEngine.Object.FindObjectOfType<EntitySpawner>(true);
            if (spawner == null)
            {
                var go = new GameObject("EntitySpawner");
                go.transform.SetParent(managers.transform, false);
                spawner = go.AddComponent<EntitySpawner>();
            }
            var pools = EnsureGamePoolManager(managers);
            var aim = UnityEngine.Object.FindObjectOfType<AimController>(true);
            var so = new SerializedObject(spawner);
            SetObjRef(so, "_pools", pools);
            SetObjRef(so, "_squad", squad);
            SetObjRef(so, "_aim", aim);
            var heroPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(HeroPrefabPath);
            if (heroPrefab != null) SetObjRef(so, "_heroPrefab", heroPrefab);
            var helperPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(HelperPrefabPath);
            if (helperPrefab != null) SetObjRef(so, "_helperPrefab", helperPrefab);
            var zombiePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(ZombiePrefabPath);
            if (zombiePrefab != null) SetObjRef(so, "_zombiePrefab", zombiePrefab);
            var giantPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(GiantPrefabPath);
            if (giantPrefab != null) SetObjRef(so, "_giantPrefab", giantPrefab);
            so.ApplyModifiedProperties();
            EditorUtility.SetDirty(spawner);
            if (aim == null)
                Debug.LogWarning("[SceneV3] AimController в сцене Game не найден — EntitySpawner._aim остался пустым.");
            return spawner;
        }

        /// <summary>
        /// GiantDirector под Managers (интеграция Гиганта-с-машиной, пункт 10
        /// шапки): единый путь спавна события. GiantPrefab — PF_GiantZombie
        /// (GiantZombie + риг + драйвер несения + машина в CarGroup), Bosses —
        /// BossManager сцены (директор только ЧИТАЕТ AnyBossActivity).
        /// </summary>
        private static GiantDirector EnsureGiantDirector(GameObject managers)
        {
            if (managers == null) return null;
            var director = UnityEngine.Object.FindObjectOfType<GiantDirector>(true);
            if (director == null)
            {
                var go = new GameObject("GiantDirector");
                go.transform.SetParent(managers.transform, false);
                director = go.AddComponent<GiantDirector>();
            }
            var so = new SerializedObject(director);
            var prefabGo = AssetDatabase.LoadAssetAtPath<GameObject>(GiantZombiePrefabPath);
            if (prefabGo != null) SetObjRef(so, "GiantPrefab", prefabGo.GetComponent<GiantZombie>());
            var bosses = UnityEngine.Object.FindObjectOfType<BossManager>(true);
            SetObjRef(so, "Bosses", bosses);
            so.ApplyModifiedProperties();
            EditorUtility.SetDirty(director);
            return director;
        }

        /// <summary>
        /// BossWorldAdapter под Managers: единственная реализация IBossWorld.
        /// _config — тот же GameConfig, что у GameManager; _squad —
        /// SquadCoordinator сцены; _giantDirector — директор выше. Адаптер
        /// сам подписывается на GameManager.OnRunStarted/OnRunEnded.
        /// </summary>
        private static BossWorldAdapter EnsureBossWorldAdapter(GameObject managers, SquadCoordinator squad, GiantDirector giantDirector)
        {
            if (managers == null) return null;
            var adapter = UnityEngine.Object.FindObjectOfType<BossWorldAdapter>(true);
            if (adapter == null)
            {
                var go = new GameObject("BossWorldAdapter");
                go.transform.SetParent(managers.transform, false);
                adapter = go.AddComponent<BossWorldAdapter>();
            }
            var so = new SerializedObject(adapter);
            SetObjRef(so, "_config", AssetDatabase.LoadAssetAtPath<GameConfig>(GameConfigPath));
            SetObjRef(so, "_squad", squad);
            SetObjRef(so, "_giantDirector", giantDirector);
            so.ApplyModifiedProperties();
            EditorUtility.SetDirty(adapter);
            return adapter;
        }

        /// <summary>
        /// Визуал Гиганта-с-машиной: тот же паттерн, что EnsureZombieVisuals, —
        /// инстанс ZombieFattyGiant.fbx ребёнком якоря Visual в PF_GiantZombie.
        /// ПЛЕЙСХОЛДЕР: финальной модели Гиганта-с-машиной в проекте нет,
        /// модельеры заменят FBX по GUID — префаб не пересобирается.
        /// </summary>
        private static void EnsureGiantVisuals()
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(GiantModelPath);
            if (model == null)
            {
                Debug.LogWarning("[SceneV3] Нет модели " + GiantModelPath + " — визуал Гиганта не ставлю.");
                return;
            }
            if (AssetDatabase.LoadAssetAtPath<GameObject>(GiantZombiePrefabPath) == null)
            {
                Debug.LogWarning("[SceneV3] Нет префаба " + GiantZombiePrefabPath + " — визуал Гиганта пропущен.");
                return;
            }
            var contents = PrefabUtility.LoadPrefabContents(GiantZombiePrefabPath);
            try
            {
                Transform visual = null;
                foreach (var t in contents.GetComponentsInChildren<Transform>(true))
                    if (t.name == "Visual" && t.parent == contents.transform) { visual = t; break; }
                if (visual == null)
                {
                    Debug.LogWarning("[SceneV3] В " + GiantZombiePrefabPath + " нет якоря Visual — визуал не ставлю.");
                    return;
                }
                if (visual.childCount > 0) return; // уже стоит — идемпотентность
                var instance = (GameObject)PrefabUtility.InstantiatePrefab(model, visual);
                instance.transform.localPosition = Vector3.zero;
                instance.transform.localRotation = Quaternion.identity;
                instance.transform.localScale = Vector3.one;
                EditorUtility.SetDirty(contents);
                PrefabUtility.SaveAsPrefabAsset(contents, GiantZombiePrefabPath);
                Debug.Log("[SceneV3] Визуал Гиганта подставлен в префаб: " + GiantZombiePrefabPath);
            }
            finally { PrefabUtility.UnloadPrefabContents(contents); }
        }

        private static ExplosionFxDirector EnsureFxDirector(GameObject managers, ExplosionFxLibrary library)
        {
            if (managers == null) return null;
            var director = managers.GetComponent<ExplosionFxDirector>();
            if (director == null) director = managers.AddComponent<ExplosionFxDirector>();
            director.enabled = true; // подключение к событиям взрывов — его OnEnable
            if (library != null && director.Library == null)
            {
                director.Library = library;
                EditorUtility.SetDirty(director);
            }
            return director;
        }

        private static RewardColumnRow EnsureRewardRow(Scene scene, SquadCoordinator squad)
        {
            var rowGo = FindRoot(scene, "RewardRow");
            if (rowGo == null) rowGo = new GameObject("RewardRow");
            var row = rowGo.GetComponent<RewardColumnRow>();
            if (row == null) row = rowGo.AddComponent<RewardColumnRow>();
            row.Config = AssetDatabase.LoadAssetAtPath<GameConfig>(GameConfigPath);
            var colComponent = AssetDatabase.LoadAssetAtPath<RewardColumn>(ColumnPrefabPath);
            if (colComponent != null) row.ColumnPrefab = colComponent;

            var granter = rowGo.GetComponent<RewardGranter>();
            if (granter == null) granter = rowGo.AddComponent<RewardGranter>();
            granter.Row = row;
            if (squad != null) granter.Squad = squad;
            var collection = UnityEngine.Object.FindObjectOfType<WeaponCollection>(true);
            if (collection != null) granter.Collection = collection;
            EditorUtility.SetDirty(rowGo);
            return row;
        }

        private static void EnsureZoneBounds(Scene scene)
        {
            var root = FindRoot(scene, "ZoneBounds");
            if (root == null)
            {
                root = new GameObject("ZoneBounds");
                SceneManager.MoveGameObjectToScene(root, scene);
            }
            root.layer = LayerZoneBounds;
            var walls = root.GetComponent<ZoneBoundsWalls>();
            if (walls == null) walls = root.AddComponent<ZoneBoundsWalls>();
            walls.WallHeight = 6f;
            walls.DividerHeight = 1.2f;   // финальное решение Wright 2026-12-03 22:17
            walls.WallThickness = 0.35f;
            walls.enabled = true;

            // Видимый разделитель: физику строит ZoneBoundsWalls в Awake (невидимые
            // коллайдеры ИГРОВОГО поля: z от SpawnZ-1.5 (-18.5) до HeroZ+2.5 (8.7) —
            // это рантайм, не кадр). Картинку кадра даёт этот меш по той же
            // геометрии стены (x=3.35, высота 1.2, длина 27.2), но в ЗЕРКАЛЬНОЙ
            // по Z системе стенда (фикс ориентации 2026-12-03): центр z=+4.9.
            var existingVisual = root.transform.Find("DividerVisual");
            GameObject visual;
            if (existingVisual != null)
            {
                visual = existingVisual.gameObject;
            }
            else
            {
                visual = GameObject.CreatePrimitive(PrimitiveType.Cube);
                visual.name = "DividerVisual";
                var col = visual.GetComponent<Collider>();
                if (col != null) UnityEngine.Object.DestroyImmediate(col);
                visual.transform.SetParent(root.transform, false);
                visual.layer = LayerWorld;
                var mat = AssetDatabase.LoadAssetAtPath<Material>(ConcreteMatPath);
                var mr = visual.GetComponent<MeshRenderer>();
                if (mat != null && mr != null) mr.sharedMaterial = mat;
                if (mr != null) mr.receiveShadows = true;
            }
            visual.transform.position = new Vector3(3.35f, 0.6f, 4.9f);
            visual.transform.localScale = new Vector3(0.35f, 1.2f, 27.2f);
            EditorUtility.SetDirty(visual.transform);
        }

        private static void EnsureBossHealthBar(GameObject canvas)
        {
            if (canvas == null) return;
            var t = canvas.transform.Find("BossHealthBar");
            GameObject go;
            if (t != null) go = t.gameObject;
            else
            {
                go = new GameObject("BossHealthBar", typeof(RectTransform));
                go.transform.SetParent(canvas.transform, false);
            }
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 1f);
            rt.anchorMax = new Vector2(0.5f, 1f);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.anchoredPosition = new Vector2(0f, -60f);
            rt.sizeDelta = new Vector2(230f, 30f);
            var bar = go.GetComponent<BossHealthBar>();
            if (bar == null) bar = go.AddComponent<BossHealthBar>();
            bar.enabled = true; // UI строит сам в Awake; видимость — CanvasGroup по фазам БТС
        }

        private static void EnsureStartScreen(GameObject canvas)
        {
            if (canvas == null) return;
            var t = canvas.transform.Find("StartScreen");
            if (t == null)
            {
                Debug.LogWarning("[SceneV3] StartScreen под Canvas не найден — стартовый экран не включён.");
                return;
            }
            var screen = t.GetComponent<StartScreen>();
            if (screen == null) screen = t.gameObject.AddComponent<StartScreen>();
            // Кнопку «Играть» StartScreen строит сам в Awake (фолбэк при пустом
            // playButton, паттерн HudController); здесь нужен только включённый
            // компонент — в ручном YAML сцены он был выключен [m_Enabled: 0],
            // и экран не работал. Загрузку Game и StartRun даёт Core.BootFlow.
            screen.enabled = true;
            EditorUtility.SetDirty(screen);
        }

        private static void EnsureReflectionProbe(Scene scene)
        {
            foreach (var p in UnityEngine.Object.FindObjectsOfType<ReflectionProbe>())
            {
                if (p.gameObject.name != "Daylight Reflection Probe") continue;
                // Центр поля боя в системе кадра (фикс ориентации 2026-12-03).
                p.transform.position = new Vector3(0f, 3f, 10f);
                EditorUtility.SetDirty(p.transform);
                return;
            }
            var go = new GameObject("Daylight Reflection Probe");
            SceneManager.MoveGameObjectToScene(go, scene);
            go.transform.position = new Vector3(0f, 3f, 10f);
            var probe = go.AddComponent<ReflectionProbe>();
            probe.mode = ReflectionProbeMode.Realtime;
            probe.refreshMode = ReflectionProbeRefreshMode.OnAwake;
            probe.resolution = 128;
            probe.hdr = true;
            probe.boxProjection = false;
            probe.size = new Vector3(40f, 14f, 48f);
            probe.center = Vector3.zero;
            probe.nearClipPlane = 0.3f;
            probe.farClipPlane = 120f;
            probe.intensity = 1.0f;
        }

        private static void EnsureSpawnMarkers(Scene scene)
        {
            var root = FindRoot(scene, "SpawnMarkers (SceneBuilderV3)");
            if (root == null)
            {
                root = new GameObject("SpawnMarkers (SceneBuilderV3)");
                SceneManager.MoveGameObjectToScene(root, scene);
            }
            // Маркеры — стендовые якоря КАДРА: z зеркален относительно игрового
            // ZombieSpawnZ=-17 (фикс ориентации 2026-12-03), X трасс — как в
            // GameConfig.LaneX. Рантайм спавнится по конфигу, не по маркерам.
            MakeMarker(root.transform, "SPAWN_Lane0", new Vector3(-2.3f, 0f, 17f));
            MakeMarker(root.transform, "SPAWN_Lane1", new Vector3(0f, 0f, 17f));
            MakeMarker(root.transform, "SPAWN_Lane2", new Vector3(2.3f, 0f, 17f));
            MakeMarker(root.transform, "SPAWN_Boss", new Vector3(0f, 0f, 14f));
        }

        private static void MakeMarker(Transform parent, string name, Vector3 pos)
        {
            var existing = parent.Find(name);
            if (existing != null)
            {
                existing.position = pos; // идемпотентная сходимость к канону кадра
                EditorUtility.SetDirty(existing);
                return;
            }
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
        }

        // ---------------- 4. Связки и включение ----------------

        private static void WireAndEnable(Scene scene, RewardColumnRow row, SquadCoordinator squad, WeaponIconSet iconSet)
        {
            var collection = UnityEngine.Object.FindObjectOfType<WeaponCollection>(true);
            if (collection != null)
            {
                if (collection.Database == null)
                    collection.Database = AssetDatabase.LoadAssetAtPath<WeaponDatabase>(WeaponDatabasePath);
                collection.enabled = true;
                EditorUtility.SetDirty(collection);
            }

            var aim = UnityEngine.Object.FindObjectOfType<AimController>(true);
            if (aim != null)
            {
                aim.RewardRow = row;
                aim.Collection = collection;
                aim.ColumnTarget = null;  // ставит сам по ActiveColumnChanged ряда
                aim.GatesTarget = null;   // v2-ворот нет; ветка HeroAgent по GatesTarget мертва
                aim.enabled = true;
                EditorUtility.SetDirty(aim);
            }

            var debris = UnityEngine.Object.FindObjectOfType<DebrisPool>(true);
            if (debris != null) debris.enabled = true;

            var hud = UnityEngine.Object.FindObjectOfType<HudController>(true);
            if (hud != null) hud.enabled = true;

            if (iconSet != null)
            {
                var cheat = UnityEngine.Object.FindObjectOfType<CheatPanel>(true);
                if (cheat != null)
                {
                    var so = new SerializedObject(cheat);
                    var prop = so.FindProperty("weaponIconSet");
                    if (prop != null && prop.objectReferenceValue == null)
                    {
                        prop.objectReferenceValue = iconSet;
                        so.ApplyModifiedProperties();
                    }
                }
            }
        }

        // ---------------- 3. Префаб колонны ----------------

        private static void EnsureColumnPrefab(WeaponIconSet iconSet)
        {
            var existing = AssetDatabase.LoadAssetAtPath<GameObject>(ColumnPrefabPath);
            if (existing != null)
            {
                // Префаб уже есть (файловый каркас): долить визуал в гнездо, если пусто.
                var contents = PrefabUtility.LoadPrefabContents(ColumnPrefabPath);
                try
                {
                    var slot = FindDeep(contents.transform, "VisualSlot_RomanColumnS0");
                    if (slot != null && slot.childCount == 0)
                        InstantiateModelInto(slot, ModelRoot + "/RomanColumn_S0.fbx", contents.scene);
                    var existingSign = contents.GetComponentInChildren<ColumnRewardSign>(true);
                    if (existingSign != null && iconSet != null)
                    {
                        var so = new SerializedObject(existingSign);
                        var prop = so.FindProperty("iconSet");
                        if (prop != null && prop.objectReferenceValue == null)
                        {
                            prop.objectReferenceValue = iconSet;
                            so.ApplyModifiedProperties();
                        }
                    }
                    PrefabUtility.SaveAsPrefabAsset(contents, ColumnPrefabPath);
                }
                finally { PrefabUtility.UnloadPrefabContents(contents); }
                return;
            }

            EnsureFragmentPrefabs();

            // Собираем префаб временной иерархией в открытой сцене и сохраняем как ассет.
            var root = new GameObject("PF_RewardColumn");
            root.layer = LayerWorld;
            var collider = root.AddComponent<BoxCollider>();
            collider.size = new Vector3(0.95f, 3.4f, 0.95f);
            collider.center = new Vector3(0f, 1.7f, 0f);
            var column = root.AddComponent<RewardColumn>();

            var group = new GameObject("ColumnGroup");
            group.transform.SetParent(root.transform, false);
            var statik = new GameObject("ColumnStatic");
            statik.transform.SetParent(group.transform, false);
            var slotGo = new GameObject("VisualSlot_RomanColumnS0");
            slotGo.transform.SetParent(statik.transform, false);
            InstantiateModelInto(slotGo.transform, ModelRoot + "/RomanColumn_S0.fbx", root.scene);

            // Точки фрагментов: 10, снизу вверх (vfx-artist-2-report §7.2):
            // постамент x3, база x1, барабаны x4, эхин x1, абак x1.
            // SpawnFragments различает по индексу: 0 — база (Heavy), последний — капитель.
            var points = new List<Transform>();
            points.Add(MakePoint(group.transform, "Point_Pedestal1", 0.10f));
            points.Add(MakePoint(group.transform, "Point_Pedestal2", 0.20f));
            points.Add(MakePoint(group.transform, "Point_Pedestal3", 0.30f));
            points.Add(MakePoint(group.transform, "Point_Base", 0.45f));
            points.Add(MakePoint(group.transform, "Point_Drum1", 1.05f));
            points.Add(MakePoint(group.transform, "Point_Drum2", 1.55f));
            points.Add(MakePoint(group.transform, "Point_Drum3", 2.05f));
            points.Add(MakePoint(group.transform, "Point_Drum4", 2.45f));
            points.Add(MakePoint(group.transform, "Point_Echin", 2.90f));
            points.Add(MakePoint(group.transform, "Point_Abacus", 3.22f));

            var signGo = new GameObject("RewardSign");
            signGo.transform.SetParent(root.transform, false);
            signGo.transform.localPosition = new Vector3(0f, 3.95f, 0f);
            var sign = signGo.AddComponent<ColumnRewardSign>();
            if (iconSet != null)
            {
                var so = new SerializedObject(sign);
                var prop = so.FindProperty("iconSet");
                if (prop != null) { prop.objectReferenceValue = iconSet; so.ApplyModifiedProperties(); }
            }

            var soCol = new SerializedObject(column);
            SetObjRef(soCol, "columnStatic", statik);
            SetObjRef(soCol, "columnGroup", group.transform);
            SetObjRef(soCol, "drumPrefab", AssetDatabase.LoadAssetAtPath<GameObject>(FragFolder + "/PF_ColFrag_Drum.prefab"));
            SetObjRef(soCol, "capitalPrefab", AssetDatabase.LoadAssetAtPath<GameObject>(FragFolder + "/PF_ColFrag_Capital.prefab"));
            SetObjRef(soCol, "basePrefab", AssetDatabase.LoadAssetAtPath<GameObject>(FragFolder + "/PF_ColFrag_Base.prefab"));
            SetObjRef(soCol, "shardPrefab", AssetDatabase.LoadAssetAtPath<GameObject>(FragFolder + "/PF_ColFrag_Shard.prefab"));
            var fp = soCol.FindProperty("fragmentPoints");
            if (fp != null)
            {
                fp.arraySize = points.Count;
                for (int i = 0; i < points.Count; i++)
                    fp.GetArrayElementAtIndex(i).objectReferenceValue = points[i];
            }
            soCol.ApplyModifiedProperties();
            // debrisPool сознательно null: префаб не может ссылаться на объект сцены;
            // рантайм-фолбэк — задача кодовой волны (см. scene-assembly-report).

            PrefabUtility.SaveAsPrefabAsset(root, ColumnPrefabPath);
            UnityEngine.Object.DestroyImmediate(root);
            Debug.Log("[SceneV3] Собран префаб " + ColumnPrefabPath);
        }

        private static Transform MakePoint(Transform parent, string name, float y)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = new Vector3(0f, y, 0f);
            return go.transform;
        }

        private static void EnsureFragmentPrefabs()
        {
            MakeFragmentPrefab("PF_ColFrag_Drum", PrimitiveType.Cylinder, new Vector3(0.78f, 0.31f, 0.78f));
            MakeFragmentPrefab("PF_ColFrag_Capital", PrimitiveType.Cube, new Vector3(0.95f, 0.35f, 0.95f));
            MakeFragmentPrefab("PF_ColFrag_Base", PrimitiveType.Cube, new Vector3(1.05f, 0.30f, 1.05f));
            MakeFragmentPrefab("PF_ColFrag_Shard", PrimitiveType.Cube, new Vector3(0.22f, 0.14f, 0.30f));
        }

        private static void MakeFragmentPrefab(string name, PrimitiveType prim, Vector3 scale)
        {
            string path = FragFolder + "/" + name + ".prefab";
            if (AssetDatabase.LoadAssetAtPath<GameObject>(path) != null) return;
            var go = GameObject.CreatePrimitive(prim);
            go.name = name;
            go.layer = LayerWorld;
            var col = go.GetComponent<Collider>();
            if (col != null) UnityEngine.Object.DestroyImmediate(col); // физика фрагментов — DebrisFragment, не Rigidbody
            go.transform.localScale = scale;
            var mat = AssetDatabase.LoadAssetAtPath<Material>(ConcreteMatPath);
            var mr = go.GetComponent<MeshRenderer>();
            if (mat != null && mr != null) mr.sharedMaterial = mat;
            PrefabUtility.SaveAsPrefabAsset(go, path);
            UnityEngine.Object.DestroyImmediate(go);
        }

        // ---------------- 5. Кадр: состав и посадка ----------------

        private struct AnchorSpec
        {
            public string Name; public string Model; public Vector3 Pos; public float RotY; public int Layer;
            public AnchorSpec(string n, string m, Vector3 p, float r, int l) { Name = n; Model = m; Pos = p; RotY = r; Layer = l; }
        }

        private static List<AnchorSpec> BuildAnchorSpecs()
        {
            var specs = new List<AnchorSpec>();
            string hero = ModelRoot + "/Hero.fbx";
            string zbase = ModelRoot + "/ZombieBase.fbx";
            string zfat = ModelRoot + "/ZombieFatty.fbx";
            string zcrawl = ModelRoot + "/ZombieCrawler.fbx";
            string zgiant = ModelRoot + "/ZombieFattyGiant.fbx";
            string column = ModelRoot + "/RomanColumn_S0.fbx";

            // КООРДИНАТЫ КАДРА (фикс ориентации 2026-12-03): камера смотрит в
            // +Z, поэтому Z якорей — ЗЕРКАЛО игровых координат: герой у ближнего
            // (нижнего) края кадра на z=-6.2, зомби уходят вглубь на +Z, ряд
            // колонн — справа (x +4.35, как GameConfig.RewardColumnX), слот 0 —
            // ближний к камере (z=-4.6 = зеркало игрового RewardSlotZ[0]=+4.6).
            // X нигде не зеркалится. Лица: герой/помощники смотрят в +Z (RotY 0),
            // зомби — навстречу, в -Z (RotY 180).
            specs.Add(new AnchorSpec("CAST_Hero", hero, new Vector3(0f, 0f, -6.2f), 0f, 0));
            // Строй помощников: SlotOffsets SquadCoordinator (6+7+7) от героя.
            // Рантайм ставит помощника на hero.z + off.y (игровые координаты,
            // герой +6.2, помощники ЗА его спиной — дальше от зомби). Зеркало
            // стенда (z -> -z) даёт -6.2 - off.y: ряды уходят от героя К КАМЕРЕ
            // (ниже по кадру), а не вглубь. Знак исправлен сменой №3
            // (2026-12-04): прежде здесь стояло -6.2 + off.y, что зеркалило
            // строй ПЕРЕД героем и расходилось и со сценой, и с рантаймом.
            Vector2[] offsets =
            {
                new Vector2(-1.55f, 0.30f), new Vector2(-0.93f, 0.30f), new Vector2(-0.31f, 0.30f),
                new Vector2(0.31f, 0.30f), new Vector2(0.93f, 0.30f), new Vector2(1.55f, 0.30f),
                new Vector2(-1.86f, 0.85f), new Vector2(-1.24f, 0.85f), new Vector2(-0.62f, 0.85f),
                new Vector2(0f, 0.85f), new Vector2(0.62f, 0.85f), new Vector2(1.24f, 0.85f), new Vector2(1.86f, 0.85f),
                new Vector2(-1.55f, 1.40f), new Vector2(-0.93f, 1.40f), new Vector2(-0.31f, 1.40f),
                new Vector2(0.31f, 1.40f), new Vector2(0.93f, 1.40f), new Vector2(1.55f, 1.40f), new Vector2(2.17f, 1.40f),
            };
            for (int i = 0; i < offsets.Length; i++)
                specs.Add(new AnchorSpec("CAST_Helper_" + (i + 1).ToString("00"), hero,
                    new Vector3(offsets[i].x, 0f, -6.2f - offsets[i].y), 0f, 0));

            specs.Add(new AnchorSpec("CAST_Zombie_L0A", zbase, new Vector3(-2.3f, 0f, 2.5f), 180f, LayerEnemy));
            specs.Add(new AnchorSpec("CAST_Zombie_L0B", zfat, new Vector3(-2.3f, 0f, 6.5f), 180f, LayerEnemy));
            specs.Add(new AnchorSpec("CAST_Zombie_L0C", zbase, new Vector3(-2.3f, 0f, 11f), 180f, LayerEnemy));
            specs.Add(new AnchorSpec("CAST_Zombie_L1A", zbase, new Vector3(0f, 0f, 4f), 180f, LayerEnemy));
            specs.Add(new AnchorSpec("CAST_Zombie_L1B", zcrawl, new Vector3(0f, 0f, 8.5f), 180f, LayerEnemy));
            specs.Add(new AnchorSpec("CAST_Zombie_L1C", zbase, new Vector3(0f, 0f, 13f), 180f, LayerEnemy));
            specs.Add(new AnchorSpec("CAST_Zombie_L2A", zbase, new Vector3(2.3f, 0f, 3f), 180f, LayerEnemy));
            specs.Add(new AnchorSpec("CAST_Zombie_L2B", zbase, new Vector3(2.3f, 0f, 9f), 180f, LayerEnemy));
            specs.Add(new AnchorSpec("CAST_Zombie_L2C", zfat, new Vector3(2.3f, 0f, 14f), 180f, LayerEnemy));
            // Гигантский Толстяк дошёл до отряда (концепт, референс R3).
            specs.Add(new AnchorSpec("CAST_FattyGiant", zgiant, new Vector3(0.9f, 0f, -3.4f), 180f, LayerEnemy));

            float[] slotZ = { -4.6f, -1.2f, 2.2f, 5.6f, 9.0f, 12.4f }; // зеркало GameConfig.RewardSlotZ
            for (int i = 0; i < slotZ.Length; i++)
                specs.Add(new AnchorSpec("CAST_Column_Slot" + i, column,
                    new Vector3(4.35f, SidewalkY, slotZ[i]), 0f, LayerWorld));

            specs.Add(new AnchorSpec("BLD_Transformer", ModelRoot + "/Transformer.fbx", new Vector3(5.6f, SidewalkY, 7.5f), 0f, LayerWorld));
            // Второй Transformer — левый фон (переделка сцены 2026-12-04):
            // парная к правому глубина кадра за трассами зомби, поза — как
            // пара арены Фазана (фланги ±, лёгкий доворот к дороге).
            specs.Add(new AnchorSpec("BLD_Transformer_L", ModelRoot + "/Transformer.fbx", new Vector3(-5.8f, SidewalkY, 11.5f), -15f, LayerWorld));
            // СЛОТЫ ПОД ЗАМЕНУ (переделка сцены 2026-12-04): TrussTower,
            // TrussBeam и TowerCrane гейт моделей НЕ прошли — в кадре их
            // визуалов нет и примитивами места не затыкаются. Якоря SLOT_*
            // держат проектные позиции (портал Truss: башни ±5.4 на z=+4.5,
            // балка на высоте вершин 6.08; кран — левый дальний фон); когда
            // модели пройдут гейт, визуал встанет сюда заменой Model на путь
            // FBX в этой спецификации. Позы слотов — прежние позы моделей.
            specs.Add(new AnchorSpec("SLOT_TowerCrane", null, new Vector3(-5.2f, SidewalkY, 14.5f), 0f, LayerWorld));
            specs.Add(new AnchorSpec("SLOT_TrussTower", null, new Vector3(-5.4f, SidewalkY, 4.5f), 0f, LayerWorld));
            specs.Add(new AnchorSpec("SLOT_TrussTower_R", null, new Vector3(5.4f, SidewalkY, 4.5f), 0f, LayerWorld));
            specs.Add(new AnchorSpec("SLOT_TrussBeam", null, new Vector3(-5.6f, 6.08f, 4.5f), 0f, LayerWorld));
            specs.Add(new AnchorSpec("BLD_BusbarBridge", ModelRoot + "/BusbarBridge.fbx", new Vector3(0f, 0f, 19.5f), 0f, LayerWorld));
            return specs;
        }

        /// <summary>Старое имя якоря для миграции в EnsureFrameCast (переделка сцены 2026-12-04).</summary>
        private static string LegacyAnchorName(string specName)
        {
            switch (specName)
            {
                case "SLOT_TowerCrane": return "BLD_TowerCrane";
                case "SLOT_TrussTower": return "BLD_TrussTower";
                case "SLOT_TrussTower_R": return "BLD_TrussTower_R";
                case "SLOT_TrussBeam": return "BLD_TrussBeam";
                default: return null;
            }
        }

        private static void EnsureFrameCast(Scene scene)
        {
            var root = FindRoot(scene, "FrameCast (SceneBuilderV3)");
            if (root == null)
            {
                root = new GameObject("FrameCast (SceneBuilderV3)");
                SceneManager.MoveGameObjectToScene(root, scene);
            }
            foreach (var spec in BuildAnchorSpecs())
            {
                var anchor = root.transform.Find(spec.Name);
                if (anchor == null)
                {
                    // Миграция имён переделки сцены 2026-12-04: якорь от
                    // прежних прогонов под старым именем BLD_* переименовываем
                    // в SLOT_*, а не плодим второй.
                    string legacy = LegacyAnchorName(spec.Name);
                    if (legacy != null)
                    {
                        var old = root.transform.Find(legacy);
                        if (old != null)
                        {
                            old.name = spec.Name;
                            anchor = old;
                            Debug.Log("[SceneV3] Якорь " + legacy + " переименован в " + spec.Name + " (слот под замену).");
                        }
                    }
                }
                GameObject anchorGo;
                if (anchor == null)
                {
                    anchorGo = new GameObject(spec.Name);
                    anchorGo.transform.SetParent(root.transform, false);
                    anchorGo.layer = spec.Layer;
                    anchor = anchorGo.transform;
                }
                // Идемпотентная сходимость: существующий якорь приводится к
                // спецификации (иначе фикс ориентации 2026-12-03 не применился
                // бы к уже собранной сцене — якоря создавались со старыми Z).
                anchor.position = spec.Pos;
                anchor.rotation = Quaternion.Euler(0f, spec.RotY, 0f);
                EditorUtility.SetDirty(anchor);
                if (spec.Model == null)
                {
                    // Слот под замену (модель гейт не прошла): визуала нет и
                    // быть не должно — случайно стоящий убираем, примитивами
                    // место не затыкаем.
                    var stray = anchor.Find("Visual");
                    if (stray != null) UnityEngine.Object.DestroyImmediate(stray.gameObject);
                    continue;
                }
                if (spec.Name == "BLD_BusbarBridge")
                {
                    // Отдельная ветка: визуал — LODGroup из трёх FBX волны №2.
                    EnsureBusbarLodVisual(anchor, scene, spec.Pos.y, spec.Layer);
                    continue;
                }
                var existingVisual = anchor.Find("Visual");
                if (existingVisual != null)
                {
                    // Перезаземление идемпотентно (у стоящего визуала dy≈0);
                    // нужно балке: её визуал был заземлён на землю, а якорь
                    // теперь на высоте портала 6.08.
                    GroundByBounds(existingVisual.gameObject, spec.Pos.y);
                    continue; // уже материализован
                }
                var instance = InstantiateModelInto(anchor, spec.Model, scene);
                if (instance == null) continue;
                SetLayerRecursive(instance, spec.Layer);
                GroundByBounds(instance, spec.Pos.y);
            }
        }

        /// <summary>Инстанс FBX-модели ребёнком якоря под именем Visual. null — модели нет в проекте.</summary>
        private static GameObject InstantiateModelInto(Transform parent, string modelPath, Scene scene)
        {
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
            if (asset == null)
            {
                Debug.LogWarning("[SceneV3] Модель не импортирована, якорь оставлен пустым: " + modelPath);
                return null;
            }
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(asset, scene);
            instance.name = "Visual";
            instance.transform.SetParent(parent, false);
            instance.transform.localPosition = Vector3.zero;
            instance.transform.localRotation = Quaternion.identity;
            instance.transform.localScale = Vector3.one;
            return instance;
        }

        /// <summary>Посадка на землю по нижней точке суммарного bounds рендереров.</summary>
        private static void GroundByBounds(GameObject go, float groundY)
        {
            var renderers = go.GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0) return;
            Bounds b = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++) b.Encapsulate(renderers[i].bounds);
            float dy = groundY - b.min.y;
            if (Mathf.Abs(dy) > 0.001f)
                go.transform.position += new Vector3(0f, dy, 0f);
        }

        private static void SetLayerRecursive(GameObject go, int layer)
        {
            go.layer = layer;
            foreach (Transform child in go.transform)
                SetLayerRecursive(child.gameObject, layer);
        }

        // ---------------- 8. Волна интеграции №2: снаряды, гильзы, LOD ----------------

        /// <summary>
        /// PF_Projectile → GameManager._projectilePrefab в сцене Boot
        /// (манифест интегратора §8.1/§8.8). GameManager.Awake регистрирует
        /// пул "projectile" только при назначенном префабе; поле сейчас пусто,
        /// поэтому без этого шага снарядам нечем стрелять. Boot открывается
        /// аддитивно и закрывается обратно; открытая сцена не трогается.
        /// </summary>
        private static void EnsureBootProjectilePrefab()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(ProjectilePrefabPath);
            if (prefab == null)
            {
                Debug.LogWarning("[SceneV3] Нет префаба " + ProjectilePrefabPath + " — GameManager не подключён.");
                return;
            }
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(BootScenePath) == null)
            {
                Debug.LogWarning("[SceneV3] Нет сцены " + BootScenePath + " — PF_Projectile не подключён.");
                return;
            }
            Scene boot = SceneManager.GetSceneByPath(BootScenePath);
            bool openedHere = false;
            if (!boot.IsValid() || !boot.isLoaded)
            {
                boot = EditorSceneManager.OpenScene(BootScenePath, OpenSceneMode.Additive);
                openedHere = true;
            }
            try
            {
                GameManager gm = null;
                foreach (var root in boot.GetRootGameObjects())
                {
                    gm = root.GetComponentInChildren<GameManager>(true);
                    if (gm != null) break;
                }
                if (gm == null)
                {
                    Debug.LogWarning("[SceneV3] GameManager в Boot не найден — PF_Projectile не подключён.");
                    return;
                }
                var so = new SerializedObject(gm);
                var prop = so.FindProperty("_projectilePrefab");
                if (prop == null)
                {
                    Debug.LogWarning("[SceneV3] У GameManager нет поля _projectilePrefab — PF_Projectile не подключён.");
                    return;
                }
                if (prop.objectReferenceValue != prefab)
                {
                    prop.objectReferenceValue = prefab;
                    so.ApplyModifiedProperties();
                    EditorSceneManager.MarkSceneDirty(boot);
                    EditorSceneManager.SaveScene(boot);
                    Debug.Log("[SceneV3] Boot: GameManager._projectilePrefab = PF_Projectile.");
                }
            }
            finally
            {
                if (openedHere) EditorSceneManager.CloseScene(boot, true);
            }
        }

        /// <summary>
        /// CasingEjector на префабы стрелков (манифест §8.1: шаблон
        /// PF_CasingEjector «подхватится при сборке шутеров»). Эжектор по
        /// своему контракту живёт на том же объекте, что WeaponController,
        /// и подписывается на его события. Шаг сканирует Assets/Prefabs:
        /// каждому префабу с WeaponController ставит CasingEjector и копирует
        /// записи гильз из шаблона. Префабы стрелков (PF_Hero/PF_Helper,
        /// сборщик префабов 2026-12-04) несут CasingEjector уже подключённым —
        /// для них шаг является no-op проверкой; для любого будущего префаба
        /// с WeaponController без эжектора тот же прогон подключит его сам.
        /// </summary>
        private static void EnsureCasingEjectors()
        {
            var template = AssetDatabase.LoadAssetAtPath<GameObject>(CasingTemplatePath);
            var templateEjector = template != null ? template.GetComponent<CasingEjector>() : null;
            if (templateEjector == null)
            {
                Debug.LogWarning("[SceneV3] Нет шаблона " + CasingTemplatePath + " — CasingEjector не раздаю.");
                return;
            }
            int wired = 0;
            foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/Prefabs" }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (path == CasingTemplatePath || path == ProjectilePrefabPath || path == ColumnPrefabPath) continue;
                var asset = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (asset == null) continue;
                if (asset.GetComponentInChildren<WeaponController>(true) == null) continue;

                var contents = PrefabUtility.LoadPrefabContents(path);
                try
                {
                    bool changed = false;
                    foreach (var controller in contents.GetComponentsInChildren<WeaponController>(true))
                    {
                        var ejector = controller.GetComponent<CasingEjector>();
                        if (ejector == null)
                        {
                            ejector = controller.gameObject.AddComponent<CasingEjector>();
                            changed = true;
                        }
                        if (ejector.Controller == null)
                        {
                            ejector.Controller = controller;
                            changed = true;
                        }
                        if (ejector.Casings == null || ejector.Casings.Count == 0)
                        {
                            ejector.Casings = new List<CasingVisualEntry>(templateEjector.Casings);
                            changed = true;
                        }
                        EditorUtility.SetDirty(ejector);
                    }
                    if (changed)
                    {
                        PrefabUtility.SaveAsPrefabAsset(contents, path);
                        wired++;
                        Debug.Log("[SceneV3] CasingEjector подключён в префабе стрелка: " + path);
                    }
                }
                finally { PrefabUtility.UnloadPrefabContents(contents); }
            }
            if (wired == 0)
                Debug.Log("[SceneV3] CasingEjector: префабов с WeaponController не найдено " +
                          "(стрелки ещё не собраны) — эжектор встанет этим же шагом при их появлении.");
        }

        /// <summary>
        /// Визуал стрелков: PF_Hero/PF_Helper (Prefabs/Characters) несут всю
        /// логику и пустой якорь «Visual»; модель героя подставляется сюда —
        /// тем же приёмом, что визуалы FrameCast: инстанс Hero.fbx ребёнком
        /// якоря с нулевым локальным трансформом. Помощники — клоны героя
        /// (канон), визуал тот же. Шаг идемпотентен: якорь с ребёнком не
        /// трогается, поэтому замена FBX по GUID (финальная модель героя
        /// после критика) подхватывается без правок префабов.
        /// </summary>
        private static void EnsureShooterVisuals()
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(HeroModelPath);
            if (model == null)
            {
                Debug.LogWarning("[SceneV3] Нет модели " + HeroModelPath + " — визуал стрелков не ставлю.");
                return;
            }
            foreach (string path in new[] { HeroPrefabPath, HelperPrefabPath })
            {
                if (AssetDatabase.LoadAssetAtPath<GameObject>(path) == null)
                {
                    Debug.LogWarning("[SceneV3] Нет префаба стрелка " + path + " — визуал пропущен.");
                    continue;
                }
                var contents = PrefabUtility.LoadPrefabContents(path);
                try
                {
                    Transform visual = null;
                    foreach (var t in contents.GetComponentsInChildren<Transform>(true))
                        if (t.name == "Visual" && t.parent == contents.transform) { visual = t; break; }
                    if (visual == null)
                    {
                        Debug.LogWarning("[SceneV3] В " + path + " нет якоря Visual — визуал не ставлю.");
                        continue;
                    }
                    if (visual.childCount > 0) continue; // уже стоит — идемпотентность
                    var instance = (GameObject)PrefabUtility.InstantiatePrefab(model, visual);
                    instance.transform.localPosition = Vector3.zero;
                    instance.transform.localRotation = Quaternion.identity;
                    instance.transform.localScale = Vector3.one;
                    EditorUtility.SetDirty(contents);
                    PrefabUtility.SaveAsPrefabAsset(contents, path);
                    Debug.Log("[SceneV3] Визуал героя подставлен в префаб стрелка: " + path);
                }
                finally { PrefabUtility.UnloadPrefabContents(contents); }
            }
        }

        /// <summary>
        /// Визуалы префабов зомби (сборщик префабов зомби, 2026-12-04):
        /// тот же паттерн, что EnsureShooterVisuals, — инстанс FBX ребёнком
        /// якоря Visual в PF_Zombie (ZombieBase.fbx) и PF_ZombieGiant
        /// (ZombieFattyGiant.fbx). Якорь с ребёнком не трогается: замена
        /// FBX по GUID финальной моделью подхватывается сама.
        /// </summary>
        private static void EnsureZombieVisuals()
        {
            foreach (var pair in new[]
            {
                new { Prefab = ZombiePrefabPath, Model = ZombieModelPath },
                new { Prefab = GiantPrefabPath, Model = GiantModelPath },
            })
            {
                var model = AssetDatabase.LoadAssetAtPath<GameObject>(pair.Model);
                if (model == null)
                {
                    Debug.LogWarning("[SceneV3] Нет модели " + pair.Model + " — визуал зомби не ставлю.");
                    continue;
                }
                if (AssetDatabase.LoadAssetAtPath<GameObject>(pair.Prefab) == null)
                {
                    Debug.LogWarning("[SceneV3] Нет префаба зомби " + pair.Prefab + " — визуал пропущен.");
                    continue;
                }
                var contents = PrefabUtility.LoadPrefabContents(pair.Prefab);
                try
                {
                    Transform visual = null;
                    foreach (var t in contents.GetComponentsInChildren<Transform>(true))
                        if (t.name == "Visual" && t.parent == contents.transform) { visual = t; break; }
                    if (visual == null)
                    {
                        Debug.LogWarning("[SceneV3] В " + pair.Prefab + " нет якоря Visual — визуал не ставлю.");
                        continue;
                    }
                    if (visual.childCount > 0) continue; // уже стоит — идемпотентность
                    var instance = (GameObject)PrefabUtility.InstantiatePrefab(model, visual);
                    instance.transform.localPosition = Vector3.zero;
                    instance.transform.localRotation = Quaternion.identity;
                    instance.transform.localScale = Vector3.one;
                    EditorUtility.SetDirty(contents);
                    PrefabUtility.SaveAsPrefabAsset(contents, pair.Prefab);
                    Debug.Log("[SceneV3] Визуал зомби подставлен в префаб: " + pair.Prefab);
                }
                finally { PrefabUtility.UnloadPrefabContents(contents); }
            }
        }

        /// <summary>
        /// Визуал BusbarBridge как LODGroup (манифест §8.3): LOD0 — final,
        /// LOD1/LOD2 — одноимённые FBX рядом; пороги 0.55/0.22/0.06
        /// (unity-art-direction §8). Все три FBX имеют одинаковые габариты
        /// и низ на нуле (замер финишера: 12.55×2.35×5.57, zmin=0), поэтому
        /// заземление по суммарному bounds сажает группу ровно на groundY.
        /// </summary>
        private static void EnsureBusbarLodVisual(Transform anchor, Scene scene, float groundY, int layer)
        {
            var existing = anchor.Find("Visual");
            if (existing != null && existing.GetComponent<LODGroup>() != null)
            {
                GroundByBounds(existing.gameObject, groundY); // перезаземление идемпотентно
                return;
            }
            if (existing != null)
            {
                // Одиночный визуал от прежних прогонов — пересобираем в LODGroup.
                UnityEngine.Object.DestroyImmediate(existing.gameObject);
            }

            string[] models = { ModelRoot + "/BusbarBridge.fbx", BusbarLod1Path, BusbarLod2Path };
            var visual = new GameObject("Visual");
            visual.transform.SetParent(anchor, false);
            visual.transform.localPosition = Vector3.zero;
            visual.transform.localRotation = Quaternion.identity;
            visual.transform.localScale = Vector3.one;

            var lods = new List<LOD>();
            for (int level = 0; level < models.Length; level++)
            {
                var instance = InstantiateModelInto(visual.transform, models[level], scene);
                if (instance == null) continue;
                instance.name = "BusbarBridge_LOD" + level;
                // InstantiateModelInto называет инстанс "Visual" и сажает его
                // ребёнком — переименовали выше; трансформ уже локальный ноль.
                var renderers = instance.GetComponentsInChildren<Renderer>();
                if (renderers.Length > 0)
                    lods.Add(new LOD(LodHeights[level], renderers));
            }
            if (lods.Count == 0)
            {
                Debug.LogWarning("[SceneV3] BusbarBridge: ни одного LOD-FBX не импортировано — якорь без визуала.");
                UnityEngine.Object.DestroyImmediate(visual);
                return;
            }
            var group = visual.AddComponent<LODGroup>();
            group.SetLODs(lods.ToArray());
            group.RecalculateBounds();
            SetLayerRecursive(visual, layer);
            GroundByBounds(visual, groundY);
            EditorUtility.SetDirty(visual);
        }

        // ---------------- утилиты ----------------

        private static GameObject FindRoot(Scene scene, string name)
        {
            foreach (var go in scene.GetRootGameObjects())
                if (go.name == name) return go;
            return null;
        }

        private static Transform FindDeep(Transform root, string name)
        {
            if (root.name == name) return root;
            foreach (Transform child in root)
            {
                var found = FindDeep(child, name);
                if (found != null) return found;
            }
            return null;
        }

        private static void SetObjRef(SerializedObject so, string property, UnityEngine.Object value)
        {
            var prop = so.FindProperty(property);
            if (prop != null) prop.objectReferenceValue = value;
        }
    }
}
