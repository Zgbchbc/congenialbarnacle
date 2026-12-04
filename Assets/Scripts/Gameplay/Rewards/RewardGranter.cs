using System;
using LastFrontier.Entities;
using LastFrontier.Weapons;
using UnityEngine;

namespace LastFrontier.Gameplay
{
    /// <summary>
    /// Выдача наград ряда колонн v3 — только существующие пути, новых механик нет:
    ///  • Weapon → как ColumnGateLink по WeaponLaunchStarted колонны v2:
    ///    ствол взлетает в момент старта финала (событие ряда ColumnLaunchStarted),
    ///    SquadCoordinator.EquipAll + WeaponCollection.RegisterCollected по факту;
    ///  • Helpers → SquadCoordinator.AddHelpers(HelperCount) — реальное имя метода
    ///    отряда (переполнение сверх капа само уходит в лечение героя);
    ///  • BuffHeal → HeroAgent.Heal(HealAmount);
    ///  • BuffAttackSpeed → SquadCoordinator.AddAttackSpeedBonus();
    ///  • BuffDamage → SquadCoordinator.AddDamageBonus().
    /// Событие Granted(offer) — канал для UI (всплывающие подписи +100 HP / +25% …).
    /// </summary>
    public sealed class RewardGranter : MonoBehaviour
    {
        [Header("Ссылки (назначает сцена)")]
        public RewardColumnRow Row;
        public SquadCoordinator Squad;
        public WeaponCollection Collection;

        /// <summary>Награда фактически выдана (для UI-подписей эффектов).</summary>
        public event Action<RewardOffer> Granted;

        private bool _subscribed;

        private void OnEnable() { Subscribe(); }
        private void OnDisable() { Unsubscribe(); }

        private void Subscribe()
        {
            if (_subscribed || Row == null) return;
            _subscribed = true;
            Row.ColumnLaunchStarted += HandleLaunchStarted;
            Row.ColumnDestroyed += HandleColumnDestroyed;
        }

        private void Unsubscribe()
        {
            if (!_subscribed || Row == null) return;
            _subscribed = false;
            Row.ColumnLaunchStarted -= HandleLaunchStarted;
            Row.ColumnDestroyed -= HandleColumnDestroyed;
        }

        /// <summary>Оружие выдаётся в момент старта финала — ствол уже летит к герою
        /// (паттерн ColumnGateLink.HandleWeaponLaunch), а не после уборки обломков.</summary>
        private void HandleLaunchStarted(LastFrontier.Destruction.RewardColumn col)
        {
            if (col == null) return;
            RewardOffer offer = col.Offer;
            if (offer.Kind != RewardKind.Weapon || offer.Weapon == null) return;
            if (Squad != null) Squad.EquipAll(offer.Weapon);
            if (Collection != null) Collection.RegisterCollected(offer.Weapon.Id);
            Action<RewardOffer> h = Granted;
            if (h != null) h(offer);
        }

        private void HandleColumnDestroyed(LastFrontier.Destruction.RewardColumn col)
        {
            if (col == null) return;
            RewardOffer offer = col.Offer;
            switch (offer.Kind)
            {
                case RewardKind.Weapon:
                    return; // выдано на LaunchStarted выше
                case RewardKind.Helpers:
                    if (Squad != null) Squad.AddHelpers(offer.HelperCount);
                    break;
                case RewardKind.BuffHeal:
                    if (Squad != null && Squad.Hero != null) Squad.Hero.Heal(offer.HealAmount);
                    break;
                case RewardKind.BuffAttackSpeed:
                    if (Squad != null) Squad.AddAttackSpeedBonus();
                    break;
                case RewardKind.BuffDamage:
                    if (Squad != null) Squad.AddDamageBonus();
                    break;
            }
            Action<RewardOffer> h = Granted;
            if (h != null) h(offer);
        }
    }
}
