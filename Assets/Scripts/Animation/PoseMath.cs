using UnityEngine;

namespace LastFrontier.Animation
{
    /// <summary>
    /// Общие математические помощники процедурной анимации (animation-spec.md §0).
    /// Жёсткие правила производительности спеки: в кадре только sin/cos, умножения
    /// и сложения; никаких pow/sqrt/аллокаций в Update-циклах драйверов.
    /// </summary>
    public static class PoseMath
    {
        /// <summary>Экспоненциальное запаздывание канала: голова/предплечья/вторичные массы.
        /// tau — постоянная времени в секундах (голова 0.10–0.18, предплечье ~0.08, машина Гиганта 0.15).</summary>
        public static float Damp(float current, float target, float tau, float dt)
        {
            if (tau <= 0.0001f) return target;
            float k = 1f - Mathf.Exp(-dt / tau);
            return current + (target - current) * k;
        }

        /// <summary>Smoothstep 0..1 без Mathf.SmoothStep (тот же результат, дешевле и явнее).</summary>
        public static float Smooth01(float x)
        {
            x = Mathf.Clamp01(x);
            return x * x * (3f - 2f * x);
        }

        /// <summary>Кривая флинча спеки §10: быстрый подъём, затухающий спад.
        /// f(t) = sin(pi*u) * (1-u), u = t/T в 0..1.</summary>
        public static float FlinchCurve(float u)
        {
            if (u <= 0f || u >= 1f) return 0f;
            return Mathf.Sin(Mathf.PI * u) * (1f - u);
        }

        /// <summary>Фазовая деформация цикла для «веса» (settle Толстяка/Гиганта):
        /// ph' = ph + k*sin(2ph) — падение быстрее, подъём дольше, без pow (§13.2 базовой спеки).</summary>
        public static float SettleWarp(float ph, float k)
        {
            return ph + k * Mathf.Sin(2f * ph);
        }

        /// <summary>Детерминированный хэш 0..1 из seed (индивидуальность особи без Random в кадре).</summary>
        public static float Hash01(int seed)
        {
            unchecked
            {
                uint h = (uint)seed * 2654435761u;
                h ^= h >> 15;
                h *= 2246822519u;
                h ^= h >> 13;
                return (h & 0xFFFFFF) / 16777216f;
            }
        }
    }
}
