# ASSETS.md — реестр загрузки ассетов «Последнего рубежа» (Unity)

Владелец реестра: технический художник по ассетам. Источник: `references/free-assets-catalog.md` (45 позиций, лицензии сверены охотником за ассетами 2026-12-03).
Этот файл — единственный ответ на вопросы «что качаем, откуда, на каких условиях и куда кладём».

## Правила реестра (железные)

1. **Сырьё — вне `Assets/`:** скачанные паки кладутся в `unity/RawAssets/<Пак>/` (Unity их не импортирует). В проект попадают только файлы, прошедшие конвейер `Tools/Blender/` (см. `unity-assets-pipeline.md`).
2. **Mixamo и Unity Asset Store — НЕ в открытый репозиторий:** их лицензии запрещают раздачу сырых файлов. `RawAssets/Mixamo/` и `RawAssets/AssetStore/` — в `.gitignore`; обработанные FBX внутри проекта — можно, исходники — нет.
3. **CC-BY → запись в `Assets/CREDITS.md`** в момент загрузки, а не перед релизом (автор — дословно с карточки ассета).
4. **Красные флаги каталога (§9) действуют как запрет:** NC-лицензии, «Editorial use only», пиратские раздачи платных паков, GPL/CC-BY-SA с OpenGameArt — не загружаются вообще.
5. **Имена в игре — generic:** реальные названия оружия (Colt, Beretta) в интерфейсе не используем (товарные знаки), модели при этом легальны.
6. Куда в проекте: обработанный результат — `Assets/Art/<Класс>/<Пак>/`, собранные префабы — `Assets/Prefabs/<Класс>/`, анимации — `Assets/Art/Animations/<Источник>/`.

## 1. Зомби → `Assets/Art/Characters/Zombies/`

| # | Пак (источник) | Что берём конкретно | Лицензия | Куда в проект |
|---|---|---|---|---|
| 1.1 ⭐ | Zombie Apocalypse Kit — Quaternius (сайт автора, НЕ Sketchfab) | 4 зомби, 2 собаки, персонажи-люди, машины и окружение пака; клипы зомби | CC0 | `Zombies/QuaterniusZombieKit/`, машины → `Vehicles/`, окружение → `Environment/` |
| 1.2 | Zombie — Pxltiger (Asset Store) | 1 зомби + клипы Z_Walk/Z_FallingBack для разнообразия толпы | Asset Store EULA | `Zombies/Pxltiger/` (RawAssets — только через аккаунт) |
| 1.3 | Character Pack: Zombie Sample — Supercyan (Asset Store) | 1 зомби (риг 28 костей, 4 клипа, PSD 1024) — быстрый прототип | Asset Store EULA | `Zombies/Supercyan/` |
| 1.4 | Zombie City Streets Lowpoly Pack Lite — CatBorg (Asset Store) | Зомби городских профессий — разнообразие толпы | Asset Store EULA | `Zombies/CatBorg/` |
| 1.5 | Character Zombie — Kenney | 1 зомби, 32 клипа — лёгкая фоновая толпа | CC0 | `Zombies/Kenney/` |
| 1.6 | Zombie из Ultimate Animated Character Pack — Quaternius | 1 зомби, 7 клипов, единый стиль с 1.1 | CC0 | `Zombies/QuaterniusUACP/` |
| 1.7 | LOWHO Horror Character Pack, free tier (itch.io) | Zombie (+Ghost/Vampire — в резерв особых врагов) | CC0 | `Zombies/LOWHO/` |
| 1.8 | Lowpoly Stylized Zombie — midnight-atoms (itch.io) | 1 характерный зомби — кандидат в именного особого | CC0 | `Zombies/MidnightAtoms/` |
| 1.9 | Zombie Horde and Infected — 3DAssets.dev | Особые заражённые (Screamer и др.), GLB без рига → риг нашим конвейером | CC0 | `Zombies/3DAssetsDev/` |
| 1.10 | Vuena Free CC0 Starter Pack (itch.io) | Ригнутый зомби, 10 клипов (пропсы пака — в §8) | CC0 | `Zombies/Vuena/` |
| 1.11 | Male City Zombie / Mobile Ready Zombie — OpenGameArt | Точечные силуэты; ТОЛЬКО карточки CC0/CC-BY, сверка каждой | CC0/CC-BY* | `Zombies/OGA/` (*CC-BY → CREDITS.md) |

## 2. Люди (герой, помощники) → `Assets/Art/Characters/`

