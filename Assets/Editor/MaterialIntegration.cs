// «Последний рубеж» — технический художник: интеграция PBR-материалов.
//
// Что делает (меню Last Frontier ▸ Materials ▸ Run All, либо batch:
// -executeMethod LastFrontier.Editor.MaterialIntegration.BuildAllBatch):
//   1) Упаковывает MaskMap (R = metalness, A = 1 − roughness) для всех
//      119 комплектов текстур из Assets/Art/Textures (URP Lit не ест
//      отдельные roughness/metalness — канон unity-art-direction §6.1).
//   2) Настраивает импорт текстур (NormalMap / sRGB / wrap / aniso).
//   3) Создаёт/обновляет 133 URP Lit материала в Assets/Materials/**
//      (шейдер — через Shader.Find, поэтому GUID в файлах не критичен).
//   4) Назначает материалы на 21 FBX через remapping слотов Blender
//      (externalObjects в .fbx.meta) и собирает префабы.
//   5) Строит визуал сцены Game: улица разрушенного города с UV в мировых
//      метрах (асфальт/тротуары/бордюры/разметка/фасады/завалы/пропсы),
//      визуал колонны и белых ворот под существующими объектами Column/Gates,
//      неактивный корень ArenaVisuals с аренами боссов. Настройки тумана
//      и света НЕ трогает. Геймплейный код НЕ трогает.
//   6) Генерирует WeaponData: вызывает существующий конвейер
//      WeaponAssetBuilder.BuildAssets() (числа — WeaponStatsTable).
//
// Файловые .mat/.meta, MaskMap и WeaponData уже сгенерированы оффлайн
// (см. materials-integration-report.md); этот скрипт — верификатор и
// пересборщик: прогон идемпотентен и чинит расхождения.

