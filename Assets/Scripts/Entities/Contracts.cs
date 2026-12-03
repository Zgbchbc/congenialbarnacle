using UnityEngine;

namespace LastFrontier.Entities
{
    // =====================================================================
    // КАНОНИЧЕСКИЕ КОНТРАКТЫ ПРОЕКТА — ЕДИНЫЙ ВЛАДЕЛЕЦ: ИНТЕГРАТОР.
    // Сведены интегратором по итогам аудита unity-device-qa.md (блокер A-1):
    // дубли IDamageable / DamageKind в Bosses и Combat УДАЛЕНЫ, все модули
    // ссылаются только на типы этого файла и на Core/GameEnums.cs.
    // Менять сигнатуры здесь вправе только интегратор; остальные отделы
    // присылают запрос, а не плодят свои копии.
    // =====================================================================

    /// <summary>
    /// Виды урона — объединение наборов модулей Bosses и Combat (аудит A-1).
    /// Порядок членов менять нельзя: значения могут попадать в логи/отладку.
    /// </summary>
    public enum DamageKind
    {
        Bullet,        // обычные пули/гвозди
        Pellet,        // дробины «Грома» и подствольника «Ключа»
        Bolt,          // болт арбалета
        Piercing,      // пробивающие попадания (рельса, болт по линии)
        Explosion,     // взрывы («Комета», «Прыгун», «Ступа», канистры)
        Fire,          // огонь и горение («Факел», канистра Комбата)
        Poison,        // плоский яд («Ржавчина», споры Сеятеля)
        Electric,      // «Искра», дуги Фазана
        Cryo,          // «Мороз»
        Disc,          // диск «Циркулярки»
        Laser,         // луч «Иглы»
        Harpoon,       // «Якорь» (урон + отброс/таран)
        Melee,         // удары в упор
        Crushing,      // тяжёлые удары по площади (молот, машина Гиганта, туши)
        BossWeakPoint  // попадание по слабому месту босса (маркер для множителей)
    }

    /// <summary>Контекст попадания: вид урона, источник, линия, крит.</summary>
    public struct DamageInfo
    {
        public DamageKind Kind;
        public GameObject Source; // источник урона (стрелок/босс/снаряд); может быть null
        public int Lane;
        public bool IsCrit;
        public float SourceX; // мировая X источника — для отброса/погони

        public DamageInfo(DamageKind kind, GameObject source, int lane, bool isCrit, float sourceX)
        {
            Kind = kind;
            Source = source;
            Lane = lane;
            IsCrit = isCrit;
            SourceX = sourceX;
        }

        /// <summary>Совместимость с первоначальной сигнатурой ядра (без Kind/Source).</summary>
        public DamageInfo(int lane, bool isCrit, float sourceX)
            : this(DamageKind.Bullet, null, lane, isCrit, sourceX)
        {
        }
    }

    /// <summary>
    /// Контракт получателя урона — КАНОНИЧЕСКИЙ (объединяет бывшие варианты
    /// Entities и Bosses, аудит A-1). Реализации: модуль Entities (зомби,
    /// герой, ворота, колонна — ещё не написан), BossBase/WeakPoint и
    /// интерактив арен в модуле Bosses.
    ///
    /// Два пути нанесения урона — один контракт:
    ///   ApplyDamage(amount, DamageInfo) — основной, возвращает поглощённый урон;
    ///   TakeDamage(amount, kind, source) — короткий путь для внутриигровых
    ///   источников (боссы, зоны, обломки); реализации обязаны вести обе
    ///   формы к одному внутреннему применению урона.
    /// </summary>
    public interface IDamageable
    {
        bool IsAlive { get; }
        float CurrentHp { get; }
        float MaxHp { get; }
        /// <summary>Точка прицеливания/попадания для оружия и камеры.</summary>
        Transform AimPoint { get; }

        /// <summary>Нанести урон; возвращает фактически поглощённый урон.</summary>
        float ApplyDamage(float amount, DamageInfo info);

        /// <summary>Короткая форма: вид урона и источник объектом.</summary>
        void TakeDamage(float amount, DamageKind kind, GameObject source);
    }

    /// <summary>
    /// Контракт агента зомби для RunDirector и системы боя.
    /// Реализация — ZombieAgent (модуль Entities) по animation-spec-agent.md
    /// и zombie-specialist-report-1.md.
    /// </summary>
    public interface IZombieAgent : IDamageable
    {
        Core.ZombieKind Kind { get; }
        int Lane { get; }
        float WorldX { get; }
        float BodyRadius { get; }

        /// <summary>Инициализация при взятии из пула.</summary>
        void Activate(Core.ZombieKind kind, int lane, float hp, float speed);

        /// <summary>Скрыть и вернуть в пул.</summary>
        void Deactivate();
    }

    /// <summary>
    /// Контракт босса для GameManager/BtsCycle.
    /// ЗАГЛУШКА ИНТЕРФЕЙСА: реализация — по new-bosses-spec.md, отдельный модуль.
    /// Примечание интегратора: BossBase (модуль Bosses) контракту соответствует
    /// по составу, но IBossAgent пока не объявляет — подключение к GameManager
    /// делает сценостроитель/Entities-программист при сборке сцены.
    /// </summary>
    public interface IBossAgent : IDamageable
    {
        Core.BossKind Kind { get; }
        void Activate(float hp);
        void Deactivate();
    }
}
