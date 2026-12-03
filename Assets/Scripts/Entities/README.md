# Модуль Entities — живые сущности поля

Закрывает блокер **A-3** аудита `unity-device-qa.md` (и Entities-часть B-1):
раньше существовали только интерфейсы `Contracts.cs`, а GameManager и
RunDirector упирались в TODO-фабрики — спавна зомби/героя физически не было.

## Файлы

| Файл | Что |
|---|---|
| `ZombieAgent.cs` | Зомби всех типов Core.ZombieKind: движение по линии, погоня к герою, атаки у рубежа, HP/скорость от RunDirector+ZDEF, статусы, смерть назад + лёжка 1.0 с |
| `HeroAgent.cs` | Герой: HP, следование за линией прицела (AimController), WeaponController канонического стека Weapons |
| `HelperAgent.cs` | Помощник-клон: свой WeaponController/WeaponInstance, гибель клоном-щитом |
| `SquadCoordinator.cs` | Отряд: IHeroParty (клон-щит), бонусы темпа/урона с капами, EquipAll, строй помощников, счётчик помощников → GameManager.SetHelperCount |
| `HeroParty.cs` | Интерфейс IHeroParty — отряд глазами зомби |
| `EntitySpawner.cs` | Фабрики из пулов: пулы зомби по типам + помощников, SetZombieFactory в GameManager, герой на сцене, возврат трупов в пулы |
| `Contracts.cs` | Канонические контракты (владелец — интегратор; здесь не менялись, кроме снятия пометок «не написан») |

## Как ZombieAgent стыкуется с тремя контрактами

Одна сущность реализует:
- `Entities.IZombieAgent` — ядро: `Activate(kind, lane, hp, speed)` /
  `Deactivate()`, `ApplyDamage(float, DamageInfo)`;
- `Combat.IZombieTarget` — бой: `ApplyDamage(float, DamageKind)` (канонический
  Entities.DamageKind), `ApplyKnockback`, предикат inLane через `Lane`
  (в погоне — ближайшая линия к телу каждый кадр, фикс «толстяка»);
- `Weapons.IWeaponTarget` — каноническое оружие: `ReceiveHit(HitContext)`
  (урон, ДоТ, замедление, заморозка, сеть, стяжка, отброс, сбой шага),
  регистрация в `TargetRegistry` при активации, снятие при смерти.

Числа: HP/скорость спавна считает RunDirector (кривая DifficultyCurve ×
множители директора); ZDEF типа (удар, момент strike, цикл атаки, радиус
тела, множитель скорости ходьбы) — `Combat.ZombieStats`. Внимание: множитель
HP типа повторно НЕ применяется (директор уже применил свой: Толстяк ×2,
Гигант ×30 — совпадает с ZDEF).

Статусы: `StatusEffects` (Combat) владелец — сам агент (Awake);
HitContext-таймеры (slow/freeze/immobilize/stagger/ДоТ с произвольным DPS)
живут в агенте и складываются с множителем StatusEffects.

Особые типы: Прыгун (присед 0.4 уязвим → прыжок 0.55 `IsAirborne` → шаг),
Сонник (рывок ≥2.4 м/с на 0.9 с у рубежа), Метатель (стоп на дистанции 9,
цикл броска 1.05, release 0.53), Гудок (бафф соседей ×1.5/4 с в R4, срабатывает
на 0.35 с крика; кулдаун 6 с — ASSUMPTION), Гигант — числа ZDEF без броска
машины (см. «Открытые стыки»).

Безрукие при спавне: 20%/10%, HP ×0.5, урон ×0.7/×0.4, у Ползуна
«без двух»→«без одной», у Метателя при «без двух» урон ×0.7 (фикс специалиста).

Смерть: `IsAlive=false` сразу (труп не цель, из TargetRegistry снят),
событие `Died`, `DeathFallProgress` для анимационного слоя (падение ~0.35 с),
ровно через 1.0 с — `Deactivate()` → событие `Despawned` → EntitySpawner
возвращает объект в пул и зовёт `RunDirector.NotifyZombieDied`.

## Сцена Boot — что назначить

1. `EntitySpawner`: префабы зомби (ZombieAgent + StatusEffects + Collider —
   снаряды Weapons ищут IWeaponTarget рейкастами через GetComponentInParent),
   героя (HeroAgent + WeaponController + Muzzle/префабы снарядов у
   WeaponController), помощника (HelperAgent + WeaponController),
   PoolManager, SquadCoordinator, AimController.
2. `SquadCoordinator` — без ручных ссылок: Hero/Pools ставит EntitySpawner.
3. GameManager — как раньше (конфиг, PoolManager).

Порядок старта: GameManager.Awake (директор с временной фабрикой) →
EntitySpawner.Start: пулы, герой, `SetZombieFactory`, подписки на
OnRunStarted/OnRunEnded, смерть героя → EndRun.

## Открытые стыки (честно)

- **Гигант**: RunDirector спавнит Гиганта фабрикой Entities — это
  ZombieAgent с числами Гиганта, БЕЗ броска машины. Полная механика
  (машина, телеграф, обломок) — `Bosses.GiantZombie`/`GiantDirector` со своим
  контрактом IZombieUnit/IBossWorld. Интегратору выбрать один путь: либо
  адаптер IZombieUnit→IZombieAgent в спавнере, либо GiantDirector как
  единственный спавнер Гиганта (тогда RunDirector.TickGiant отключить,
  чтобы не было дублей).
- **ZombieChaseController/Squad (Combat)** — параллельная реализация погони
  и отряда из стека Combat (аудит A-2). Entities её НЕ использует: погоня и
  клон-щит реализованы внутри ZombieAgent/SquadCoordinator на каноническом
  стеке Weapons. Интегратор может удалить Combat.Squad/Shooter-путь или
  оставить как резерв — дублирования поведения в сцене быть не должно.
- **Колонна/ворота**: урон по ним — модуль интерактива; HeroAgent при прицеле
  по краям продолжает огонь визуально (WeaponController.AutoFire), события
  выстрелов — CombatEvents/OnShotFired на стороне Weapons.
- Компиляция в Unity не проверялась (редактора в среде нет): баланс скобок
  по всем файлам = 0, сигнатуры сверены с актуальными Contracts.cs (после
  сведения A-1 интегратором: канонические DamageKind и Core.ZombieKind).
