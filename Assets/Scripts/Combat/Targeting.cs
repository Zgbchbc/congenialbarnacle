using System.Collections.Generic;
using UnityEngine;

namespace LastFrontier.Combat
{
    /// <summary>
    /// Цель прицела одного пальца: линия зомби или активная колонна наград (справа).
    /// v3: бывшие Column (стенд слева) и Gates (ворота справа) слиты в одно
    /// значение Column — активная колонна ряда наград; зона наград не
    /// отключается никогда (при 21/21 очередь просто перестаёт выдавать оружие).
    /// </summary>
    public enum AimKind { Lane, Column }

    public struct AimTarget
    {
        public AimKind Kind;
        public int Lane; // валиден при Kind == Lane
        public static AimTarget ForLane(int lane) => new AimTarget { Kind = AimKind.Lane, Lane = lane };
        public static AimTarget Column => new AimTarget { Kind = AimKind.Column, Lane = -1 };
    }

    /// <summary>
    /// Выбор целей и предикат попадания по линиям.
    ///
    /// ФИКС ТОЛСТЯКА (inLane): раньше зомби в погоне менял логическую линию
    /// только на середине пути между линиями, а его широкое тело уже
    /// перекрывало линию огня — и оставалось неуязвимым. Теперь зомби в
    /// погоне — валидная цель ЛЮБОЙ линии, чью ось его тело физически
    /// перекрывает: |x − LanesX[lane]| ≤ bodyRadius + 0.35. Обратная сторона
    /// предиката: зомби соседней линии, чьё тело ось НЕ перекрывает, урона
    /// не получает (для непогонных — строго z.Lane == lane).
    /// </summary>
    public static class Targeting
    {
        public static bool InLane(IZombieTarget z, int lane)
        {
            if (z == null || !z.IsAlive) return false;
            if (z.Lane == lane) return true;
            if (!z.IsChasing) return false;
            float dx = Mathf.Abs(z.Position.x - CombatConfig.LanesX[lane]);
            return dx <= z.BodyRadius + CombatConfig.LaneCoverTolerance;
        }

        /// <summary>Ближайшая к x линия (для пересчёта логической линии зомби в погоне каждый кадр).</summary>
        public static int NearestLane(float x)
        {
            int best = 0; float bestD = float.MaxValue;
            for (int i = 0; i < CombatConfig.LaneCount; i++)
            {
                float d = Mathf.Abs(x - CombatConfig.LanesX[i]);
                if (d < bestD) { bestD = d; best = i; }
            }
            return best;
        }

        /// <summary>
        /// Передний (ближайший к герою, max z) живой зомби, поражаемый с линии lane.
        /// Основная цель обычного выстрела. Без аллокаций: линейный проход по реестру.
        /// </summary>
        public static IZombieTarget FrontInLane(IReadOnlyList<IZombieTarget> alive, int lane)
        {
            IZombieTarget best = null;
            for (int i = 0; i < alive.Count; i++)
            {
                var z = alive[i];
                if (!InLane(z, lane)) continue;
                if (best == null || z.Position.z > best.Position.z) best = z;
            }
            return best;
        }

        /// <summary>Все поражаемые с линии зомби — для пробивающих стволов, взрывов и сети. Пишет в caller-буфер (ноль аллокаций в кадре).</summary>
        public static int CollectInLane(IReadOnlyList<IZombieTarget> alive, int lane, List<IZombieTarget> buffer)
        {
            buffer.Clear();
            for (int i = 0; i < alive.Count; i++)
                if (InLane(alive[i], lane)) buffer.Add(alive[i]);
            return buffer.Count;
        }

        /// <summary>Все живые зомби в радиусе от точки (взрывы, сеть Ø3.6, облако «Пекла»). Пишет в caller-буфер.</summary>
        public static int CollectInRadius(IReadOnlyList<IZombieTarget> alive, Vector3 center, float radius, List<IZombieTarget> buffer)
        {
            buffer.Clear();
            float r2 = radius * radius;
            for (int i = 0; i < alive.Count; i++)
            {
                var z = alive[i];
                if (z == null || !z.IsAlive) continue;
                Vector3 d = z.Position - center; d.y = 0f;
                if (d.sqrMagnitude <= r2) buffer.Add(z);
            }
            return buffer.Count;
        }

        /// <summary>
        /// Самая плотная группа зомби на поле — цель «Ступы» (бьёт вне линии прицела).
        /// Возвращает центр группы (позицию зомби с максимальным числом соседей в радиусе)
        /// и её размер. Радиус группы — ASSUMPTION 2.2 юн. (радиус полного урона «Кометы» из balance-spec).
        /// </summary>
        public static IZombieTarget DensestGroupCenter(IReadOnlyList<IZombieTarget> alive, float radius, out int groupSize)
        {
            groupSize = 0;
            IZombieTarget best = null;
            float r2 = radius * radius;
            for (int i = 0; i < alive.Count; i++)
            {
                var a = alive[i];
                if (a == null || !a.IsAlive) continue;
                int n = 0;
                for (int j = 0; j < alive.Count; j++)
                {
                    var b = alive[j];
                    if (b == null || !b.IsAlive) continue;
                    Vector3 d = b.Position - a.Position; d.y = 0f;
                    if (d.sqrMagnitude <= r2) n++;
                }
                if (n > groupSize) { groupSize = n; best = a; }
            }
            return best;
        }
    }
}
