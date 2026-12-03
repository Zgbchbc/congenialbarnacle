using System;
using System.Collections.Generic;
using UnityEngine;

namespace LastFrontier.Audio
{
    /// <summary>Приоритеты отсечения голосов (sound-design-spec §7.5): P0 не отсекается никогда.</summary>
    public enum SoundPriority { P0 = 0, P1 = 1, P2 = 2, P3 = 3 }

    /// <summary>Шины микшера (unity-sound.md §2.1): маршрутизация AudioSource.outputAudioMixerGroup.</summary>
    public enum SoundBus { SfxPlayer, SfxWorld, CreatureCrowd, CreatureBoss, UI, Amb }

    /// <summary>
    /// Метаданные одного звука + выпеченный клип (клип не сериализуется:
    /// выпечка идёт при загрузке, unity-sound.md §1.2).
    /// </summary>
    [Serializable]
    public sealed class SoundDef
    {
        public string Id;
        public SoundPriority Priority = SoundPriority.P2;
        public SoundBus Bus = SoundBus.SfxWorld;
        [Range(0f, 1f)] public float BaseVol = 0.5f;
        [Range(0f, 1f)] public float SpatialBlend = 1f;
        /// <summary>Минимальный интервал повторов по ключу звука, с (троттлинги §0.4 исходной спеки).</summary>
        public float ThrottleSec;
        /// <summary>Выпечка 44100 Гц вместо 22050 (P0/P1: выстрелы игрока, взрывы, БТС).</summary>
        public bool HighRate;
        /// <summary>Голос отслеживает дистанцию в полёте (машина Гиганта, ракета, тесаки).</summary>
        public bool TrackDistance;

        [NonSerialized] public AudioClip Clip;

        /// <summary>Отображение приоритета спеки на AudioSource.priority (0 = высший).</summary>
        public int UnityPriority
        {
            get
            {
                switch (Priority)
                {
                    case SoundPriority.P0: return 0;
                    case SoundPriority.P1: return 32;
                    case SoundPriority.P2: return 128;
                    default: return 224;
                }
            }
        }
    }

    /// <summary>
    /// Каталог звуков. Ассет создаётся в редакторе (Create → LR/Audio/SoundBank) и
    /// заполняется пунктом меню либо автоматически: если ассет пуст/отсутствует,
    /// AudioDirector строит каталог из SynthRecipes в рантайме.
    /// </summary>
    [CreateAssetMenu(menuName = "LR/Audio/SoundBank", fileName = "SoundBank")]
    public sealed class SoundBank : ScriptableObject
    {
        public List<SoundDef> Defs = new List<SoundDef>();

        Dictionary<string, SoundDef> _byId;

        public SoundDef Get(string id)
        {
            if (_byId == null)
            {
                _byId = new Dictionary<string, SoundDef>(Defs.Count);
                for (int i = 0; i < Defs.Count; i++)
                    if (Defs[i] != null && !string.IsNullOrEmpty(Defs[i].Id))
                        _byId[Defs[i].Id] = Defs[i];
            }
            SoundDef def;
            return _byId.TryGetValue(id, out def) ? def : null;
        }

        /// <summary>Заполнить каталог метаданными рецептов (клипы выпечёт AudioDirector).</summary>
        public void BuildDefault()
        {
            Defs.Clear();
            _byId = null;
            var recipes = SynthRecipes.All;
            for (int i = 0; i < recipes.Count; i++)
            {
                var r = recipes[i];
                Defs.Add(new SoundDef
                {
                    Id = r.Id,
                    Priority = r.Priority,
                    Bus = r.Bus,
                    BaseVol = r.BaseVol,
                    SpatialBlend = r.SpatialBlend,
                    ThrottleSec = r.ThrottleSec,
                    HighRate = r.HighRate,
                    TrackDistance = r.TrackDistance
                });
            }
        }
    }
}