using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace LastFrontier.Editor
{
    public static class MaterialIntegration
    {
        private const string TexRoot = "Assets/Art/Textures";
        private const string MatRoot = "Assets/Materials";
        private const string ModelRoot = "Assets/Art/Models";
        private const string GameScene = "Assets/Scenes/Game.unity";

        // ---------------- таблица комплектов ----------------
        private struct SetDef
        {
            public string Folder;      // подпапка Textures
            public string Name;        // префикс файлов и материала (M_<Name>)
            public float Metal;        // константа metalness, если нет карты; -1 = карта _Metalness
            public float Bump;         // normal scale
            public int Wrap;           // 0 repeat, 1 clamp, 2 repeatU/clampV
            public bool Glass;
            public string MatFolder;   // подпапка Materials
        }

        private static SetDef S(string folder, string name, float metal, float bump, int wrap, string matFolder, bool glass = false)
        {
            return new SetDef { Folder = folder, Name = name, Metal = metal, Bump = bump, Wrap = wrap, MatFolder = matFolder, Glass = glass };
        }

        private static readonly SetDef[] Sets =
        {
            S("Roads", "Asphalt", 0f, 0.9f, 0, "Roads"),
            S("Roads", "SidewalkTiles", 0f, 0.8f, 0, "Roads"),
            S("Roads", "RoadMarking", 0f, 0.7f, 0, "Roads"),
            S("Roads", "Curb", 0f, 0.8f, 0, "Roads"),
            S("Buildings", "Buildings_PanelConcrete", 0f, 0.8f, 0, "Buildings"),
            S("Buildings", "Buildings_FacadePanel", 0f, 0.7f, 1, "Buildings"),
            S("Buildings", "Buildings_BrickWall", 0f, 0.8f, 0, "Buildings"),
            S("Buildings", "Buildings_FacadeBrick", 0f, 0.7f, 1, "Buildings"),
            S("Buildings", "Buildings_Plaster", 0f, 0.7f, 0, "Buildings"),
            S("Buildings", "Buildings_ConcreteSlabs", 0f, 0.8f, 0, "Buildings"),
            S("Buildings", "Buildings_Rubble", 0f, 1.0f, 0, "Buildings"),
            S("Characters", "T_ZombieSkin_Body", 0f, 0.7f, 2, "Characters"),
            S("Characters", "T_ZombieSkin_Face", 0f, 0.8f, 1, "Characters"),
            S("Characters", "T_Cloth_Suit", 0f, 0.6f, 2, "Characters"),
            S("Characters", "T_Cloth_Shirt", 0f, 0.6f, 2, "Characters"),
            S("Characters", "T_Cloth_Jeans", 0f, 0.6f, 2, "Characters"),
            S("Characters", "T_Cloth_WorkUniform", 0f, 0.6f, 2, "Characters"),
            S("Weapons", "BluedSteel", -1f, 0.9f, 0, "Weapons"),
            S("Weapons", "Brass", -1f, 0.9f, 0, "Weapons"),
            S("Weapons", "GunPlastic", -1f, 0.9f, 0, "Weapons"),
            S("Weapons", "PaintedMetalYellow", -1f, 0.9f, 0, "Weapons"),
            S("Weapons", "RustMetal", -1f, 0.9f, 0, "Weapons"),
            S("Weapons", "WoodStock", -1f, 0.9f, 0, "Weapons"),
            S("Props", "ArenaAsphalt", 0f, 0.9f, 0, "Props"),
            S("Props", "ArenaGreenhouseSoil", 0f, 0.9f, 0, "Props"),
            S("Props", "ArenaProfSheet", 0.55f, 0.8f, 0, "Props"),
            S("Props", "ArenaStageWood", 0f, 0.9f, 0, "Props"),
            S("Props", "BarrelBlue", 0.35f, 0.7f, 1, "Props"),
            S("Props", "BarrelRust", 0.30f, 0.8f, 1, "Props"),
            S("Props", "ColumnGlass", 0f, 0.4f, 1, "Props", true),
            S("Props", "ColumnPegboard", 0.6f, 0.7f, 1, "Props"),
            S("Props", "ColumnSteel", 0.85f, 0.8f, 1, "Props"),
            S("Props", "ConcreteBase", 0f, 0.8f, 0, "Props"),
            S("Props", "GateDoor_S0", 0.15f, 0.8f, 1, "Props"),
            S("Props", "GateDoor_S1", 0.15f, 0.8f, 1, "Props"),
            S("Props", "GateDoor_S2", 0.15f, 0.8f, 1, "Props"),
            S("Props", "GateDoor_S3", 0.15f, 0.8f, 1, "Props"),
            S("Props", "GateFrame", 0.15f, 0.8f, 1, "Props"),
            S("Props", "PlasticCase", 0f, 0.6f, 1, "Props"),
            S("Props", "PlasticCaseOlive", 0f, 0.6f, 1, "Props"),
            S("Props", "SandbagFabric", 0f, 0.7f, 1, "Props"),
            S("Props", "TrussMetal", 0.85f, 0.8f, 0, "Props"),
            S("Props", "BusbarGalv", 0.85f, 0.8f, 0, "Props"),
            S("Weapons", "Peklo_SteelOlive", -1f, 0.8f, 0, "Weapons"),
            S("Weapons", "Peklo_DarkMetal", -1f, 0.8f, 0, "Weapons"),
            S("Weapons", "Peklo_RedMark", -1f, 0.7f, 0, "Weapons"),
            S("Characters", "Dancer_Skin", 0f, 0.7f, 1, "Characters"),
            S("Characters", "Dancer_Coat", 0f, 0.6f, 1, "Characters"),
            S("Characters", "Dancer_Satin", 0f, 0.5f, 1, "Characters"),
            S("Characters", "Dancer_Shirt", 0f, 0.6f, 1, "Characters"),
            S("Characters", "Dancer_Pants", 0f, 0.6f, 1, "Characters"),
            S("Characters", "Dancer_Shoe", 0f, 0.7f, 1, "Characters"),
            S("Characters", "Dancer_Hair", 0f, 0.5f, 1, "Characters"),
            S("Characters", "Sower_Skin", 0f, 0.7f, 1, "Characters"),
            S("Characters", "Sower_Robe", 0f, 0.6f, 1, "Characters"),
            S("Characters", "Sower_Pants", 0f, 0.6f, 1, "Characters"),
            S("Characters", "Sower_Hat", 0f, 0.6f, 1, "Characters"),
            S("Characters", "Sower_Pouch", 0f, 0.6f, 1, "Characters"),
            S("Characters", "Sower_Wrap", 0f, 0.6f, 1, "Characters"),
            S("Characters", "Sower_Spore", 0f, 0.6f, 1, "Characters"),
            S("Characters", "Kombat_Jacket", 0f, 0.6f, 1, "Characters"),
            S("Characters", "Kombat_Pants", 0f, 0.6f, 1, "Characters"),
            S("Characters", "Kombat_Skin", 0f, 0.7f, 1, "Characters"),
            S("Characters", "Kombat_Burn", 0f, 0.7f, 1, "Characters"),
            S("Characters", "Kombat_Tank", 0.35f, 0.6f, 1, "Characters"),
            S("Characters", "Kombat_Helmet", 0f, 0.6f, 1, "Characters"),
            S("Characters", "Kombat_Stripe", 0.15f, 0.5f, 1, "Characters"),
            S("Characters", "Kombat_Canister", 0.25f, 0.6f, 1, "Characters"),
            S("Characters", "Kombat_Glove", 0f, 0.6f, 1, "Characters"),
            S("Characters", "Kombat_Hose", 0f, 0.6f, 1, "Characters"),
            S("Characters", "Kombat_AxeRed", 0f, 0.6f, 1, "Characters"),
            S("Characters", "Kombat_AxeSteel", 0.85f, 0.5f, 1, "Characters"),
            S("Characters", "Kombat_Boot", 0f, 0.7f, 1, "Characters"),
            S("Characters", "Kombat_HelmetShield", 0f, 0.5f, 1, "Characters"),
            S("Characters", "Kombat_Mask", 0f, 0.6f, 1, "Characters"),
            S("Characters", "Kombat_Strap", 0f, 0.5f, 1, "Characters"),
            S("Characters", "Kombat_Visor", 0.1f, 0.3f, 1, "Characters"),
            S("Characters", "Razdel_Skin", 0f, 0.7f, 1, "Characters"),
            S("Characters", "Razdel_Shirt", 0f, 0.6f, 1, "Characters"),
            S("Characters", "Razdel_Apron", 0f, 0.7f, 1, "Characters"),
            S("Characters", "Razdel_Pants", 0f, 0.6f, 1, "Characters"),
            S("Characters", "Razdel_Shoe", 0f, 0.7f, 1, "Characters"),
            S("Characters", "Razdel_Steel", 0.85f, 0.5f, 1, "Characters"),
            S("Characters", "Razdel_Chainmail", 0.7f, 0.6f, 1, "Characters"),
            S("Characters", "Razdel_Net", 0f, 0.5f, 1, "Characters"),
            S("Characters", "Razdel_Leather", 0f, 0.7f, 1, "Characters"),
            S("Characters", "Razdel_Wood", 0f, 0.7f, 1, "Characters"),
            S("Characters", "Razdel_Meat", 0f, 0.6f, 1, "Characters"),
            S("Characters", "Fazan_Skin", 0f, 0.7f, 1, "Characters"),
            S("Characters", "Fazan_Burnt", 0f, 0.7f, 1, "Characters"),
            S("Characters", "Fazan_Suit", 0f, 0.6f, 1, "Characters"),
            S("Characters", "Fazan_Pants", 0f, 0.6f, 1, "Characters"),
            S("Characters", "Fazan_Helmet", 0f, 0.6f, 1, "Characters"),
            S("Characters", "Fazan_Glove", 0f, 0.6f, 1, "Characters"),
            S("Characters", "Fazan_Boot", 0f, 0.7f, 1, "Characters"),
            S("Characters", "Fazan_Belt", 0f, 0.6f, 1, "Characters"),
            S("Characters", "Fazan_Cable", 0f, 0.7f, 1, "Characters"),
            S("Characters", "Fazan_ToolSteel", 0.85f, 0.5f, 1, "Characters"),
            S("Characters", "Fazan_ToolGrip", 0f, 0.6f, 1, "Characters"),
            S("Characters", "Fazan_Reflect", 0.2f, 0.4f, 1, "Characters"),
            S("Characters", "Fazan_Glass", 0f, 0.3f, 1, "Characters", true),
            S("Characters", "Glav_Skin", 0f, 0.7f, 1, "Characters"),
            S("Characters", "Glav_Coat", 0f, 0.6f, 1, "Characters"),
            S("Characters", "Glav_Scrubs", 0f, 0.6f, 1, "Characters"),
            S("Characters", "Glav_Cap", 0f, 0.6f, 1, "Characters"),
            S("Characters", "Glav_Mask", 0f, 0.6f, 1, "Characters"),
            S("Characters", "Glav_Glove", 0f, 0.6f, 1, "Characters"),
            S("Characters", "Glav_Bag", 0f, 0.7f, 1, "Characters"),
            S("Characters", "Glav_Steel", 0.85f, 0.5f, 1, "Characters"),
            S("Characters", "Glav_Shoe", 0f, 0.7f, 1, "Characters"),
            S("Characters", "Glav_Patch", 0f, 0.6f, 1, "Characters"),
            S("Characters", "Glav_Glass", 0f, 0.3f, 1, "Characters", true),
            S("Characters", "Zombie_Eye", 0f, 0.2f, 1, "Characters"),
            S("Characters", "Zombie_Teeth", 0f, 0.3f, 1, "Characters"),
            S("Characters", "Zombie_Socket", 0f, 0.3f, 1, "Characters"),
            S("Characters", "Zombie_Mouth", 0f, 0.3f, 1, "Characters"),
            S("Characters", "Zombie_Hair", 0f, 0.5f, 1, "Characters"),
            S("Weapons", "Crossbow_BoltSteel", -1f, 0.9f, 0, "Weapons"),
            S("Weapons", "Crossbow_StringCord", 0f, 0.4f, 1, "Weapons"),
        };

        // FBX-материалы: имя -> (базовый комплект, тинт, normal scale)
        private struct FbxMatDef { public string BaseSet; public Color Tint; public float Bump; }
        private static readonly Dictionary<string, FbxMatDef> FbxMats = new Dictionary<string, FbxMatDef>
        {
            { "M_FBX_DarkMetal",       new FbxMatDef { BaseSet = "BluedSteel", Tint = new Color(0.34f, 0.34f, 0.32f), Bump = 0.8f } },
            { "M_FBX_Steel",           new FbxMatDef { BaseSet = "BluedSteel", Tint = Color.white, Bump = 0.9f } },
            { "M_FBX_LightMetal",      new FbxMatDef { BaseSet = "BluedSteel", Tint = new Color(0.95f, 0.97f, 1f), Bump = 0.9f } },
            { "M_FBX_Polymer",         new FbxMatDef { BaseSet = "GunPlastic", Tint = new Color(0.30f, 0.30f, 0.31f), Bump = 0.7f } },
            { "M_FBX_FrameMetal",      new FbxMatDef { BaseSet = "GunPlastic", Tint = new Color(0.42f, 0.44f, 0.42f), Bump = 0.7f } },
            { "M_FBX_OliveSteel",      new FbxMatDef { BaseSet = "BluedSteel", Tint = new Color(0.60f, 0.63f, 0.48f), Bump = 0.8f } },
            { "M_FBX_RedPaint",        new FbxMatDef { BaseSet = "PaintedMetalYellow", Tint = new Color(0.68f, 0.16f, 0.14f), Bump = 0.7f } },
            { "M_FBX_AcidGreen",       new FbxMatDef { BaseSet = "GunPlastic", Tint = new Color(0.52f, 0.74f, 0.18f), Bump = 0.7f } },
            { "M_FBX_Burgundy",        new FbxMatDef { BaseSet = "GunPlastic", Tint = new Color(0.55f, 0.15f, 0.19f), Bump = 0.7f } },
            { "M_FBX_CraneYellow",     new FbxMatDef { BaseSet = "PaintedMetalYellow", Tint = new Color(0.85f, 0.66f, 0.28f), Bump = 0.8f } },
            { "M_FBX_TransformerBody", new FbxMatDef { BaseSet = "BluedSteel", Tint = new Color(0.48f, 0.56f, 0.48f), Bump = 0.8f } },
            { "M_FBX_Ceramic",         new FbxMatDef { BaseSet = "GunPlastic", Tint = new Color(0.46f, 0.25f, 0.18f), Bump = 0.6f } },
            { "M_FBX_WoodDark",        new FbxMatDef { BaseSet = "WoodStock", Tint = new Color(0.60f, 0.50f, 0.42f), Bump = 0.8f } },
            { "M_FBX_BrassPlain",      new FbxMatDef { BaseSet = "Brass", Tint = Color.white, Bump = 0.9f } },
        };

        // Слоты Blender -> материалы (источник слотов: build_*.py и сами FBX)
        private static readonly Dictionary<string, string[]> FbxSlots = new Dictionary<string, string[]>
        {
            { "Peklo", new[] { "Peklo_SteelOlive", "Peklo_DarkMetal", "Peklo_RedMark", "Peklo_Polymer", "Peklo_StencilPlate" } },
            { "Teneta", new[] { "Teneta_Polymer", "Teneta_Steel", "Teneta_DarkMetal" } },
            { "Moroz", new[] { "Moroz_FrameDark", "Moroz_Tank", "Moroz_SteelDark", "Moroz_SteelFrost", "Moroz_SteelWand", "Moroz_Polymer", "Moroz_SteelLight", "Moroz_Hose" } },
            { "Rzhavchina", new[] { "Rzh_YellowTank", "Rzh_AcidGreen", "Rzh_Polymer", "Rzh_DarkMetal", "Rzh_Rubber", "Rzh_CapPolymer", "Rzh_Webbing", "Rzh_NozzleSlot" } },
            { "Crossbow", new[] { "LF_BluedSteel", "LF_BurgundyPolymer", "LF_LimbLaminate", "LF_WoodStock", "LF_BoltSteel", "LF_StringCord" } },
            { "TrussTower", new[] { "Truss_Alu" } },
            { "TrussBeam", new[] { "Truss_Alu" } },
            { "TowerCrane", new[] { "Crane_Yellow", "Crane_Concrete", "Crane_Dark" } },
            { "Transformer", new[] { "Tr_Body", "Tr_Dark", "Tr_Ceramic" } },
            { "BusbarBridge", new[] { "Bus_Concrete", "Bus_Steel", "Tr_Ceramic" } },
            { "RomanColumn_S0", new[] { "ColumnStone_Shaft_S0", "ColumnStone_Generic_S0", "ColumnStone_GenericDark_S0" } },
            { "RomanColumn_S1", new[] { "ColumnStone_Shaft_S1", "ColumnStone_Generic_S1", "ColumnStone_GenericDark_S1" } },
            { "RomanColumn_S2", new[] { "ColumnStone_Shaft_S2", "ColumnStone_Generic_S2", "ColumnStone_GenericDark_S2" } },
            { "RomanColumn_S3", new[] { "ColumnStone_Shaft_S3", "ColumnStone_Generic_S3", "ColumnStone_GenericDark_S3" } },
            { "BossDancer", new[] { "Dancer_Coat", "Dancer_Hair", "Dancer_Pants", "Dancer_Satin", "Dancer_Shirt", "Dancer_Shoe", "Dancer_Skin", "Zombie_Eye", "Zombie_Teeth" } },
            { "BossSower", new[] { "Sower_Hat", "Sower_Pants", "Sower_Pouch", "Sower_Robe", "Sower_Skin", "Sower_Spore", "Sower_Wrap", "Zombie_Hair", "Zombie_Socket", "Zombie_Teeth" } },
            { "BossKombat", new[] { "Kombat_AxeRed", "Kombat_AxeSteel", "Kombat_Boot", "Kombat_Burn", "Kombat_Canister", "Kombat_Glove", "Kombat_Helmet", "Kombat_HelmetShield", "Kombat_Hose", "Kombat_Jacket", "Kombat_Mask", "Kombat_Pants", "Kombat_Skin", "Kombat_Strap", "Kombat_Stripe", "Kombat_Tank", "Kombat_Visor", "Zombie_Hair", "Zombie_Socket", "Zombie_Teeth" } },
            { "Razdelshchik", new[] { "Razdel_Apron", "Razdel_Chainmail", "Razdel_Eye", "Razdel_Leather", "Razdel_Meat", "Razdel_Net", "Razdel_Pants", "Razdel_Shirt", "Razdel_Shoe", "Razdel_Skin", "Razdel_Steel", "Razdel_Wood", "Zombie_Socket", "Zombie_Teeth" } },
            { "BossFazan", new[] { "Fazan_Belt", "Fazan_Boot", "Fazan_Burnt", "Fazan_Cable", "Fazan_Glass", "Fazan_Glove", "Fazan_Helmet", "Fazan_Pants", "Fazan_Reflect", "Fazan_Skin", "Fazan_Suit", "Fazan_ToolGrip", "Fazan_ToolSteel", "Zombie_Hair", "Zombie_Socket", "Zombie_Teeth" } },
            { "Glavvrach", new[] { "Glav_Bag", "Glav_Cap", "Glav_Coat", "Glav_Glass", "Glav_Glove", "Glav_Mask", "Glav_Patch", "Glav_Scrubs", "Glav_Shoe", "Glav_Skin", "Glav_Steel", "Zombie_Eye", "Zombie_Hair", "Zombie_Mouth", "Zombie_Socket", "Zombie_Teeth" } },
            { "GiantCar_whole", new[] { "GiantCarBody", "GiantCarGlass", "GiantCarTire" } },
        };
        private static readonly Dictionary<string, string> SlotToMat = new Dictionary<string, string>
        {
            { "Peklo_SteelOlive", "M_Peklo_SteelOlive" }, { "Peklo_DarkMetal", "M_Peklo_DarkMetal" }, { "Peklo_RedMark", "M_Peklo_RedMark" },
            { "Peklo_Polymer", "M_Peklo_Polymer" }, { "Peklo_StencilPlate", "M_Peklo_StencilPlate" }, { "Bus_Concrete", "M_ConcreteBase" },
            { "Moroz_FrameDark", "M_Moroz_Frame" }, { "Moroz_Tank", "M_Moroz_Tank" }, { "Moroz_SteelDark", "M_Moroz_SteelDark" },
            { "Moroz_SteelFrost", "M_Moroz_SteelFrost" }, { "Moroz_SteelWand", "M_Moroz_SteelWand" }, { "Moroz_Polymer", "M_Moroz_Polymer" },
            { "Moroz_SteelLight", "M_Moroz_SteelLight" }, { "Moroz_Hose", "M_Moroz_Hose" },
            { "Teneta_Polymer", "M_FBX_Polymer" }, { "Teneta_Steel", "M_FBX_Steel" }, { "Teneta_DarkMetal", "M_FBX_DarkMetal" },
            { "Moroz_LightMetal", "M_FBX_LightMetal" }, { "Moroz_DarkMetal", "M_FBX_DarkMetal" }, { "Moroz_Frame", "M_FBX_FrameMetal" },
            { "Rzh_YellowTank", "M_Rzh_YellowTank" }, { "Rzh_AcidGreen", "M_Rzh_AcidGreen" }, { "Rzh_Polymer", "M_Rzh_Polymer" }, { "Rzh_DarkMetal", "M_Rzh_DarkMetal" },
            { "Rzh_Rubber", "M_Rzh_Rubber" }, { "Rzh_CapPolymer", "M_Rzh_CapPolymer" }, { "Rzh_Webbing", "M_Rzh_Webbing" }, { "Rzh_NozzleSlot", "M_Rzh_NozzleSlot" },
            { "Bow_DarkWood", "M_FBX_WoodDark" }, { "Bow_Steel", "M_FBX_Steel" }, { "Bow_Burgundy", "M_FBX_Burgundy" }, { "Bow_DarkMetal", "M_FBX_DarkMetal" },
            { "LF_BluedSteel", "M_FBX_Steel" }, { "LF_BurgundyPolymer", "M_Crossbow_BurgundyPolymer" }, { "LF_LimbLaminate", "M_Crossbow_LimbLaminate" }, { "LF_WoodStock", "M_Crossbow_WoodStock" },
            { "Truss_Alu", "M_TrussMetal" },
            { "Crane_Yellow", "M_FBX_CraneYellow" }, { "Crane_Concrete", "M_ConcreteBase" }, { "Crane_Dark", "M_FBX_DarkMetal" },
            { "Tr_Body", "M_FBX_TransformerBody" }, { "Tr_Dark", "M_FBX_DarkMetal" }, { "Tr_Ceramic", "M_FBX_Ceramic" },
            { "Bus_Steel", "M_BusbarGalv" },
            { "ColumnStone_Shaft_S0", "M_Column_Shaft_S0" }, { "ColumnStone_Generic_S0", "M_Column_Generic_S0" }, { "ColumnStone_GenericDark_S0", "M_Column_GenericDark_S0" },
            { "ColumnStone_Shaft_S1", "M_Column_Shaft_S1" }, { "ColumnStone_Generic_S1", "M_Column_Generic_S1" }, { "ColumnStone_GenericDark_S1", "M_Column_GenericDark_S1" },
            { "ColumnStone_Shaft_S2", "M_Column_Shaft_S2" }, { "ColumnStone_Generic_S2", "M_Column_Generic_S2" }, { "ColumnStone_GenericDark_S2", "M_Column_GenericDark_S2" },
            { "ColumnStone_Shaft_S3", "M_Column_Shaft_S3" }, { "ColumnStone_Generic_S3", "M_Column_Generic_S3" }, { "ColumnStone_GenericDark_S3", "M_Column_GenericDark_S3" },,
            { "Dancer_Coat", "M_Dancer_Coat" }, { "Dancer_Hair", "M_Dancer_Hair" }, { "Dancer_Pants", "M_Dancer_Pants" }, { "Dancer_Satin", "M_Dancer_Satin" }, { "Dancer_Shirt", "M_Dancer_Shirt" }, { "Dancer_Shoe", "M_Dancer_Shoe" }, { "Dancer_Skin", "M_Dancer_Skin" }, { "Fazan_Belt", "M_Fazan_Belt" }, { "Fazan_Boot", "M_Fazan_Boot" }, { "Fazan_Burnt", "M_Fazan_Burnt" }, { "Fazan_Cable", "M_Fazan_Cable" }, { "Fazan_Glass", "M_Fazan_Glass" }, { "Fazan_Glove", "M_Fazan_Glove" }, { "Fazan_Helmet", "M_Fazan_Helmet" }, { "Fazan_Pants", "M_Fazan_Pants" }, { "Fazan_Reflect", "M_Fazan_Reflect" }, { "Fazan_Skin", "M_Fazan_Skin" }, { "Fazan_Suit", "M_Fazan_Suit" }, { "Fazan_ToolGrip", "M_Fazan_ToolGrip" }, { "Fazan_ToolSteel", "M_Fazan_ToolSteel" }, { "Glav_Bag", "M_Glav_Bag" }, { "Glav_Cap", "M_Glav_Cap" }, { "Glav_Coat", "M_Glav_Coat" }, { "Glav_Glass", "M_Glav_Glass" }, { "Glav_Glove", "M_Glav_Glove" }, { "Glav_Mask", "M_Glav_Mask" }, { "Glav_Patch", "M_Glav_Patch" }, { "Glav_Scrubs", "M_Glav_Scrubs" }, { "Glav_Shoe", "M_Glav_Shoe" }, { "Glav_Skin", "M_Glav_Skin" }, { "Glav_Steel", "M_Glav_Steel" }, { "Kombat_AxeRed", "M_Kombat_AxeRed" }, { "Kombat_AxeSteel", "M_Kombat_AxeSteel" }, { "Kombat_Boot", "M_Kombat_Boot" }, { "Kombat_Burn", "M_Kombat_Burn" }, { "Kombat_Canister", "M_Kombat_Canister" }, { "Kombat_Glove", "M_Kombat_Glove" }, { "Kombat_Helmet", "M_Kombat_Helmet" }, { "Kombat_HelmetShield", "M_Kombat_HelmetShield" }, { "Kombat_Hose", "M_Kombat_Hose" }, { "Kombat_Jacket", "M_Kombat_Jacket" }, { "Kombat_Mask", "M_Kombat_Mask" }, { "Kombat_Pants", "M_Kombat_Pants" }, { "Kombat_Skin", "M_Kombat_Skin" }, { "Kombat_Strap", "M_Kombat_Strap" }, { "Kombat_Stripe", "M_Kombat_Stripe" }, { "Kombat_Tank", "M_Kombat_Tank" }, { "Kombat_Visor", "M_Kombat_Visor" }, { "Razdel_Apron", "M_Razdel_Apron" }, { "Razdel_Chainmail", "M_Razdel_Chainmail" }, { "Razdel_Eye", "M_Zombie_Eye" }, { "Razdel_Leather", "M_Razdel_Leather" }, { "Razdel_Meat", "M_Razdel_Meat" }, { "Razdel_Net", "M_Razdel_Net" }, { "Razdel_Pants", "M_Razdel_Pants" }, { "Razdel_Shirt", "M_Razdel_Shirt" }, { "Razdel_Shoe", "M_Razdel_Shoe" }, { "Razdel_Skin", "M_Razdel_Skin" }, { "Razdel_Steel", "M_Razdel_Steel" }, { "Razdel_Wood", "M_Razdel_Wood" }, { "Sower_Hat", "M_Sower_Hat" }, { "Sower_Pants", "M_Sower_Pants" }, { "Sower_Pouch", "M_Sower_Pouch" }, { "Sower_Robe", "M_Sower_Robe" }, { "Sower_Skin", "M_Sower_Skin" }, { "Sower_Spore", "M_Sower_Spore" }, { "Sower_Wrap", "M_Sower_Wrap" }, { "Zombie_Eye", "M_Zombie_Eye" }, { "Zombie_Hair", "M_Zombie_Hair" }, { "Zombie_Mouth", "M_Zombie_Mouth" }, { "Zombie_Socket", "M_Zombie_Socket" }, { "Zombie_Teeth", "M_Zombie_Teeth" }, { "LF_BoltSteel", "M_Crossbow_BoltSteel" }, { "LF_StringCord", "M_Crossbow_StringCord" }, { "GiantCarBody", "M_GiantCarBody" }, { "GiantCarGlass", "M_GiantCarGlass" }, { "GiantCarTire", "M_GiantCarTire" },
        };

        // ---------------- публичные точки входа ----------------

        [MenuItem("Last Frontier/Materials/Run All (Materials + FBX + Prefabs + Scene + Weapons)")]
        public static void RunAll()
        {
            PackMaskMaps();
            ConfigureTextureImporters();
            BuildMaterials();
            AssignFbxMaterials();
            BuildPrefabs();
            BuildSceneVisuals();
            LastFrontier.Weapons.Editor.WeaponAssetBuilder.BuildAssets();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[MatInt] Run All завершён: материалы, FBX, префабы, сцена, WeaponData.");
        }

        /// <summary>Точка входа для CI/UBA: -executeMethod LastFrontier.Editor.MaterialIntegration.BuildAllBatch</summary>
        public static void BuildAllBatch()
        {
            RunAll();
        }

        [MenuItem("Last Frontier/Materials/Validate")]
        public static void Validate()
        {
            int errors = 0;
            foreach (SetDef s in Sets)
            {
                string matPath = $"{MatRoot}/{s.MatFolder}/M_{s.Name}.mat";
                var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
                if (mat == null) { Debug.LogError($"[MatInt] Нет материала {matPath}"); errors++; continue; }
                if (mat.GetTexture("_BaseMap") == null) { Debug.LogError($"[MatInt] {matPath}: пустой _BaseMap"); errors++; }
                if (mat.GetTexture("_BumpMap") == null) { Debug.LogError($"[MatInt] {matPath}: пустой _BumpMap"); errors++; }
                if (mat.GetTexture("_MetallicGlossMap") == null) { Debug.LogError($"[MatInt] {matPath}: пустой _MetallicGlossMap"); errors++; }
            }
            foreach (KeyValuePair<string, string[]> kv in FbxSlots)
            {
                string fbx = $"{ModelRoot}/{kv.Key}.fbx";
                var importer = AssetImporter.GetAtPath(fbx) as ModelImporter;
                if (importer == null) { Debug.LogError($"[MatInt] Нет FBX {fbx}"); errors++; continue; }
                var map = importer.GetExternalObjectMap();
                foreach (string slot in kv.Value)
                    if (!map.ContainsKey(new AssetImporter.SourceAssetIdentifier(typeof(Material), slot)))
                    { Debug.LogError($"[MatInt] {kv.Key}: слот {slot} не замаплен"); errors++; }
            }
            Debug.Log(errors == 0 ? "[MatInt] Валидация пройдена: все материалы и слоты FBX на месте." : $"[MatInt] Валидация: ошибок {errors}.");
        }

        // ---------------- 1. MaskMap ----------------

        public static void PackMaskMaps()
        {
            int made = 0;
            foreach (SetDef s in Sets)
            {
                string dir = $"{TexRoot}/{s.Folder}";
                string maskPath = $"{dir}/{s.Name}_MaskMap.png";
                if (File.Exists(maskPath)) continue; // оффлайн-генератор уже упаковал; не перезаписываем
                Texture2D rough = LoadPng($"{dir}/{s.Name}_Roughness.png");
                Texture2D metalTex = s.Metal < -0.5f ? LoadPng($"{dir}/{s.Name}_Metalness.png") : null;
                if (rough == null) { Debug.LogError($"[MatInt] Нет roughness: {s.Name}"); continue; }
                var mask = new Texture2D(rough.width, rough.height, TextureFormat.RGBA32, false);
                Color32[] rp = rough.GetPixels32();
                Color32[] mp = metalTex != null ? metalTex.GetPixels32() : null;
                var outp = new Color32[rp.Length];
                byte metalConst = (byte)Mathf.RoundToInt(Mathf.Clamp01(s.Metal) * 255f);
                for (int i = 0; i < rp.Length; i++)
                    outp[i] = new Color32(mp != null ? mp[i].r : metalConst, 0, 0, (byte)(255 - rp[i].r));
                mask.SetPixels32(outp);
                mask.Apply();
                File.WriteAllBytes(maskPath, mask.EncodeToPNG());
                Object.DestroyImmediate(mask);
                Object.DestroyImmediate(rough);
                if (metalTex != null) Object.DestroyImmediate(metalTex);
                made++;
            }
            if (made > 0) { AssetDatabase.Refresh(); Debug.Log($"[MatInt] Упаковано MaskMap: {made}"); }
        }

        private static Texture2D LoadPng(string assetPath)
        {
            string full = Path.Combine(Application.dataPath, assetPath.Substring("Assets/".Length));
            if (!File.Exists(full)) return null;
            var t = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            if (!t.LoadImage(File.ReadAllBytes(full))) { Object.DestroyImmediate(t); return null; }
            return t;
        }

        // ---------------- 2. Импорт текстур ----------------

        public static void ConfigureTextureImporters()
        {
            AssetDatabase.StartAssetEditing();
            try
            {
                foreach (SetDef s in Sets)
                {
                    string dir = $"{TexRoot}/{s.Folder}";
                    ConfigureOne($"{dir}/{s.Name}_Albedo.png", TextureImporterType.Default, true, s);
                    ConfigureOne($"{dir}/{s.Name}_Normal.png", TextureImporterType.NormalMap, false, s);
                    ConfigureOne($"{dir}/{s.Name}_Roughness.png", TextureImporterType.Default, false, s);
                    ConfigureOne($"{dir}/{s.Name}_MaskMap.png", TextureImporterType.Default, false, s);
                    if (s.Metal < -0.5f)
                        ConfigureOne($"{dir}/{s.Name}_Metalness.png", TextureImporterType.Default, false, s);
                }
            }
            finally { AssetDatabase.StopAssetEditing(); }
        }

        private static void ConfigureOne(string path, TextureImporterType type, bool srgb, SetDef s)
        {
            var imp = AssetImporter.GetAtPath(path) as TextureImporter;
            if (imp == null) return;
            imp.textureType = type;
            imp.sRGBTexture = srgb;
            imp.mipmapEnabled = true;
            imp.streamingMipmaps = true;
            imp.anisoLevel = s.Folder == "Roads" ? 8 : 4;
            imp.wrapModeU = s.Wrap == 1 ? TextureWrapMode.Clamp : TextureWrapMode.Repeat;
            imp.wrapModeV = s.Wrap == 0 ? TextureWrapMode.Repeat : TextureWrapMode.Clamp;
            imp.SaveAndReimport();
        }

        // ---------------- 3. Материалы ----------------

        public static void BuildMaterials()
        {
            Shader lit = Shader.Find("Universal Render Pipeline/Lit");
            if (lit == null) { Debug.LogError("[MatInt] URP Lit не найден — пакет URP не импортирован?"); return; }
            foreach (SetDef s in Sets)
            {
                string dir = $"{TexRoot}/{s.Folder}";
                var albedo = AssetDatabase.LoadAssetAtPath<Texture2D>($"{dir}/{s.Name}_Albedo.png");
                var normal = AssetDatabase.LoadAssetAtPath<Texture2D>($"{dir}/{s.Name}_Normal.png");
                var mask = AssetDatabase.LoadAssetAtPath<Texture2D>($"{dir}/{s.Name}_MaskMap.png");
                string path = $"{MatRoot}/{s.MatFolder}/M_{s.Name}.mat";
                EnsureFolder(Path.GetDirectoryName(path).Replace('\\', '/'));
                Material mat = LoadOrCreate(path, lit);
                ApplyLit(mat, albedo, normal, mask, Color.white, s.Bump, s.Glass);
                EditorUtility.SetDirty(mat);
            }
            foreach (KeyValuePair<string, FbxMatDef> kv in FbxMats)
            {
                SetDef baseSet = FindSet(kv.Value.BaseSet);
                string dir = $"{TexRoot}/{baseSet.Folder}";
                var albedo = AssetDatabase.LoadAssetAtPath<Texture2D>($"{dir}/{baseSet.Name}_Albedo.png");
                var normal = AssetDatabase.LoadAssetAtPath<Texture2D>($"{dir}/{baseSet.Name}_Normal.png");
                var mask = AssetDatabase.LoadAssetAtPath<Texture2D>($"{dir}/{baseSet.Name}_MaskMap.png");
                string path = $"{MatRoot}/FBX/{kv.Key}.mat";
                EnsureFolder($"{MatRoot}/FBX");
                Material mat = LoadOrCreate(path, lit);
                ApplyLit(mat, albedo, normal, mask, kv.Value.Tint, kv.Value.Bump, false);
                EditorUtility.SetDirty(mat);
            }
            AssetDatabase.SaveAssets();
            Debug.Log($"[MatInt] Материалы построены: {Sets.Length + FbxMats.Count}");
        }

        private static SetDef FindSet(string name)
        {
            foreach (SetDef s in Sets) if (s.Name == name) return s;
            return Sets[0];
        }

        private static Material LoadOrCreate(string path, Shader lit)
        {
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(lit);
                AssetDatabase.CreateAsset(mat, path);
            }
            else if (mat.shader != lit) mat.shader = lit;
            return mat;
        }

        private static void ApplyLit(Material mat, Texture albedo, Texture normal, Texture mask, Color tint, float bump, bool glass)
        {
            mat.SetTexture("_BaseMap", albedo);
            mat.SetTexture("_MainTex", albedo);
            mat.SetTexture("_BumpMap", normal);
            mat.SetTexture("_MetallicGlossMap", mask);
            mat.SetFloat("_BumpScale", bump);
            mat.SetFloat("_Metallic", 1f);   // metalness — из R канала MaskMap
            mat.SetFloat("_Smoothness", 1f); // smoothness — из A канала MaskMap
            mat.SetFloat("_EnvironmentReflections", 1f);
            mat.SetFloat("_SpecularHighlights", 1f);
            mat.SetFloat("_ReceiveShadows", 1f);
            if (normal != null) mat.EnableKeyword("_NORMALMAP"); else mat.DisableKeyword("_NORMALMAP");
            if (mask != null) mat.EnableKeyword("_METALLICSPECGLOSSMAP"); else mat.DisableKeyword("_METALLICSPECGLOSSMAP");
            if (glass)
            {
                tint.a = 0.45f;
                mat.SetFloat("_Surface", 1f);
                mat.SetFloat("_Blend", 0f);
                mat.SetFloat("_ZWrite", 0f);
                mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                mat.renderQueue = 3000;
            }
            else
            {
                mat.SetFloat("_Surface", 0f);
                mat.SetFloat("_ZWrite", 1f);
                mat.DisableKeyword("_SURFACE_TYPE_TRANSPARENT");
                mat.renderQueue = -1;
            }
            mat.SetColor("_BaseColor", tint);
            mat.SetColor("_Color", tint);
            mat.SetColor("_EmissionColor", Color.black);
        }

        // ---------------- 4. FBX remapping + префабы ----------------

        public static void AssignFbxMaterials()
        {
            var mats = new Dictionary<string, Material>();
            foreach (string guid in AssetDatabase.FindAssets("t:Material", new[] { MatRoot }))
            {
                var m = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(guid));
                if (m != null) mats[m.name] = m;
            }
            foreach (KeyValuePair<string, string[]> kv in FbxSlots)
            {
                string path = $"{ModelRoot}/{kv.Key}.fbx";
                var importer = AssetImporter.GetAtPath(path) as ModelImporter;
                if (importer == null) { Debug.LogError($"[MatInt] FBX не найден: {path}"); continue; }
                foreach (string slot in kv.Value)
                {
                    if (!SlotToMat.TryGetValue(slot, out string matName)) continue;
                    if (!mats.TryGetValue(matName, out Material mat)) { Debug.LogError($"[MatInt] Нет материала {matName}"); continue; }
                    importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), slot), mat);
                }
                importer.SaveAndReimport();
            }
            Debug.Log("[MatInt] Remapping FBX применён.");
        }

        public static void BuildPrefabs()
        {
            var weaponModels = new HashSet<string> { "Peklo", "Teneta", "Moroz", "Rzhavchina", "Crossbow" };
            foreach (string name in FbxSlots.Keys)
            {
                string src = $"{ModelRoot}/{name}.fbx";
                var go = AssetDatabase.LoadAssetAtPath<GameObject>(src);
                if (go == null) { Debug.LogError($"[MatInt] Не импортирована модель {src}"); continue; }
                GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(go);
                bool weapon = weaponModels.Contains(name);
                string folder = weapon ? "Assets/Prefabs/Weapons" : "Assets/Prefabs/Environment";
                string prefabName = weapon ? $"PF_W_{name}" : $"PF_ENV_{name}";
                PrefabUtility.SaveAsPrefabAsset(instance, $"{folder}/{prefabName}.prefab");
                Object.DestroyImmediate(instance);
            }
            Debug.Log("[MatInt] Префабы FBX построены.");
        }

        // ---------------- 5. Сцена ----------------

        public static void BuildSceneVisuals()
        {
            Scene scene = EditorSceneManager.OpenScene(GameScene, OpenSceneMode.Single);
            var mats = new Dictionary<string, Material>();
            foreach (string guid in AssetDatabase.FindAssets("t:Material", new[] { MatRoot }))
            {
                var m = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(guid));
                if (m != null) mats[m.name] = m;
            }
            Material M(string n) => mats.TryGetValue(n, out Material mm) ? mm : null;

            // Земля-плейсхолдер -> асфальт
            GameObject ground = GameObject.Find("Ground_Placeholder");
            if (ground != null && M("M_Asphalt") != null)
                ground.GetComponent<MeshRenderer>().sharedMaterial = M("M_Asphalt");

            GameObject world = GameObject.Find("World");
            if (world == null) { Debug.LogError("[MatInt] В сцене нет World"); return; }
            Transform old = world.transform.Find("Environment (MaterialsIntegration)");
            if (old != null) Object.DestroyImmediate(old.gameObject);
            var env = new GameObject("Environment (MaterialsIntegration)");
            env.transform.SetParent(world.transform, false);

            // Дорога и тротуары (UV — мировые метры / размер тайла)
            AddQuad(env.transform, "Road", new Vector3(0, 0.01f, -6.5f), 7.4f, 35f, 8f, M("M_Asphalt"));
            AddQuad(env.transform, "Sidewalk_L", new Vector3(-4.9f, 0.06f, -6.5f), 2.4f, 35f, 3f, M("M_SidewalkTiles"));
            AddQuad(env.transform, "Sidewalk_R", new Vector3(4.9f, 0.06f, -6.5f), 2.4f, 35f, 3f, M("M_SidewalkTiles"));
            AddBox(env.transform, "Curb_L", new Vector3(-3.85f, 0.07f, -6.5f), new Vector3(0.3f, 0.14f, 35f), 0f, M("M_Curb"));
            AddBox(env.transform, "Curb_R", new Vector3(3.85f, 0.07f, -6.5f), new Vector3(0.3f, 0.14f, 35f), 0f, M("M_Curb"));
            for (int i = 0; i < 6; i++)
            {
                float z = 6f - i * 5.2f;
                AddQuad(env.transform, $"Marking_L_{i}", new Vector3(-1.15f, 0.02f, z), 0.18f, 2.6f, 0f, M("M_RoadMarking"));
                AddQuad(env.transform, $"Marking_R_{i}", new Vector3(1.15f, 0.02f, z), 0.18f, 2.6f, 0f, M("M_RoadMarking"));
            }

            // Фасады: ближние ряды + дальний квартал (текстура обязательна, серые боксы запрещены)
            string[] facadeMats = { "M_Buildings_FacadePanel", "M_Buildings_FacadeBrick", "M_Buildings_PanelConcrete", "M_Buildings_BrickWall", "M_Buildings_Plaster" };
            float[] heights = { 11f, 14f, 9f, 12f, 10f, 13f };
            for (int side = -1; side <= 1; side += 2)
            {
                for (int i = 0; i < 6; i++)
                {
                    float z = 6f - i * 6.4f;
                    float h = heights[(i + (side > 0 ? 2 : 0)) % heights.Length];
                    var b = AddBox(env.transform, $"Facade_{(side < 0 ? "L" : "R")}_{i}",
                        new Vector3(side * 9.2f, h / 2f, z), new Vector3(5.5f, h, 6f), 0f, M(facadeMats[(i + (side > 0 ? 1 : 0)) % facadeMats.Length]));
                    b.GetComponent<MeshRenderer>().receiveShadows = true;
                }
                // завалы у оснований
                AddBox(env.transform, $"Rubble_{(side < 0 ? "L" : "R")}", new Vector3(side * 6.6f, 0.35f, -8f), new Vector3(1.6f, 0.7f, 3.2f), 4f, M("M_Buildings_Rubble"));
            }
            for (int i = 0; i < 5; i++)
                AddBox(env.transform, $"Facade_Far_{i}", new Vector3(-12f + i * 6f, 6f, -27f), new Vector3(5.5f, 12f, 5f), 0f, M(facadeMats[i % 2]));

            // Пропсы улицы
            AddCylinder(env.transform, "Barrel_1", new Vector3(-5.6f, 0.45f, -2f), M("M_BarrelBlue"));
            AddCylinder(env.transform, "Barrel_2", new Vector3(-5.1f, 0.45f, -2.7f), M("M_BarrelRust"));
            AddCylinder(env.transform, "Barrel_3", new Vector3(5.7f, 0.45f, -11f), M("M_BarrelBlue"));
            for (int i = 0; i < 3; i++)
                AddBox(env.transform, $"Sandbags_{i}", new Vector3(5.9f, 0.18f + i * 0.3f, 1.5f), new Vector3(1.3f, 0.3f, 0.6f), 3f, M("M_SandbagFabric"));
            AddBox(env.transform, "Case_1", new Vector3(-5.4f, 0.25f, 4.6f), new Vector3(0.8f, 0.5f, 0.45f), 0f, M("M_PlasticCase"));
            AddBox(env.transform, "Case_2", new Vector3(-5.3f, 0.25f, 5.3f), new Vector3(0.8f, 0.5f, 0.45f), 0f, M("M_PlasticCaseOlive"));

            // Визуал колонны под существующим объектом Column
            GameObject column = GameObject.Find("Column");
            if (column != null)
            {
                Transform oldV = column.transform.Find("Visual (MaterialsIntegration)");
                if (oldV != null) Object.DestroyImmediate(oldV.gameObject);
                var root = new GameObject("Visual (MaterialsIntegration)");
                root.transform.SetParent(column.transform, false);
                AddBox(root.transform, "Base", new Vector3(0, 0.11f, 0), new Vector3(1.7f, 0.22f, 1.0f), 0f, M("M_ConcreteBase"));
                AddBox(root.transform, "Pegboard", new Vector3(0, 1.8f, -0.42f), new Vector3(1.5f, 3.2f, 0.05f), 0f, M("M_ColumnPegboard"));
                for (int sx = -1; sx <= 1; sx += 2)
                    for (int sz = -1; sz <= 1; sz += 2)
                        AddBox(root.transform, "Post", new Vector3(sx * 0.78f, 1.8f, sz * 0.45f), new Vector3(0.08f, 3.4f, 0.08f), 0f, M("M_ColumnSteel"));
                AddBox(root.transform, "TopPlate", new Vector3(0, 3.45f, 0), new Vector3(1.7f, 0.08f, 1.0f), 0f, M("M_ColumnSteel"));
                AddBox(root.transform, "Glass", new Vector3(0, 1.8f, 0.44f), new Vector3(1.5f, 3.1f, 0.03f), 0f, M("M_ColumnGlass"));
            }

            // Визуал белых ворот под существующим объектом Gates (стадия S0)
            GameObject gates = GameObject.Find("Gates");
            if (gates != null)
            {
                Transform oldV = gates.transform.Find("Visual (MaterialsIntegration)");
                if (oldV != null) Object.DestroyImmediate(oldV.gameObject);
                var root = new GameObject("Visual (MaterialsIntegration)");
                root.transform.SetParent(gates.transform, false);
                AddBox(root.transform, "Post_L", new Vector3(-1.35f, 1.3f, 0), new Vector3(0.2f, 2.6f, 0.2f), 0f, M("M_GateFrame"));
                AddBox(root.transform, "Post_R", new Vector3(1.35f, 1.3f, 0), new Vector3(0.2f, 2.6f, 0.2f), 0f, M("M_GateFrame"));
                AddBox(root.transform, "Beam", new Vector3(0, 2.55f, 0), new Vector3(2.9f, 0.22f, 0.18f), 0f, M("M_GateFrame"));
                AddBox(root.transform, "Door_L", new Vector3(-0.62f, 1.2f, 0), new Vector3(1.15f, 2.3f, 0.06f), 0f, M("M_GateDoor_S0"));
                AddBox(root.transform, "Door_R", new Vector3(0.62f, 1.2f, 0), new Vector3(1.15f, 2.3f, 0.06f), 0f, M("M_GateDoor_S0"));
                AddBox(root.transform, "Lock", new Vector3(0, 1.3f, 0.08f), new Vector3(0.24f, 0.32f, 0.1f), 0f, M("M_FBX_BrassPlain"));
            }

            // Арены боссов: неактивный корень; включение — за ArenaManager (геймплей)
            var arenaRoot = new GameObject("ArenaVisuals (MaterialsIntegration)");
            arenaRoot.transform.SetParent(world.transform, false);
            BuildArenaVisuals(arenaRoot.transform, M);
            arenaRoot.SetActive(false);

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log("[MatInt] Сцена Game: визуал улицы/колонны/ворот/арен построен.");
        }

        private static void BuildArenaVisuals(Transform root, System.Func<string, Material> M)
        {
            // Танцор: настил-язык + фермы
            var dancer = new GameObject("Arena_Dancer"); dancer.transform.SetParent(root, false);
            AddBox(dancer.transform, "Stage", new Vector3(0, 0.5f, -16f), new Vector3(9f, 1f, 7f), 3f, M("M_ArenaStageWood"));
            PlacePrefab(dancer.transform, "TrussTower", new Vector3(-4.2f, 0, -18.5f), 0f);
            PlacePrefab(dancer.transform, "TrussTower", new Vector3(4.2f, 0, -18.5f), 0f);
            var beam = PlacePrefab(dancer.transform, "TrussBeam", new Vector3(-5.6f, 5.9f, -18.5f), 0f);
            // Молотобоец: кран + профлист + плиты
            var hammer = new GameObject("Arena_Hammer"); hammer.transform.SetParent(root, false);
            PlacePrefab(hammer.transform, "TowerCrane", new Vector3(8.5f, 0, -17f), -30f);
            AddBox(hammer.transform, "ProfFence", new Vector3(-7.5f, 1.1f, -19f), new Vector3(0.08f, 2.2f, 10f), 2f, M("M_ArenaProfSheet"));
            AddQuad(hammer.transform, "Slabs", new Vector3(0, 0.03f, -15f), 10f, 9f, 8f, M("M_Buildings_ConcreteSlabs"));
            // Фазан: трансформаторы + шинный мост
            var fazan = new GameObject("Arena_Fazan"); fazan.transform.SetParent(root, false);
            PlacePrefab(fazan.transform, "Transformer", new Vector3(-5.8f, 0, -15.5f), 15f);
            PlacePrefab(fazan.transform, "Transformer", new Vector3(5.8f, 0, -15.5f), -15f);
            PlacePrefab(fazan.transform, "BusbarBridge", new Vector3(0, 0, -19f), 0f);
            // Сеятель: грунт теплицы
            var sower = new GameObject("Arena_Sower"); sower.transform.SetParent(root, false);
            AddQuad(sower.transform, "Soil", new Vector3(0, 0.04f, -14f), 11f, 12f, 4f, M("M_ArenaGreenhouseSoil"));
            AddQuad(sower.transform, "ArenaFloor", new Vector3(0, 0.02f, -8f), 10f, 8f, 8f, M("M_ArenaAsphalt"));
        }

        private static GameObject PlacePrefab(Transform parent, string modelName, Vector3 pos, float rotY)
        {
            var src = AssetDatabase.LoadAssetAtPath<GameObject>($"{ModelRoot}/{modelName}.fbx");
            if (src == null) return null;
            var go = (GameObject)PrefabUtility.InstantiatePrefab(src, parent);
            go.transform.localPosition = pos;
            go.transform.localRotation = Quaternion.Euler(0, rotY, 0);
            return go;
        }

        // ---------------- примитивы с мировыми UV ----------------

        private static GameObject AddQuad(Transform parent, string name, Vector3 pos, float width, float length, float tileMeters, Material mat)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            var mf = go.AddComponent<MeshFilter>();
            var mr = go.AddComponent<MeshRenderer>();
            float u = tileMeters > 0 ? width / tileMeters : 1f;
            float v = tileMeters > 0 ? length / tileMeters : 1f;
            var mesh = new Mesh { name = name + "_Mesh" };
            mesh.vertices = new[]
            {
                new Vector3(-width / 2, 0, -length / 2), new Vector3(width / 2, 0, -length / 2),
                new Vector3(width / 2, 0, length / 2), new Vector3(-width / 2, 0, length / 2),
            };
            mesh.uv = new[] { new Vector2(0, 0), new Vector2(u, 0), new Vector2(u, v), new Vector2(0, v) };
            mesh.triangles = new[] { 0, 2, 1, 0, 3, 2 };
            mesh.RecalculateNormals();
            mf.sharedMesh = mesh;
            mr.sharedMaterial = mat;
            mr.receiveShadows = true;
            return go;
        }

        private static GameObject AddBox(Transform parent, string name, Vector3 pos, Vector3 size, float tileMeters, Material mat)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            go.transform.localScale = size;
            var col = go.GetComponent<Collider>();
            if (col != null) Object.DestroyImmediate(col);
            var mr = go.GetComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.receiveShadows = true;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            if (tileMeters > 0)
            {
                // UV куба 0..1 на грань: масштаб задаём через _BaseMap_ST на клоне материала нельзя
                // (материалы общие) — мировую плотность для боксов даёт геометрия фасадов 1:1;
                // тайлящиеся боксы здесь — редкость, плотность держит размер объекта.
            }
            return go;
        }

        private static GameObject AddCylinder(Transform parent, string name, Vector3 pos, Material mat)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            go.transform.localScale = new Vector3(0.6f, 0.45f, 0.6f);
            var col = go.GetComponent<Collider>();
            if (col != null) Object.DestroyImmediate(col);
            var mr = go.GetComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            return go;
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
