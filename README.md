# «Последний рубеж» — Unity-порт

Решение игрока: игра переходит с HTML/Three.js на Unity. HTML-версия
(артефакт `poslednii-rubezh`) не трогается и остаётся рабочей; этот проект —
параллельная ветка.

## Версии

- **Unity 2022.3.50f1 LTS** — стабильная LTS-линейка, проверенная на Android.
- **URP 14.0.11** (Universal Render Pipeline из manifest.json) — один
  forward-проход, дёшево для слабых телефонов; настоящие тени даёт
  directional light + shadow map без пост-обработки.
- Input System 1.7, TextMeshPro 3.0.7. Внешних ассетов и пакетов нет:
  автономность проекта сохраняется (правило №1 команды).

## Структура

```
unity/
  Packages/manifest.json
  ProjectSettings/ProjectVersion.txt
  Assets/
    Scenes/            (Boot — TODO, Game — TODO)
    Prefabs/           (зомби, снаряды, частицы — TODO, модуль Entities)
    ScriptableObjects/ (GameConfig.asset — создать из меню)
    Art/  Audio/       (TODO: модели/текстуры/звук по спекам команды)
    Scripts/
      Config/GameConfig.cs      — все константы (числа только из баланса)
      Core/
        GameManager.cs          — состояния, забег, вызов боссов, пауза, сейв
        BtsCycle.cs             — цикл БТС 50+50, один босс за цикл
        LaneSystem.cs           — 3 линии, предикат перекрытия линии телом
        RunDirector.cs          — спавн, состав этапов, Гигант, темп при боссе
        DifficultyCurve.cs      — HP +22%/мин → +12%/мин, скорость, HP боссов
        GameEnums.cs            — состояния, фазы, типы зомби и боссов
      Pooling/
        ObjectPool.cs           — пул по префабу с капом, ноль аллокаций в кадре
        PoolManager.cs          — реестр именованных пулов сцены
        IPoolable.cs
      Entities/Contracts.cs     — IDamageable, IZombieAgent, IBossAgent (интерфейсы)
      Save/
        SaveData.cs             — мета-прогресс и настройки (JSON)
        SaveSystem.cs           — persistentDataPath, атомарная запись
      UI/                       — TODO: HUD, панели 🎁/👹 (ux-spec.md)
```

## Как запустить каркас

1. Unity Hub → Open → выбрать папку `unity/`.
2. Create > LastFrontier > GameConfig → ассет в `Assets/ScriptableObjects/`.
3. Сцена Boot: пустой объект `GameManager` (+ PoolManager рядом),
   назначить конфиг. Остальные модули подключаются через интерфейсы
   `Entities/Contracts.cs` и события GameManager.

## Что уже работает в каркасе

- Цикл БТС 50+50 с одним боссом за цикл и ручным вызовом через
  `GameManager.SummonBoss` (единая точка для кнопок и панели боссов).
- Спавн зомби по составу этапов difficulty-spec, Гигант по своим правилам
  (не раньше 90 с, не при боссе), замедление толпы x0.55 при боссе.
- Кривые HP/скорости и формула HP боссов от числа помощников.
- Пулы с капами 90/130 (снаряды/частицы) и преаллокацией.
- Сейв: лучший забег, счётчики, настройки звука; автопауза при сворачивании.

## TODO следующими модулями

Entities (зомби/боссы/герой по спекам моделей и анимаций), Weapons
(21 ствол из balance-spec), Arenas, UI, Audio (WebAudio-спека → Unity Audio),
VFX. Заглушки в коде помечены `TODO`/`ЗАГЛУШКА`.
