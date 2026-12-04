using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace LastFrontier.Editor
{
    /// <summary>
    /// Технический художник №1 (шейдеры и материалы движка): аудит ВСЕХ
    /// проектных материалов против FBX-источников и финалов моделей.
    /// Болезнь проекта: FBX-круговорот и оффлайн-генерация .mat теряют
    /// авторский вид (тинты, карты, ключевые слова шейдера, R-канал MaskMap) —
    /// в Blender всё честно, в движке материал врёт. Этот фиксер сверяет:
    ///   1) все 125 материалов Assets/Materials: шейдер URP Lit, карты
    ///      (_BaseMap/_MainTex/_BumpMap/_MetallicGlossMap по ожидаемым путям),
    ///      _BaseColor (тинт × текстура), _Metallic/_Smoothness/_BumpScale,
    ///      ключевые слова (_NORMALMAP/_METALLICSPECGLOSSMAP/_EMISSION/
    ///      _SURFACE_TYPE_TRANSPARENT), эмиссию и прозрачность патронов;
    ///   2) R-каналы MaskMap (metalness): константы сетов/волн и карты
    ///      _Metalness оружейных сетов — чтением PNG с диска, как
    ///      MaterialIntegration.LoadPng (import-readability не нужна);
    ///   3) FBX-remap слотов моделей Assets/Art/Models по словарю
    ///      (зеркало MaterialIntegration.SlotToMat), включая «Тенёту»:
    ///      Teneta_DarkMetal -> M_FBX_DarkMetal (BluedSteel × 0.34) —
    ///      дуло в движке тёмное по построению, контрольный пункт критика.
    /// Реестр ожиданий = tech-artist-1-report.md (аудит 2026-12-04).
    /// Меню: Last Frontier/Integration/Material Audit Apply + Verify.
    /// Приёмка: прогон после импорта обязан дать «исправлений: 0».
    /// </summary>
    public static class MaterialAuditSetup
    {
        [MenuItem("Last Frontier/Integration/Material Audit Apply + Verify")]
        public static void ApplyMenu()
        {
            Debug.Log($"[MaterialAudit] исправлений: {ApplyAll()}");
        }

        public static int ApplyAllBatch()
        {
            return ApplyAll();
        }

        private const float Tol = 0.002f;
        private const float TolEmission = 0.02f;
        private static int _fixes;

        private struct Expect
        {
            public string MatPath;
            public string BaseMap;   // null = ожидается пустой слот
            public string BumpMap;
            public string MaskMap;
            public Color? Tint;      // null = тинт не контролируем (ручные материалы спеки)
            public float? Metallic;
            public float? Smoothness;
            public float? BumpScale;
            public Color? Emission;  // null = эмиссию не контролируем
            public float? Surface;   // null = не контролируем
        }

        private static Expect E(string matPath, string baseMap, string bumpMap, string maskMap,
            Color? tint, float? metallic = 1f, float? smoothness = 1f, float? bumpScale = null,
            Color? emission = null, float? surface = 0f)
        {
            return new Expect
            {
                MatPath = matPath, BaseMap = baseMap, BumpMap = bumpMap, MaskMap = maskMap,
                Tint = tint, Metallic = metallic, Smoothness = smoothness, BumpScale = bumpScale,
                Emission = emission, Surface = surface
            };
        }

        private static string Tex(string folder, string name, string kind)
        {
            return $"Assets/Art/Textures/{folder}/{name}_{kind}.png";
        }

        private static List<Expect> BuildRegistry()
        {
            var list = new List<Expect>();
            Color white = Color.white;

            // --- 42 сета MaterialIntegration: (папка текстур, имя, bump, glass) ---
            var sets = new[]
            {
                ("Roads", "Asphalt", 0.9f, false), ("Roads", "SidewalkTiles", 0.8f, false),
                ("Roads", "RoadMarking", 0.7f, false), ("Roads", "Curb", 0.8f, false),
                ("Buildings", "Buildings_PanelConcrete", 0.8f, false), ("Buildings", "Buildings_FacadePanel", 0.7f, false),
                ("Buildings", "Buildings_BrickWall", 0.8f, false), ("Buildings", "Buildings_FacadeBrick", 0.7f, false),
                ("Buildings", "Buildings_Plaster", 0.7f, false), ("Buildings", "Buildings_ConcreteSlabs", 0.8f, false),
                ("Buildings", "Buildings_Rubble", 1.0f, false),
                ("Characters", "T_ZombieSkin_Body", 0.7f, false), ("Characters", "T_ZombieSkin_Face", 0.8f, false),
                ("Characters", "T_Cloth_Suit", 0.6f, false), ("Characters", "T_Cloth_Shirt", 0.6f, false),
                ("Characters", "T_Cloth_Jeans", 0.6f, false), ("Characters", "T_Cloth_WorkUniform", 0.6f, false),
                ("Weapons", "BluedSteel", 0.9f, false), ("Weapons", "Brass", 0.9f, false),
                ("Weapons", "GunPlastic", 0.9f, false), ("Weapons", "PaintedMetalYellow", 0.9f, false),
                ("Weapons", "RustMetal", 0.9f, false), ("Weapons", "WoodStock", 0.9f, false),
                ("Props", "ArenaAsphalt", 0.9f, false), ("Props", "ArenaGreenhouseSoil", 0.9f, false),
                ("Props", "ArenaProfSheet", 0.8f, false), ("Props", "ArenaStageWood", 0.9f, false),
                ("Props", "BarrelBlue", 0.7f, false), ("Props", "BarrelRust", 0.8f, false),
                ("Props", "ColumnGlass", 0.4f, true), ("Props", "ColumnPegboard", 0.7f, false),
                ("Props", "ColumnSteel", 0.8f, false), ("Props", "ConcreteBase", 0.8f, false),
                ("Props", "GateDoor_S0", 0.8f, false), ("Props", "GateDoor_S1", 0.8f, false),
                ("Props", "GateDoor_S2", 0.8f, false), ("Props", "GateDoor_S3", 0.8f, false),
                ("Props", "GateFrame", 0.8f, false), ("Props", "PlasticCase", 0.6f, false),
                ("Props", "PlasticCaseOlive", 0.6f, false), ("Props", "SandbagFabric", 0.7f, false),
                ("Props", "TrussMetal", 0.8f, false),
            };
            foreach (var (folder, name, bump, glass) in sets)
            {
                Color tint = glass ? new Color(1, 1, 1, 0.45f) : white;
                list.Add(E($"Assets/Materials/{folder}/M_{name}.mat",
                    Tex(folder, name, "Albedo"), Tex(folder, name, "Normal"), Tex(folder, name, "MaskMap"),
                    tint, bumpScale: bump, surface: glass ? 1f : 0f));
            }

            // --- 14 FBX-материалов: базовый сет × авторский тинт ---
            var fbx = new[]
            {
                ("M_FBX_DarkMetal", "BluedSteel", new Color(0.34f, 0.34f, 0.32f), 0.8f),
                ("M_FBX_Steel", "BluedSteel", new Color(1, 1, 1), 0.9f),
                ("M_FBX_LightMetal", "BluedSteel", new Color(0.95f, 0.97f, 1f), 0.9f),
                ("M_FBX_Polymer", "GunPlastic", new Color(0.30f, 0.30f, 0.31f), 0.7f),
                ("M_FBX_FrameMetal", "GunPlastic", new Color(0.42f, 0.44f, 0.42f), 0.7f),
                ("M_FBX_OliveSteel", "BluedSteel", new Color(0.60f, 0.63f, 0.48f), 0.8f),
                ("M_FBX_RedPaint", "PaintedMetalYellow", new Color(0.68f, 0.16f, 0.14f), 0.7f),
                ("M_FBX_AcidGreen", "GunPlastic", new Color(0.52f, 0.74f, 0.18f), 0.7f),
                ("M_FBX_Burgundy", "GunPlastic", new Color(0.55f, 0.15f, 0.19f), 0.7f),
                ("M_FBX_CraneYellow", "PaintedMetalYellow", new Color(0.85f, 0.66f, 0.28f), 0.8f),
                ("M_FBX_TransformerBody", "BluedSteel", new Color(0.48f, 0.56f, 0.48f), 0.8f),
                ("M_FBX_Ceramic", "GunPlastic", new Color(0.46f, 0.25f, 0.18f), 0.6f),
                ("M_FBX_WoodDark", "WoodStock", new Color(0.60f, 0.50f, 0.42f), 0.8f),
                ("M_FBX_BrassPlain", "Brass", new Color(1, 1, 1), 0.9f),
            };
            foreach (var (name, baseSet, tint, bump) in fbx)
            {
                list.Add(E($"Assets/Materials/FBX/{name}.mat",
                    Tex("Weapons", baseSet, "Albedo"), Tex("Weapons", baseSet, "Normal"), Tex("Weapons", baseSet, "MaskMap"),
                    tint, bumpScale: bump));
            }

            // --- 12 материалов RomanColumn: GenericDark = generic-сет × (0.80, 0.77, 0.71) ---
            for (int s = 0; s <= 3; s++)
            {
                foreach (string kind in new[] { "Shaft", "Generic", "GenericDark" })
                {
                    string prefix = kind == "Shaft" ? $"Column_S{s}_Shaft" : $"Column_S{s}_Generic";
                    Color tint = kind == "GenericDark" ? new Color(0.80f, 0.77f, 0.71f) : white;
                    list.Add(E($"Assets/Materials/Props/M_Column_{kind}_S{s}.mat",
                        Tex("Props", prefix, "Albedo"), Tex("Props", prefix, "Normal"), Tex("Props", prefix, "MaskMap"),
                        tint, bumpScale: 1.0f));
                }
            }

            // --- «Мороз»: 8 собственных. Normal — только Frame/Hose (из height-карт);
            //     Polymer — без карт данных: скаляры финала (metal 0, rough 0.82). ---
            var moroz = new[]
            {
                ("Frame", true, true), ("Hose", true, true), ("SteelDark", false, true),
                ("SteelFrost", false, true), ("SteelLight", false, true), ("SteelWand", false, true),
                ("Tank", false, true),
            };
            foreach (var (suf, hasNormal, hasMask) in moroz)
            {
                list.Add(E($"Assets/Materials/Weapons/M_Moroz_{suf}.mat",
                    Tex("Weapons", $"Moroz_{suf}", "Albedo"),
                    hasNormal ? Tex("Weapons", $"Moroz_{suf}", "Normal") : null,
                    hasMask ? Tex("Weapons", $"Moroz_{suf}", "MaskMap") : null, white));
            }
            list.Add(E("Assets/Materials/Weapons/M_Moroz_Polymer.mat",
                Tex("Weapons", "Moroz_Polymer", "Albedo"), null, null, white,
                metallic: 0f, smoothness: 0.18f));

            // --- «Ржавчина»: 7 текстурных (albedo+mask) + NozzleSlot-константа ---
            foreach (string suf in new[] { "YellowTank", "AcidGreen", "Polymer", "DarkMetal", "Rubber", "CapPolymer", "Webbing" })
            {
                list.Add(E($"Assets/Materials/Weapons/M_Rzh_{suf}.mat",
                    Tex("Weapons", $"Rzh_{suf}", "Albedo"), null, Tex("Weapons", $"Rzh_{suf}", "MaskMap"), white));
            }
            list.Add(E("Assets/Materials/Weapons/M_Rzh_NozzleSlot.mat", null, null, null,
                new Color(0.001f, 0.001f, 0.001f), metallic: 0f, smoothness: 0.1f));

            // --- «Пекло»: 2 собственных полных сета ---
            foreach (string suf in new[] { "Polymer", "StencilPlate" })
            {
                list.Add(E($"Assets/Materials/Weapons/M_Peklo_{suf}.mat",
                    Tex("Weapons", $"Peklo_{suf}", "Albedo"), Tex("Weapons", $"Peklo_{suf}", "Normal"),
                    Tex("Weapons", $"Peklo_{suf}", "MaskMap"), white));
            }

            // --- Арбалет: 2 собственных сета + плоский бордо-полимер ---
            foreach (string suf in new[] { "WoodStock", "LimbLaminate" })
            {
                list.Add(E($"Assets/Materials/Weapons/M_Crossbow_{suf}.mat",
                    Tex("Weapons", $"Crossbow_{suf}", "Albedo"), Tex("Weapons", $"Crossbow_{suf}", "Normal"),
                    Tex("Weapons", $"Crossbow_{suf}", "MaskMap"), white));
            }
            list.Add(E("Assets/Materials/Weapons/M_Crossbow_BurgundyPolymer.mat", null,
                Tex("Weapons", "Crossbow_LimbLaminate", "Normal"), Tex("Weapons", "Crossbow_LimbLaminate", "MaskMap"),
                new Color(0.45f, 0.10f, 0.14f)));

            // --- Патроны: 24 текстурных (build_ammo.py; MaskMap: R = metal-константа) ---
            var ammoTex = new[]
            {
                "Brass", "BrassLight", "Copper357", "LeadRust", "LeadDark", "SteelBlued", "SteelPolished",
                "SteelGrey", "SteelLight", "SteelDark", "DiscSteel", "PG7Body", "PG7Nose", "Olive",
                "Canister", "RedPaint", "CastIron", "Wood", "Fletch", "NetCord", "CaseRed", "SignalOrange",
                "Ice", "Acid",
            };
            var ammoKey = new Dictionary<string, string>
            {
                { "Brass", "brass" }, { "BrassLight", "brasslight" }, { "Copper357", "copper" },
                { "LeadRust", "lead_rust" }, { "LeadDark", "lead_dark" }, { "SteelBlued", "blued" },
                { "SteelPolished", "steel_polished" }, { "SteelGrey", "steel_grey" }, { "SteelLight", "steel_light" },
                { "SteelDark", "steel_dark" }, { "DiscSteel", "disc_steel" }, { "PG7Body", "pg7_body" },
                { "PG7Nose", "pg7_nose" }, { "Olive", "olive" }, { "Canister", "canister" },
                { "RedPaint", "red_paint" }, { "CastIron", "cast_iron" }, { "Wood", "wood" },
                { "Fletch", "fletch" }, { "NetCord", "netcord" }, { "CaseRed", "red_plastic" },
                { "SignalOrange", "orange" }, { "Ice", "ice" }, { "Acid", "acid" },
            };
            foreach (string suf in ammoTex)
            {
                string key = ammoKey[suf];
                float alpha = suf == "Ice" ? 0.78f : suf == "Acid" ? 0.92f : 1f;
                Color? em = suf == "Acid" ? (Color?)new Color(0.21f, 0.273f, 0.0805f) : null;
                list.Add(E($"Assets/Materials/Ammo/Ammo_{suf}.mat",
                    $"Assets/Art/Ammo/Textures/tex_{key}_albedo.png", null,
                    $"Assets/Art/Ammo/Textures/tex_{key}_maskmap.png",
                    new Color(1, 1, 1, alpha), emission: em, surface: alpha < 1f ? 1f : 0f));
            }
            // --- Патроны: 8 цветовых (без карт; эмиссия = цвет × сила) ---
            var ammoColor = new[]
            {
                ("IceCore", new Color(0.18f, 0.77f, 0.71f), 0.7f, new Color(0.216f, 0.924f, 0.852f), 0f),
                ("Tracer", new Color(1.0f, 0.95f, 0.75f), 0.6f, new Color(3.0f, 2.73f, 1.98f), 0f),
                ("TracerDot", new Color(1, 1, 1), 0.6f, new Color(2, 2, 2), 0f),
                ("PolarisStripe", new Color(0.48f, 0.88f, 1.0f), 0.65f, new Color(1.2f, 2.2f, 2.5f), 0f),
                ("Phosphor", new Color(0.91f, 0.89f, 0.82f), 0.5f, new Color(0.637f, 0.623f, 0.574f), 0f),
                ("SparkCore", new Color(0.75f, 0.91f, 1.0f), 0.7f, new Color(2.25f, 2.73f, 3.0f), 0f),
                ("BeamCore", new Color(1, 1, 1), 0.7f, new Color(3, 3, 3), 0f),
                ("BeamShell", new Color(0.54f, 0.35f, 0.78f, 0.55f), 0.6f, new Color(0.864f, 0.56f, 1.248f), 1f),
            };
            foreach (var (suf, color, smoothness, emission, surface) in ammoColor)
            {
                list.Add(E($"Assets/Materials/Ammo/Ammo_{suf}.mat", null, null, null, color,
                    metallic: 0f, smoothness: smoothness, emission: emission, surface: surface));
            }

            // --- Гигант: ручные материалы спеки (тинты авторские — не контролируем) ---
            list.Add(E("Assets/Materials/Props/M_GiantCarBody.mat", null, null, null, null,
                metallic: 0.6f, smoothness: 0.5f, surface: null));
            list.Add(E("Assets/Materials/Props/M_GiantCarGlass.mat", null, null, null, null,
                metallic: null, smoothness: null, surface: 1f));
            list.Add(E("Assets/Materials/Props/M_GiantCarTire.mat", null, null, null, null,
                metallic: null, smoothness: null, surface: null));
            list.Add(E("Assets/Materials/Props/M_GiantDangerZone.mat", null, null, null, null,
                metallic: null, smoothness: null, surface: 1f));

            return list;
        }

        // ---------- MaskMap: ожидаемый R-канал ----------
        // value >= 0: константа metal*255; value == -1: R = R карты _Metalness того же сета.
        private static readonly Dictionary<string, float> MaskMetal = BuildMaskMetal();

        private static Dictionary<string, float> BuildMaskMetal()
        {
            var d = new Dictionary<string, float>();
            var constSets = new Dictionary<string, float>
            {
                { "Asphalt", 0 }, { "SidewalkTiles", 0 }, { "RoadMarking", 0 }, { "Curb", 0 },
                { "Buildings_PanelConcrete", 0 }, { "Buildings_FacadePanel", 0 }, { "Buildings_BrickWall", 0 },
                { "Buildings_FacadeBrick", 0 }, { "Buildings_Plaster", 0 }, { "Buildings_ConcreteSlabs", 0 },
                { "Buildings_Rubble", 0 }, { "T_ZombieSkin_Body", 0 }, { "T_ZombieSkin_Face", 0 },
                { "T_Cloth_Suit", 0 }, { "T_Cloth_Shirt", 0 }, { "T_Cloth_Jeans", 0 }, { "T_Cloth_WorkUniform", 0 },
                { "ArenaAsphalt", 0 }, { "ArenaGreenhouseSoil", 0 }, { "ArenaProfSheet", 0.55f },
                { "ArenaStageWood", 0 }, { "BarrelBlue", 0.35f }, { "BarrelRust", 0.30f }, { "ColumnGlass", 0 },
                { "ColumnPegboard", 0.6f }, { "ColumnSteel", 0.85f }, { "ConcreteBase", 0 },
                { "GateDoor_S0", 0.15f }, { "GateDoor_S1", 0.15f }, { "GateDoor_S2", 0.15f }, { "GateDoor_S3", 0.15f },
                { "GateFrame", 0.15f }, { "PlasticCase", 0 }, { "PlasticCaseOlive", 0 }, { "SandbagFabric", 0 },
                { "TrussMetal", 0.85f },
            };
            foreach (var kv in constSets)
            {
                string folder = kv.Key.StartsWith("Buildings_") ? "Buildings"
                    : kv.Key.StartsWith("T_") ? "Characters"
                    : (kv.Key == "Asphalt" || kv.Key == "SidewalkTiles" || kv.Key == "RoadMarking" || kv.Key == "Curb") ? "Roads"
                    : "Props";
                d[$"Assets/Art/Textures/{folder}/{kv.Key}_MaskMap.png"] = kv.Value;
            }
            foreach (string w in new[] { "BluedSteel", "Brass", "GunPlastic", "PaintedMetalYellow", "RustMetal", "WoodStock" })
                d[$"Assets/Art/Textures/Weapons/{w}_MaskMap.png"] = -1f;
            for (int s = 0; s <= 3; s++)
            {
                d[$"Assets/Art/Textures/Props/Column_S{s}_Shaft_MaskMap.png"] = 0f;
                d[$"Assets/Art/Textures/Props/Column_S{s}_Generic_MaskMap.png"] = 0f;
            }
            var morozMetal = new Dictionary<string, float>
            {
                { "Frame", 0f }, { "Hose", 0f }, { "SteelDark", 0.85f }, { "SteelFrost", 0.55f },
                { "SteelLight", 0.9f }, { "SteelWand", 0.9f }, { "Tank", 0.9f },
            };
            foreach (var kv in morozMetal) d[$"Assets/Art/Textures/Weapons/Moroz_{kv.Key}_MaskMap.png"] = kv.Value;
            var rzhMetal = new Dictionary<string, float>
            {
                { "YellowTank", 0f }, { "DarkMetal", 0.8f }, { "AcidGreen", 0f }, { "Polymer", 0.05f },
                { "Rubber", 0f }, { "CapPolymer", 0f }, { "Webbing", 0f },
            };
            foreach (var kv in rzhMetal) d[$"Assets/Art/Textures/Weapons/Rzh_{kv.Key}_MaskMap.png"] = kv.Value;
            var ammoMetal = new Dictionary<string, float>
            {
                { "brass", 0.9f }, { "brasslight", 0.9f }, { "copper", 0.95f }, { "lead_rust", 0.2f },
                { "lead_dark", 0.2f }, { "blued", 0.85f }, { "steel_polished", 1.0f }, { "steel_grey", 0.9f },
                { "steel_light", 0.9f }, { "steel_dark", 0.8f }, { "disc_steel", 0.9f }, { "pg7_body", 0.6f },
                { "pg7_nose", 0.3f }, { "olive", 0.4f }, { "canister", 0.5f }, { "red_paint", 0.2f },
                { "cast_iron", 0.5f }, { "wood", 0f }, { "fletch", 0f }, { "netcord", 0f },
                { "red_plastic", 0f }, { "orange", 0.1f }, { "ice", 0f }, { "acid", 0f },
            };
            foreach (var kv in ammoMetal) d[$"Assets/Art/Ammo/Textures/tex_{kv.Key}_maskmap.png"] = kv.Value;
            // Замер по принятым финалам (константы интегратора, спеками не заданы):
            d["Assets/Art/Textures/Weapons/Peklo_Polymer_MaskMap.png"] = 0f;
            d["Assets/Art/Textures/Weapons/Peklo_StencilPlate_MaskMap.png"] = 12f / 255f;
            d["Assets/Art/Textures/Weapons/Crossbow_WoodStock_MaskMap.png"] = 0f;
            d["Assets/Art/Textures/Weapons/Crossbow_LimbLaminate_MaskMap.png"] = 25f / 255f;
            return d;
        }

        // ---------- FBX-remap: модель -> слоты; слот -> материал (зеркало MaterialIntegration) ----------
        private static readonly Dictionary<string, string[]> ModelSlots = new Dictionary<string, string[]>
        {
            { "Peklo", new[] { "Peklo_SteelOlive", "Peklo_DarkMetal", "Peklo_RedMark", "Peklo_Polymer", "Peklo_StencilPlate" } },
            { "Teneta", new[] { "Teneta_Polymer", "Teneta_Steel", "Teneta_DarkMetal" } },
            { "Moroz", new[] { "Moroz_FrameDark", "Moroz_Tank", "Moroz_SteelDark", "Moroz_SteelFrost", "Moroz_SteelWand", "Moroz_Polymer", "Moroz_SteelLight", "Moroz_Hose" } },
            { "Rzhavchina", new[] { "Rzh_YellowTank", "Rzh_AcidGreen", "Rzh_Polymer", "Rzh_DarkMetal", "Rzh_Rubber", "Rzh_CapPolymer", "Rzh_Webbing", "Rzh_NozzleSlot" } },
            { "Crossbow", new[] { "LF_BluedSteel", "LF_BurgundyPolymer", "LF_LimbLaminate", "LF_WoodStock" } },
            { "TrussTower", new[] { "Truss_Alu" } },
            { "TrussBeam", new[] { "Truss_Alu" } },
            { "TowerCrane", new[] { "Crane_Yellow", "Crane_Concrete", "Crane_Dark" } },
            { "Transformer", new[] { "Tr_Body", "Tr_Dark", "Tr_Ceramic" } },
            { "BusbarBridge", new[] { "Bus_Concrete", "Bus_Steel", "Tr_Ceramic" } },
            { "BusbarBridge_LOD1", new[] { "Bus_Concrete", "Bus_Steel", "Tr_Ceramic" } },
            { "BusbarBridge_LOD2", new[] { "Bus_Concrete", "Bus_Steel", "Tr_Ceramic" } },
            { "RomanColumn_S0", new[] { "ColumnStone_Shaft_S0", "ColumnStone_Generic_S0", "ColumnStone_GenericDark_S0" } },
            { "RomanColumn_S1", new[] { "ColumnStone_Shaft_S1", "ColumnStone_Generic_S1", "ColumnStone_GenericDark_S1" } },
            { "RomanColumn_S2", new[] { "ColumnStone_Shaft_S2", "ColumnStone_Generic_S2", "ColumnStone_GenericDark_S2" } },
            { "RomanColumn_S3", new[] { "ColumnStone_Shaft_S3", "ColumnStone_Generic_S3", "ColumnStone_GenericDark_S3" } },
        };

        private static readonly Dictionary<string, string> SlotToMat = new Dictionary<string, string>
        {
            { "Peklo_SteelOlive", "M_FBX_OliveSteel" }, { "Peklo_DarkMetal", "M_FBX_DarkMetal" }, { "Peklo_RedMark", "M_FBX_RedPaint" },
            { "Peklo_Polymer", "M_Peklo_Polymer" }, { "Peklo_StencilPlate", "M_Peklo_StencilPlate" }, { "Bus_Concrete", "M_ConcreteBase" },
            { "Moroz_FrameDark", "M_Moroz_Frame" }, { "Moroz_Tank", "M_Moroz_Tank" }, { "Moroz_SteelDark", "M_Moroz_SteelDark" },
            { "Moroz_SteelFrost", "M_Moroz_SteelFrost" }, { "Moroz_SteelWand", "M_Moroz_SteelWand" }, { "Moroz_Polymer", "M_Moroz_Polymer" },
            { "Moroz_SteelLight", "M_Moroz_SteelLight" }, { "Moroz_Hose", "M_Moroz_Hose" },
            { "Teneta_Polymer", "M_FBX_Polymer" }, { "Teneta_Steel", "M_FBX_Steel" }, { "Teneta_DarkMetal", "M_FBX_DarkMetal" },
            { "Rzh_YellowTank", "M_Rzh_YellowTank" }, { "Rzh_AcidGreen", "M_Rzh_AcidGreen" }, { "Rzh_Polymer", "M_Rzh_Polymer" },
            { "Rzh_DarkMetal", "M_Rzh_DarkMetal" }, { "Rzh_Rubber", "M_Rzh_Rubber" }, { "Rzh_CapPolymer", "M_Rzh_CapPolymer" },
            { "Rzh_Webbing", "M_Rzh_Webbing" }, { "Rzh_NozzleSlot", "M_Rzh_NozzleSlot" },
            { "LF_BluedSteel", "M_FBX_Steel" }, { "LF_BurgundyPolymer", "M_Crossbow_BurgundyPolymer" },
            { "LF_LimbLaminate", "M_Crossbow_LimbLaminate" }, { "LF_WoodStock", "M_Crossbow_WoodStock" },
            { "Truss_Alu", "M_TrussMetal" },
            { "Crane_Yellow", "M_FBX_CraneYellow" }, { "Crane_Concrete", "M_ConcreteBase" }, { "Crane_Dark", "M_FBX_DarkMetal" },
            { "Tr_Body", "M_FBX_TransformerBody" }, { "Tr_Dark", "M_FBX_DarkMetal" }, { "Tr_Ceramic", "M_FBX_Ceramic" },
            { "Bus_Steel", "M_FBX_Steel" },
            { "ColumnStone_Shaft_S0", "M_Column_Shaft_S0" }, { "ColumnStone_Generic_S0", "M_Column_Generic_S0" }, { "ColumnStone_GenericDark_S0", "M_Column_GenericDark_S0" },
            { "ColumnStone_Shaft_S1", "M_Column_Shaft_S1" }, { "ColumnStone_Generic_S1", "M_Column_Generic_S1" }, { "ColumnStone_GenericDark_S1", "M_Column_GenericDark_S1" },
            { "ColumnStone_Shaft_S2", "M_Column_Shaft_S2" }, { "ColumnStone_Generic_S2", "M_Column_Generic_S2" }, { "ColumnStone_GenericDark_S2", "M_Column_GenericDark_S2" },
            { "ColumnStone_Shaft_S3", "M_Column_Shaft_S3" }, { "ColumnStone_Generic_S3", "M_Column_Generic_S3" }, { "ColumnStone_GenericDark_S3", "M_Column_GenericDark_S3" },
        };

        public static int ApplyAll()
        {
            _fixes = 0;
            Shader lit = Shader.Find("Universal Render Pipeline/Lit");
            if (lit == null) { Debug.LogError("[MaterialAudit] URP Lit не найден"); return -1; }

            var registry = BuildRegistry();
            var matsByName = new Dictionary<string, Material>();
            foreach (string guid in AssetDatabase.FindAssets("t:Material", new[] { "Assets/Materials" }))
            {
                var m = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(guid));
                if (m != null) matsByName[m.name] = m;
            }

            foreach (Expect e in registry)
            {
                var mat = AssetDatabase.LoadAssetAtPath<Material>(e.MatPath);
                if (mat == null) { Debug.LogError($"[MaterialAudit] Нет материала {e.MatPath}"); _fixes++; continue; }
                CheckMaterial(mat, lit, e);
            }

            CheckMaskMaps();
            CheckRemaps(matsByName);
            AssetDatabase.SaveAssets();
            return _fixes;
        }

        private static void CheckMaterial(Material mat, Shader lit, Expect e)
        {
            bool dirty = false;
            if (mat.shader != lit) { mat.shader = lit; dirty = true; Fix(mat, "шейдер != URP Lit"); }

            dirty |= CheckTex(mat, "_BaseMap", e.BaseMap);
            dirty |= CheckTex(mat, "_MainTex", e.BaseMap);
            dirty |= CheckTex(mat, "_BumpMap", e.BumpMap);
            dirty |= CheckTex(mat, "_MetallicGlossMap", e.MaskMap);

            if (e.Tint.HasValue && !ColorEq(mat.GetColor("_BaseColor"), e.Tint.Value)) { mat.SetColor("_BaseColor", e.Tint.Value); mat.SetColor("_Color", e.Tint.Value); dirty = true; Fix(mat, "_BaseColor"); }
            if (e.Metallic.HasValue && !Approx(mat.GetFloat("_Metallic"), e.Metallic.Value)) { mat.SetFloat("_Metallic", e.Metallic.Value); dirty = true; Fix(mat, "_Metallic"); }
            if (e.Smoothness.HasValue && !Approx(mat.GetFloat("_Smoothness"), e.Smoothness.Value)) { mat.SetFloat("_Smoothness", e.Smoothness.Value); dirty = true; Fix(mat, "_Smoothness"); }
            if (e.BumpScale.HasValue && mat.HasProperty("_BumpScale") && !Approx(mat.GetFloat("_BumpScale"), e.BumpScale.Value)) { mat.SetFloat("_BumpScale", e.BumpScale.Value); dirty = true; Fix(mat, "_BumpScale"); }

            dirty |= CheckKeyword(mat, "_NORMALMAP", e.BumpMap != null);
            dirty |= CheckKeyword(mat, "_METALLICSPECGLOSSMAP", e.MaskMap != null);

            if (e.Emission.HasValue)
            {
                if (!ColorEq(mat.GetColor("_EmissionColor"), e.Emission.Value, TolEmission)) { mat.SetColor("_EmissionColor", e.Emission.Value); dirty = true; Fix(mat, "_EmissionColor"); }
                dirty |= CheckKeyword(mat, "_EMISSION", true);
            }
            if (e.Surface.HasValue)
            {
                if (!Approx(mat.GetFloat("_Surface"), e.Surface.Value)) { mat.SetFloat("_Surface", e.Surface.Value); dirty = true; Fix(mat, "_Surface"); }
                dirty |= CheckKeyword(mat, "_SURFACE_TYPE_TRANSPARENT", e.Surface.Value > 0.5f);
            }
            if (dirty) EditorUtility.SetDirty(mat);
        }

        private static bool CheckTex(Material mat, string prop, string wantPath)
        {
            Texture want = wantPath == null ? null : AssetDatabase.LoadAssetAtPath<Texture2D>(wantPath);
            if (wantPath != null && want == null) { Debug.LogError($"[MaterialAudit] {mat.name}: нет текстуры {wantPath}"); return false; }
            if (mat.GetTexture(prop) == want) return false;
            mat.SetTexture(prop, want);
            Fix(mat, $"{prop} -> {(wantPath ?? "пусто")}");
            return true;
        }

        private static bool CheckKeyword(Material mat, string keyword, bool want)
        {
            if (mat.IsKeywordEnabled(keyword) == want) return false;
            if (want) mat.EnableKeyword(keyword); else mat.DisableKeyword(keyword);
            Fix(mat, $"keyword {keyword} = {want}");
            return true;
        }

        private static void CheckMaskMaps()
        {
            foreach (var kv in MaskMetal)
            {
                string maskPath = kv.Key;
                Texture2D mask = LoadPng(maskPath);
                if (mask == null) { Debug.LogError($"[MaterialAudit] Нет MaskMap {maskPath}"); _fixes++; continue; }
                Color32[] px = mask.GetPixels32();
                bool bad;
                if (kv.Value >= 0f)
                {
                    byte want = (byte)Mathf.RoundToInt(Mathf.Clamp01(kv.Value) * 255f);
                    bad = false;
                    foreach (Color32 c in px) if (c.r != want) { bad = true; break; }
                    if (bad)
                    {
                        for (int i = 0; i < px.Length; i++) px[i].r = want;
                        SavePng(maskPath, mask, px);
                        _fixes++; Debug.Log($"[MaterialAudit] MaskMap {maskPath}: R := {want} (metal {kv.Value})");
                    }
                }
                else
                {
                    string metalPath = maskPath.Replace("_MaskMap.png", "_Metalness.png");
                    Texture2D metal = LoadPng(metalPath);
                    if (metal == null || metal.width != mask.width || metal.height != mask.height)
                    { Debug.LogError($"[MaterialAudit] {maskPath}: нет/не совпала Metalness {metalPath}"); _fixes++; continue; }
                    Color32[] mp = metal.GetPixels32();
                    bad = false;
                    for (int i = 0; i < px.Length; i++) if (px[i].r != mp[i].r) { bad = true; break; }
                    if (bad)
                    {
                        for (int i = 0; i < px.Length; i++) px[i].r = mp[i].r;
                        SavePng(maskPath, mask, px);
                        _fixes++; Debug.Log($"[MaterialAudit] MaskMap {maskPath}: R := Metalness-карта");
                    }
                    Object.DestroyImmediate(metal);
                }
                Object.DestroyImmediate(mask);
            }
        }

        private static void CheckRemaps(Dictionary<string, Material> matsByName)
        {
            foreach (var kv in ModelSlots)
            {
                string path = $"Assets/Art/Models/{kv.Key}.fbx";
                var importer = AssetImporter.GetAtPath(path) as ModelImporter;
                if (importer == null) continue; // модели может ещё не быть в проекте
                var map = importer.GetExternalObjectMap();
                bool changed = false;
                foreach (string slot in kv.Value)
                {
                    if (!SlotToMat.TryGetValue(slot, out string matName)) continue;
                    if (!matsByName.TryGetValue(matName, out Material mat)) { Debug.LogError($"[MaterialAudit] Нет материала {matName}"); _fixes++; continue; }
                    var id = new AssetImporter.SourceAssetIdentifier(typeof(Material), slot);
                    if (!map.TryGetValue(id, out Object cur) || cur != mat)
                    {
                        importer.AddRemap(id, mat);
                        changed = true;
                        _fixes++; Debug.Log($"[MaterialAudit] {kv.Key}: remap {slot} -> {matName}");
                    }
                }
                if (changed) importer.SaveAndReimport();
            }
        }

        private static Texture2D LoadPng(string assetPath)
        {
            string full = Path.Combine(Application.dataPath, assetPath.Substring("Assets/".Length));
            if (!File.Exists(full)) return null;
            var t = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            if (!t.LoadImage(File.ReadAllBytes(full))) { Object.DestroyImmediate(t); return null; }
            return t;
        }

        private static void SavePng(string assetPath, Texture2D src, Color32[] px)
        {
            var t = new Texture2D(src.width, src.height, TextureFormat.RGBA32, false);
            t.SetPixels32(px);
            t.Apply();
            string full = Path.Combine(Application.dataPath, assetPath.Substring("Assets/".Length));
            File.WriteAllBytes(full, t.EncodeToPNG());
            Object.DestroyImmediate(t);
            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);
        }

        private static bool Approx(float a, float b) { return Mathf.Abs(a - b) <= Tol; }
        private static bool ColorEq(Color a, Color b, float tol = Tol)
        {
            return Mathf.Abs(a.r - b.r) <= tol && Mathf.Abs(a.g - b.g) <= tol
                && Mathf.Abs(a.b - b.b) <= tol && Mathf.Abs(a.a - b.a) <= tol;
        }
        private static void Fix(Material mat, string what) { _fixes++; Debug.Log($"[MaterialAudit] {mat.name}: {what}"); }
    }
}