| # | Пак | Что берём | Лицензия | Куда |
|---|---|---|---|---|
| 2.1 | Mixamo — персонажи (Adobe ID) | Базы героя (Егор) и помощников, профессиональные силуэты боссов-людей | Mixamo royalty-free, без редистрибуции | `Hero/Mixamo/`, `Helpers/Mixamo/` |
| 2.2 | Ultimate Animated Character Pack — Quaternius | 52 персонажа (Soldier, гражданские) — помощники, спасённые | CC0 | `Helpers/QuaterniusUACP/`, `Characters/Civilians/` |
| 2.3 | Universal Base Characters — Quaternius | Муж./жен. болванки под свои скины героя/помощников | CC0 | `Characters/BaseBodies/` |
| 2.4 | KayKit Adventurers | Персонажи на Rig_Medium + ~75 клипов — помощники/NPC | CC0 | `Helpers/KayKit/` |
| 2.5 | Blocky Characters / Mini Characters — Kenney | 1 риг + 18 скинов — фоновые люди слабых телефонов | CC0 | `Characters/KenneyBlocky/` |
| 2.6 | Animated Characters: Survivors — Kenney | Выжившие для сцен убежища | CC0 | `Characters/KenneySurvivors/` |
| 2.7 | Character Pack: Free Sample — Supercyan (Asset Store) | Герой/помощники в паре стиля с зомби 1.3 | Asset Store EULA | `Hero/Supercyan/` |

## 3. Боссы → `Assets/Art/Characters/Bosses/`

| # | Пак | Что берём | Лицензия | Куда |
|---|---|---|---|---|
| 3.1 | Fused Pair — 3DAssets.dev | Босс-мутант (2 тела, 9,8 тыс. тр.), меш без рига → свой риг | CC0 | `Bosses/FusedPair/` |
| 3.2 | Boss Encounter — 3DAssets.dev | 3 босс-формы ПО ОДНОЙ (сцена целиком 85 тыс. тр. — не брать) + свита | CC0 | `Bosses/BossEncounter/` |
| 3.3 | Screamer Infected — 3DAssets.dev | Наш Гудок: силуэт и поза крика; ходьба/атака — ригом | CC0 | `Bosses/Screamer/` (особый тип — по решению геймдизайна может уйти в Zombies/) |

## 4. Оружие → `Assets/Art/Weapons/`

| # | Пак | Что берём | Лицензия | Куда |
|---|---|---|---|---|
| 4.1 ⭐ | 50+ LowPoly Guns — Quaternius | Большинство из 21 ствола одним стилем: пистолет, револьвер, ПП, винтовка, «Гром», снайперка | CC0 | `Weapons/QuaterniusGuns/` |
| 4.2 | Low Poly PSX Weapons Pack — Jugger | Патроны, гильзы, магазины, коробки для витрины колонны и перезарядок; запасные стволы (весь пак 1 980 тр.) | CC0 | `Weapons/JuggerPSX/`, боеприпасы → `Weapons/Ammo/` |
| 4.3 | Low Poly Firearms Pack — Syntaxes of Play | Именные силуэты: Colt Python (револьверы), SVD (снайперка) | CC0 | `Weapons/Syntaxes/` |
| 4.4 | 3D Low-Poly Guns Pack 1+2 — Polyy.AI | ТОЛЬКО low-версии (6–11 тыс. тр.): «Факел» (огнемёт), «Игла» (рельсотрон), «Комета» (ракетница), миниган | CC0 (без перепродажи as-is) | `Weapons/PolyyLow/` |
| 4.5 | Blaster Kit — Kenney | Запасные силуэты энергооружия («Искра», «Полярис») | CC0 | `Weapons/KenneyBlaster/` |
| 4.6 | Fantasy Weapons Bits — KayKit | Молот Молотобойца (база), тесаки Раздельщика, дроп-реквизит | CC0 | `Weapons/KayKitMelee/`, босс-оружие → префабы боссов |
| 4.7 | PSX Weapons Arsenal, free tier — Imersa Studios | Обрез, помпа, выживальческие мелочи (13 стволов) | Своя лицензия пака: в игры можно, раздавать файлы нельзя | `Weapons/ImersaPSX/` (RawAssets — не в открытый репозиторий) |
| 4.8 | Коллекция «CC0 — 3D Weapons» — OpenGameArt | Точечные недостающие стволы; сверка карточки каждой модели | CC0* | `Weapons/OGA/` |

