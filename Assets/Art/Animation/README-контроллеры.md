# Animator-контроллеры «Последнего рубежа» — описания и правила сборки

Полная спецификация: `workspace/poslednii-rubezh/unity-animation-system.md`
(агент-аниматор Unity). Здесь — машиночитаемые описания графов контроллеров
(JSON рядом) и правила их ручной сборки в редакторе Unity.

## Файлы

| Файл | Что описывает |
|---|---|
| `AC_Zombie.controller.json` | Единый контроллер всех 12 типов зомби (+ Animator Override Controller на тип) |
| `AC_Hero.controller.json` | Контроллер героя и помощников (слои, GripClass, Reload, Rigging) |
| `AC_Boss_Template.controller.json` | Шаблон контроллера босса: слои и общие стейты |
| `AC_Bosses.controller.json` | По-боссовые стейты/клипы/события поверх шаблона (7 боссов) |
| `Events.registry.json` | Единый реестр Animation Events (имя, параметр, кто ставит/слушает) |

## Правила сборки (железные)

1. JSON — источник истины графа: стейты, параметры, переходы и события в редакторе
   обязаны совпадать с JSON посимвольно (имена стейтов и параметров). Расхождение
   графа с JSON = брак приёмки (unity-animation-system.md §12 п.1).
2. Root Motion выключен у всех Animator (`Apply Root Motion = false`), все клипы
   In-Place; движение — кодом.
3. События в клипах расставляются по `Events.registry.json`; имена атак — ключи
   из таблиц боссов/зомби спеки, не свободный текст.
4. У зомби клипа Death НЕ существует: смерть — подкос `AN_Z_DeathFlinch` (0,15 с,
   Additive) → выключение Animator → ragdoll (контракт: unity-physics-ragdoll.md §2).
5. IK — только пакет Animation Rigging, только герой/помощники, цели — на префабах
   оружия (`Grip_Main`, `Grip_Fore`, `Grip_Pump`, `Grip_Support`, `Target_Magazine`,
   `Target_ValveBelt`, `Target_Breech`).
