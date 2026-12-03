using UnityEngine;

namespace LastFrontier.Destruction
{
    /// <summary>Класс массы фрагмента — определяет отскок (models-props-rebuild §6.0 п.3).</summary>
    public enum FragmentMassClass
    {
        Heavy,  // балка, стойки, пегборд: отскок 0,05–0,12 — «села и замерла»
        Medium, // створки, полки, кейсы: 0,15–0,25, один видимый подскок
        Light   // ширды, половинки замка: 0,30–0,40 с быстрым затуханием
    }

    /// <summary>
    /// Общая физика разрушения (models-props-rebuild §6.0): подламывание в точках крепления,
    /// гравитация g = 14 ед/с², отскок по массе, пыль из точек ударов, земля твёрдая.
    /// Значения — константы спеки, не «на глаз».
    /// </summary>
    public static class DestructionPhysics
    {
        public const float Gravity = 14f;               // игровое g: падение с 2,5 м читается за ~0,6 с
        public const int MaxActiveFragments = 24;       // кап активных фрагментов (спека §6.0)
        public const float RestVelocityThreshold = 0.35f; // ниже — фрагмент переходит в покой

        public static float Restitution(FragmentMassClass mass)
        {
            switch (mass)
            {
                case FragmentMassClass.Heavy:  return 0.08f; // диапазон спеки 0,05–0,12
                case FragmentMassClass.Medium: return 0.20f; // 0,15–0,25
                case FragmentMassClass.Light:  return 0.35f; // 0,30–0,40
                default: return 0.15f;
            }
        }

        /// <summary>Второй отскок лёгких — ≤40% первого; у остальных затухание ещё быстрее.</summary>
        public static float SecondBounceFactor(FragmentMassClass mass)
        {
            return mass == FragmentMassClass.Light ? 0.4f : 0.25f;
        }

        /// <summary>Число частиц пыли при ударе о землю: лёгкие 3–4, тяжёлые 6–10 (спека §6.0 п.4).</summary>
        public static int DustCount(FragmentMassClass mass)
        {
            switch (mass)
            {
                case FragmentMassClass.Heavy:  return 9;
                case FragmentMassClass.Medium: return 6;
                case FragmentMassClass.Light:  return 3;
                default: return 4;
            }
        }
    }
}