## 5. Анимации → `Assets/Art/Animations/`

| # | Пак | Что берём | Лицензия | Куда |
|---|---|---|---|---|
| 5.1 ⭐ | Mixamo Animation Library | Zombie Idle/Walk/Attack/Death, локомоция с оружием, стрельба, перезарядки, падения, смерть назад — вся гуманоидная анимация | Mixamo royalty-free, без редистрибуции | `Animations/Mixamo/` |
| 5.2 | Universal Animation Library 1+2 — Quaternius | 250+ клипов, риг совместим с Mixamo — CC0-запасной путь без условий Adobe | CC0 | `Animations/QuaterniusUAL/` |
| 5.3 | Клипы KayKit (Rig_Medium) | ~75 клипов внутри файлов персонажей 2.4 | CC0 | `Animations/KayKit/` |
| 5.4 | Клипы Kenney Animated Characters | Idle/Running/Jump — только фон | CC0 | `Animations/Kenney/` |

## 6. Машины → `Assets/Art/Vehicles/`

| # | Пак | Что берём | Лицензия | Куда |
|---|---|---|---|---|
| 6.1 ⭐ | Car Kit — Kenney | ~50 машин + 8 колёс + debris-обломки: ВСЕ машины улицы; седан Гиганта и его обломок — кузов и debris из одного пака | CC0 | `Vehicles/KenneyCarKit/` |
| 6.2 | Машины Zombie Apocalypse Kit — Quaternius | Битые машины в стиле персонажей пака | CC0 | `Vehicles/QuaterniusZombieKit/` |

## 7. Город и разрушения → `Assets/Art/Environment/`

| # | Пак | Что берём | Лицензия | Куда |
|---|---|---|---|---|
| 7.1 ⭐ | Zombie Quarantine Streets — 3DAssets.dev | 52 модели: проломы, витрины, КПП, бетонные блоки, баррикады, битые машины — улица и рубеж «под ключ»; КПП — база наших ворот | CC0 | `Environment/QuarantineStreets/` |
| 7.2 | City Kit (Roads) — Kenney | Дороги, перекрёстки, знаки, светофоры, фонари | CC0 | `Environment/KenneyRoads/` |
| 7.3 | City Kit (Commercial) — Kenney | Фасады дальней стороны улицы (фон за спавном) | CC0 | `Environment/KenneyCommercial/` |
| 7.4 | City Kit (Industrial) — Kenney | Индустриальный фон; базы арен «подстанция» и «мясокомбинат» | CC0 | `Environment/KenneyIndustrial/` |
| 7.5 | City Kit (Suburban) — Kenney | Жилая застройка по краям поля | CC0 | `Environment/KenneySuburban/` |
| 7.6 | Graveyard Kit — Kenney | Атмосферные вставки; резерв отдельной арены/ивента | CC0 | `Environment/KenneyGraveyard/` |

## 8. Мебель и пропсы → `Assets/Art/Environment/Props/`

| # | Пак | Что берём | Лицензия | Куда |
|---|---|---|---|---|
| 8.1 | Furniture Kit — Kenney | 140 моделей: интерьеры арен (приёмный покой Главврача) | CC0 | `Props/KenneyFurniture/` |
| 8.2 | Nature Kit — Kenney | ~330 моделей: зелень арены Сеятеля, уличное озеленение | CC0 | `Props/KenneyNature/` |
| 8.3 | Survival Kit — Kenney | Ящики, бочки, палатки, инструменты — пропсы рубежа и колонны | CC0 | `Props/KenneySurvival/` |
| 8.4 | Vuena Free CC0 Starter Pack | PBR-пропсы крупным планом (магазин, заправка, фабрика) | CC0 | `Props/Vuena/` |

## Стартовый стек первой загрузки (приоритет конвейера)

Ядро вертикального среза грузится первым: 1.1 (зомби Quaternius), 2.1/5.1 (Mixamo герой+анимации), 4.1+4.2 (оружие+боеприпасы), 6.1 (машины Kenney), 7.1+7.2 (улица). Остальное — по мере этапов U2+ из `unity-production-plan.md`.

## CREDITS.md

Файл `Assets/CREDITS.md` создаётся при первой CC-BY загрузке (позиции со «*»). Сейчас обязательных CC-BY в стартовом стеке нет; Imersa (4.7) и Mixamo/Asset Store атрибуции не требуют, но перечислены здесь как условные источники.
