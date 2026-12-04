// «Последний рубеж» — пресеты света локаций (улица + 7 арен боссов).
//
// Единый источник чисел: env-lighting-2-arenas.md §0.3 (художник по свету №2),
// закон — unity-art-direction.md §2.2. Значения во всех пресетах — ТОЛЬКО fog,
// цвет/интенсивность солнца и ambient-градиент (Sky/Equator/Ground). Поворот
// солнца, небо, туман 34/95, пост-обработка и тени на аренах не меняются
// (архитектура §0.1: один мир — один день; акценты — только emissive/частицы,
// новых Light-объектов пресеты не создают и не требуют).
//
// Как это работает в рантайме: ArenaManager уже умеет lerp-палитру между
// ArenaGroup (PaletteBlendSeconds, прерывание перенацеливает переход).
// Каталог — каноническое хранилище чисел: ArenaLightingSetup (Editor)
// раздаёт значения из каталога по группам сцены и чинит дрейф; группы —
// рабочее зеркало каталога в сцене. City = улица (база, КР6 — мера яркости).

using System;
using UnityEngine;

namespace LastFrontier.Environment
{
    [Serializable]
    public class ArenaLightingPreset
    {
        [Tooltip("Ключ пресета: City или имя BossId (Dancer, Hammer, Sower, Kombat, Razdelshchik, Fazan, Glavvrach).")]
        public string Id;
        public string DisplayName;

        [Header("Туман (near/far — канон 34/95 на всех локациях, КР4)")]
        public Color FogColor;
        public float FogNear = 34f;
        public float FogFar = 95f;

        [Header("Солнце (поворот НЕ задаётся пресетом — он заморожен каноном)")]
        public Color SunColor;
        public float SunIntensity;

        [Header("Ambient-градиент (Trilight)")]
        public Color AmbientSky;
        public Color AmbientEquator;
        public Color AmbientGround;
        public float AmbientIntensity = 1.0f;

        /// <summary>Записать пресет в поля палитры группы арены/улицы.</summary>
        public void ApplyToGroup(LastFrontier.Bosses.ArenaGroup group)
        {
            if (group == null) return;
            group.FogColor = FogColor;
            group.FogNear = FogNear;
            group.FogFar = FogFar;
            group.HemisphereSky = AmbientSky;
            group.HemisphereEquator = AmbientEquator;
            group.HemisphereGround = AmbientGround;
            group.HemisphereIntensity = AmbientIntensity;
            group.SunColor = SunColor;
            group.SunIntensity = SunIntensity;
        }

        /// <summary>Совпадает ли группа с пресетом (для verify-прогона фиксера).</summary>
        public bool MatchesGroup(LastFrontier.Bosses.ArenaGroup group)
        {
            if (group == null) return false;
            const float e = 0.004f;
            return Near(group.FogColor, FogColor, e)
                && Mathf.Abs(group.FogNear - FogNear) < 0.01f
                && Mathf.Abs(group.FogFar - FogFar) < 0.01f
                && Near(group.HemisphereSky, AmbientSky, e)
                && Near(group.HemisphereEquator, AmbientEquator, e)
                && Near(group.HemisphereGround, AmbientGround, e)
                && Mathf.Abs(group.HemisphereIntensity - AmbientIntensity) < 0.01f
                && Near(group.SunColor, SunColor, e)
                && Mathf.Abs(group.SunIntensity - SunIntensity) < 0.01f;
        }

        private static bool Near(Color a, Color b, float e)
        {
            return Mathf.Abs(a.r - b.r) < e && Mathf.Abs(a.g - b.g) < e
                && Mathf.Abs(a.b - b.b) < e && Mathf.Abs(a.a - b.a) < e;
        }
    }

    [CreateAssetMenu(fileName = "ArenaLightingCatalog", menuName = "Last Frontier/Arena Lighting Catalog")]
    public class ArenaLightingCatalog : ScriptableObject
    {
        public ArenaLightingPreset[] Presets;

        public ArenaLightingPreset Find(string id)
        {
            if (Presets == null || string.IsNullOrEmpty(id)) return null;
            foreach (var p in Presets)
                if (p != null && p.Id == id) return p;
            return null;
        }

        public ArenaLightingPreset City => Find("City");
    }
}
