using UnityEngine;
using LastFrontier.Combat;

namespace LastFrontier.Audio
{
    /// <summary>
    /// Приёмник Animation Events на модели бойца (unity-sound.md §5.2, канал 1).
    /// На клипах перезарядки в точках фаз стоит событие AudioPhase с float-параметром —
    /// долей длительности (0 / 0.45 / 0.8 …); компонент маппит (ствол, доля) → клип
    /// через AudioDirector.PlayReloadPhase, где живёт дедупликация 50 мс со вторым
    /// каналом (события WeaponInstance/Shooter у помощников и как страховка у героя).
    /// Вешается на тот же объект, что и Animator модели; Shooter ищется вверх по иерархии.
    /// </summary>
    public sealed class FighterAudio : MonoBehaviour
    {
        Shooter _shooter;

        void Awake()
        {
            _shooter = GetComponentInParent<Shooter>();
        }

        /// <summary>Animation Event: параметр — доля длительности перезарядки (0..1).</summary>
        public void AudioPhase(float phaseFrac)
        {
            if (AudioDirector.I == null) return;
            if (_shooter == null) _shooter = GetComponentInParent<Shooter>();
            if (_shooter == null || _shooter.Weapon == null) return;
            AudioDirector.I.PlayReloadPhase(_shooter.Weapon.Id, phaseFrac,
                                             _shooter.IsHero, transform.position);
        }

        /// <summary>Animation Event на клипах ходьбы зомби: шаг с суммарным троттлингом 90 мс.</summary>
        public void AudioStep()
        {
            if (AudioDirector.I == null) return;
            var target = GetComponentInParent<IZombieTarget>();
            if (target != null) AudioDirector.I.PlayStep(target);
        }

        /// <summary>Animation Event в начале телеграфа босса: звук телеграфа P0 без задержки кадров.</summary>
        public void AudioTelegraph(string soundId)
        {
            if (AudioDirector.I == null || string.IsNullOrEmpty(soundId)) return;
            AudioDirector.I.Play(soundId, transform.position, SoundPriority.P0, 1f);
        }
    }
}
