# Модуль Audio — «Последний рубеж» (Unity)

Реализация архитектуры `unity-sound.md` (звуковой инженер) по тембрам
`sound-design-spec.md`. Весь звук процедурный, внешних файлов нет.

## Файлы

| Файл | Что внутри |
|---|---|
| `Synth.cs` | Чистые PCM-рендереры примитивов §0.3 без UnityEngine: `Tone` (ADSR + эксп. глисс + вибрато/AM), `Noise` (white/pink/brown-сырьё + биквад RBJ со свипом), `Fm`, `Pluck`, `Voice` (saw + форманта + AM-хрип), `Clicks`, `SoftClip` |
| `SynthRecipes.cs` | **165 рецептов** каталога: выстрелы 21 ствола, попадания, взрывы, фазы перезарядок, голоса/шаги зомби и Гиганта, боссы и БТС, UI, разрушения, фоновые сегменты арен |
| `SoundBank.cs` | `SoundDef` (приоритет P0–P3, шина, vol, spatialBlend, троттлинг, HighRate) + ScriptableObject-каталог; пустой/отсутствующий ассет строится из рецептов в рантайме |
| `VoiceManager.cs` | Пул 28 AudioSource, логический кап **24 голоса** (вместе с выделенными источниками директора), отсечение «старейший P3 → тишайший P2», троттлинги, дистанция: `vol *= clamp(1.15 − dist/30, 0.15, 1)`, lowpass 18 кГц → 2.5 кГц, custom rolloff, pitch 0.92–1.08, капы категорий (выстрелы помощников ≤ 4) |
| `StreamSynth.cs` | Потоковые генераторы способа B: `IglaGenerator` (несущая/индекс растут с зарядом), `FakelGenerator`, `RustGenerator`, `ArcGenerator` + `StreamChannels` (AudioClip stream=true, attack/release, фейд, якоря, автостоп по таймауту освежения) |
| `MixerController.cs` | Снапшоты микшера по именам, переходы `TransitionTo`, экспонированные параметры, программные рампы mute (0.03 с) и смерти (duckAll 0.4 с + duckAmb 1.5 с) |
| `AudioDirector.cs` | Синглтон: выпечка клипов корутиной при загрузке (`BakeProgress` для экрана загрузки), подписки на Combat/Bosses/UI/Core, расписание фаз перезарядок + дедупликация 50 мс, планировщики стонов (0.7 с) и фона, сердцебиение при HP<30%, настройки в SaveSystem |
| `FighterAudio.cs` | Приёмник Animation Events на моделях: `AudioPhase(float доля)`, `AudioStep()`, `AudioTelegraph(string soundId)` |

## Событийные связи (ничего настраивать в коде не надо)

- `CombatEvents.ShotFired` → выстрел по `WeaponDef.Id`; непрерывные стволы
  (7 «Факел», 16 «Игла», 17 «Ржавчина») запускают/освежают поток на стрелка,
  заряд «Иглы» берётся из `Shooter.LaserChargeMultiplier`. Слои: помпа «Грома»
  +0.18 с, свист болта, полёт ракеты, свист мины, рывок «Якоря».
- `CombatEvents.ReloadStarted` → фазы из таблицы `ReloadPhases` (доли ×
  длительность / темп стрелка); «Гром» — по патрону + финальная помпа.
  Второй канал — `FighterAudio.AudioPhase` на клипах героя/боссов.
- `CombatEvents.Hit` → hit_flesh/hit_boss/hit_crit (троттлинг 60 мс по цели),
  смерть → zombie_death / giant_death.
- `CombatEvents.HeroDamaged/HelperDied/HeroDied` → hero_hurt (P0), clone_death,
  смерть: рампы микшера + defeat_sting.
- `BossEvents` → гонги, персональные появления боссов, снапшоты арен,
  weak_glass_break/weak_metal_break, Гигант (moan/car_flight/giant_land P0).
- `GameUiEvents.BtsChanged/HealthChanged` → сигнал БТС, снапшоты фаз,
  сердцебиение. `GameManager` → пауза (снапшот Paused + пауза потоков),
  старт/конец забега.
- Модуль Enemies/Spawner должен выставить `AudioDirector.ZombieProvider`
  (реестр живых зомби) — без него нет планировщика стонов и гула толпы.
- Модуль Destruction зовёт публичные методы директора: `PlayColumnHit`,
  `PlayLockHit`, `PlayColumnCollapse`, `PlayGateFall`, `PlayGateRise`
  (у Destruction события инстансные, статической шины нет).
- Взрывы `boom_rocket/boom_mortar/boom_peklo/boom_canister` лежат в каталоге;
  их играет тот, кто знает точку взрыва: `AudioDirector.I.Play("boom_rocket", pos)`.

## Что осталось для сцены

1. **AudioMixer-ассет** (вручную в редакторе): группы `Master → SFX (SFX_Player,
   SFX_World), Creature (Creature_Crowd, Creature_Boss), UI, Amb`; на Master —
   Compressor (threshold −18, ratio 6, attack 0.003, release 0.24);
   экспонированные параметры: `volMaster, volSFX, volCreature, volUI, volAmb,
   duckAmb, duckAll, lpCreature`.
2. **13 снапшотов** с именами дословно: `Base_City, Base_BTS_Approach,
   Base_BTS_Window, Arena_Dancer, Arena_Hammer, Arena_Sower, Arena_Kombat,
   Arena_Razdelshchik, Arena_Fazan, Arena_Glavvrach, Boss_Low, Paused, Death`.
3. **Объект AudioDirector** в сцене загрузки/ядра: назначить AudioMixer, группы
   микшера по полям шин (SfxPlayer/SfxWorld/CreatureCrowd/CreatureBoss/UI/Amb).
   SoundBank-ассет необязателен (каталог построится из кода), но если создаётся —
   меню `Create → LR/Audio/SoundBank`, оставить пустым.
4. **AudioListener на камере** (один на сцену). `AudioSettings`: Max Real
   Voices = 24, Max Virtual Voices = 64, DSP Buffer = Best latency (256).
5. **FighterAudio** на префабы героя и боссов (тот же объект, что Animator) +
   Animation Events на клипах: перезарядки — `AudioPhase` с долей фазы,
   ходьба зомби — `AudioStep`, телеграфы боссов — `AudioTelegraph` с id звука.
6. Опционально: AudioReverbZone в аренах больницы и депо (первый кандидат на
   отключение по лестнице деградации §6.3 спеки).
