# AGENT_LOG - PussyIsland AutoMerge

## Версия 1.5.0

### Что сделано
- Удалён весь debug-код: `nextDebugLogTime`, `lastDebugSignature`, `LogDebugThrottled` и все сообщения `[AutoMerge][DBG]`.
- Убраны горячие клавиши F5/F6/F7. Режимы переключаются только тумблерами в оверлее.
- Добавлен оверлей по **F8** (`OnGUI` + `GUILayout.BeginArea`):
  - `Auto-Merge: ON/OFF`
  - `Auto-Collect: ON/OFF`
  - `Auto-Bubble: ON/OFF`
  - `Quest protection: ON/OFF`
  - перетаскивание за заголовок, подсказка про резерв кристаллов;
  - при взаимодействии с оверлеем `nextActionTime` сдвигается, чтобы клики по GUI не мешали игре.
- Тумблер `Quest protection` полностью отключает ограничения по заданиям: `GetQuestNeed` возвращает 0, `IsQuestProtected` возвращает false, сканирование заданий не выполняется.
- Версия в `MelonInfo` поднята до **1.5.0**.
- В `AutoMerge.csproj` добавлены ссылки `Il2CppSystem.Core.dll` и `UnityEngine.IMGUIModule.dll`.
- Создан `README.md` под версию 1.5.0.
- Release-сборка скопирована в `Releases/AutoMerge.dll`.

### Найденный API (используется в коде)
- Пузырь: `Item.Wrapper == ItemWrapperType.Bubble`; цена: `Item.UnlockBubblePrice` (`ItemPrice{ Type: ResourceType, Amount: int }`); покупка: `BoardManager.TryUnlockWrapper(GridItemView): bool`.
- Баланс: `BoardManager.player` -> `Player.GetResourceCount(ResourceType.Crystal)`; `ResourceType.Crystal = 2`.
- Задания: `QuestsService.quests` (`HashSet<Quest>`, обход через `GetEnumerator`), `Quest.RequirementData` (`RequirementData.Id`, `TargetCount`, `IsCompleted`); флаг `GridItemView.canBeUsedByQuests`.
- Слияние: `BoardManager.mergeableItems`, `BoardManager.slots`, `BoardManager.HandleMove(GridItemView, Slot)`.

### Причина пропуска слияний
- Предмет с `Wrapper == Bubble` не сливается до разблокировки пузыря; старый код не различал такие предметы.
- `mergeableItems` может быть устаревшим/пустым; добавлен резервный проход по `BoardManager.slots`.

### Сборка и Git
- `dotnet build ModSource/AutoMerge.csproj -c Release`: успешно, 0 ошибок, 0 предупреждений.
- Репозиторий инициализирован, remote `origin` = `https://github.com/double-coyc/PussyIsland-AutoMerge`.
- Ветка `master` отправлена на GitHub (push успешен).

## Хотфикс 1.5.0 — падение OnGUI

### Симптом
`System.NotSupportedException: Method unstripping failed at AutoMergePlugin.AutoMergeMod.OnGUI()` — кадр падал при открытии оверлея.

### Причина
`OnGUI` использовал `GUILayout.BeginArea/Button/Label/Height`, `GUI.skin.box` и `Event.current`. В IL2CPP-сборке игры эти члены не находятся при unstripping.

### Исправление
- `OnGUI` переведён на прямые вызовы `GUI.Box`, `GUI.Label`, `GUI.Button` с явными `Rect`.
- Убраны `GUILayout*`, `GUI.skin.box`, `Event.current`, `EventType`.
- Мышь и кнопки читаются через `UnityEngine.InputSystem.Mouse.current` (`position`, `leftButton.wasPressedThisFrame/isPressed/wasReleasedThisFrame`).
- `overlayRect` = `(16, 16, 300, 225)` — все кнопки и подсказки внутри окна.
- Перетаскивание за заголовок (22 px) сохранено; при взаимодействии с оверлеем `nextActionTime` сдвигается на 0.5 с.
- Весь `OnGUI` обёрнут в `try/catch`; `LogGuiErrorThrottled` пишет `MelonLogger.Warning` не чаще одного раза в 5 секунд (`nextGuiErrorLogTime`).
- `AutoMerge.csproj`: `GameDir` теперь берёт существующую установку (`D:\Programs\steam\...` при наличии MelonLoader), иначе стандартный путь Steam; переопределяется через `-p:GameDir=...`.

### Репозиторий
- Рабочая ветка — `main` (плоская структура: `AutoMergeMod.cs`, `AutoMerge.csproj`, `README.md`, `LICENSE`).
- Коммит `20afd66` отправлен в `main`.
- Готовый DLL в git не хранится: обновлён ассет `AutoMerge.dll` в GitHub Release `v1.5.0`, тег `v1.5.0` переставлен на `20afd66`.
- SHA-256 нового DLL: `60C4D76F0E7E3325FDA4E7183A8211444FF50EA17A52896A3B55579ED826DE2D`.

## Хотфикс: оверлей двигал игру

### Симптом
При перетаскивании окна за заголовок вместе с ним двигалась доска/камера.

### Причина
`OnGUI` только читает мышь, а игра опрашивает Input System в своём `Update` независимо от IMGUI. Нажатие и drag «проваливались» в игру.

### Исправление
- Добавлен `UpdateGameInputGuard()`, вызывается каждый кадр из `OnUpdate`.
- `IsPointerOverOverlay()` считает позицию курсора в GUI-координатах (`Screen.height - mouse.y`) и проверяет `overlayRect.Contains`.
- Пока курсор внутри окна: `CameraMoveStandalone.isMouseDrag = false` + `enabled = false`, `BoardDragManager.isDrag = false` + `enabled = false`.
- Когда курсор выходит (или окно скрыто по F8): флаги сбрасываются и оба компонента включаются обратно, чтобы не было рывка камеры.
- Всё обёрнуто в `try/catch` с предупреждением в лог `[AutoMerge] Input guard error: ...`.
- Проверено через Mono.Cecil: в `UpdateGameInputGuard` и `OnUpdate` нет вызовов-заглушек (`STUBS=0`).

### Репозиторий (обновление)
- Коммит `227ab16` в `main`; тег `v1.5.0` переставлен на него.
- Ассет `AutoMerge.dll` в Release `v1.5.0` заменён; SHA-256: `02B4DC7F1ACBAF3F9E6278ED0B12DEE28674152F908E6D2AEABBA1C603EE226E`.
- GitHub сообщил, что репозиторий переименован: `double-coyc/PussyIsland-AutoMerge` → `double-coyc/PussyIsland-MOD-MelonLoader` (origin обновлён).

## Версия 1.6.0 — быстрый сбор наград

### Что добавлено
- Тумблер **Auto-Claim** в оверлее (пятая кнопка), по умолчанию включён.
- `TryAutoClaim()` вызывается каждый кадр из `OnGUI` (не чаще раза в 0.3 с, `nextClaimScanTime`).
- Скан: `UnityEngine.Object.FindObjectsOfType<Button>()`, для каждой активной и `interactable` кнопки читается подпись через `GetComponentsInChildren<TMP_Text>(true)`, при отсутствии — через `UnityEngine.UI.Text`.
- `IsRewardClaimLabel()` распознаёт «Забрать», «Забрать все», «Получить», «Получить все», а также `Claim`, `Collect`, `Take`; приоритет: «все» → обычные → «Получить все» → «Получить».
- Клик — `button.onClick.Invoke()`, кулдаун 0.8 с на `GetInstanceID()`; словарь кулдаунов чистится при превышении 300 записей.
- `SpeedUpRewardReveal()` выставляет `delayBetweenRewards = 0` всем активным `RewardSlotsAnimator`, чтобы предметы из сундука вылетали без паузы между слотами.
- Высота оверлея увеличена до 240 px, добавлена строка версии 1.6.0 в заголовок.
- В `AutoMerge.csproj` добавлены ссылки `UnityEngine.UI.dll` и `Unity.TextMeshPro.dll`.

### Проверки
- Release-сборка: 0 ошибок, 0 предупреждений.
- Mono.Cecil по графу вызовов новых методов: `TryAutoClaim` 22 вызова, `SpeedUpRewardReveal` 6, `GetButtonLabel` 13, `OnGUI` 52, `OnUpdate` 18 — заглушек 0.

### Репозиторий (1.6.0)
- Коммит `c22ac7c` в `main`, тег `v1.6.0` указывает на него.
- Создан GitHub Release `v1.6.0` (id `476856603`) с ассетом `AutoMerge.dll` (17 408 байт).
- SHA-256 опубликованного DLL: `2EF52CA86C8280DE4BA9415126109141DFBA78EACFF118EB635C4E3AB8925D33` (скачано и сверено).
- README обновлён: пять тумблеров, раздел про быстрый сбор наград, версия 1.6.0.

## Версия 1.6.1 — мгновенное раскрытие наград

### Что добавлено
- `TrySpeedUpRewardReveal()` вызывается каждый кадр из `OnUpdate` с троттлингом 0.1 с.
- Пока `ChestAnimator.chestAnimCS` не завершён (анимация открытия сундука реально ждёт), `BoostTimeScale()` поднимает `Time.timeScale` до `8` (`InstantRevealTimeScale`).
- Ограничители: не более `2` с реального времени (`InstantRevealMaxSeconds`), не трогаем паузу (`timeScale <= 0.01`), исходное значение сохраняется в `originalTimeScale`.
- После срабатывания лимита ставится `revealBoostLocked`: буст не включается повторно, пока анимация не закончится (`animating == false`), чтобы игра не залипла на ускоренной скорости.
- `RestoreTimeScale()` возвращает `Time.timeScale` при завершении анимации, выключении тумблера `Instant reveal`, выгрузке мода (`OnDeinitializeMelon`).
- Для `RewardSlotsAnimator`: `delayBetweenRewards = 0`.
- Для `RewardSlot`: `flyDuration` снижается до `0.05` с (`FastFlyDuration`) — вместо `0`, чтобы не словить деление на длительность в твине.
- Скан кнопок наград ускорен: `nextClaimScanTime = +0.2f`, кулдаун кнопки `0.5f`.
- Шестой тумблер `Instant reveal` в оверлее, высота окна 265 px, заголовок 1.6.1.

### Проверки
- Release-сборка: 0 ошибок, 0 предупреждений.
- Mono.Cecil: `TrySpeedUpRewardReveal` 25 вызовов, `BoostTimeScale` 5, `RestoreTimeScale` 1, `TryAutoClaim` 21, `OnGUI` 56, `OnUpdate` 19 — заглушек 0. Среди вызовов: `Task::get_IsCompleted`, `TaskCompletionSource`1<bool>::get_Task`, `RewardSlot::get/set_flyDuration`, `RewardSlotsAnimator::get/set_delayBetweenRewards` — все живые.

### Репозиторий (1.6.1)
- Коммиты `77a38e1` (instant reveal) и `553ed81` (блокировка повторного буста) в `main`; тег `v1.6.1` указывает на `553ed81`.
- GitHub Release `v1.6.1` (id `476867577`), ассет `AutoMerge.dll` (18 432 байта).
- SHA-256 опубликованного DLL: `7B181DB4DD88D55A0A653971E76D4C674F92E807891ACC9F5610B5649245E6B7` (сверено по `digest` API и скачиванием).
- README обновлён: шесть тумблеров, раздел «Мгновенное раскрытие (Instant reveal)».

## Версия 1.7.0 — автоскип диалогов

### Что добавлено
- Тумблер **Auto-skip dialogs** (седьмая кнопка оверлея), по умолчанию включён; высота окна 295 px.
- `TryAutoSkipDialogs()` вызывается из `OnUpdate` с шагом 0.2 с (`nextDialogScanTime`).
- История: `SkipStoryChat()` находит активный `ChatPanel`, ставит `ChatPanel.printAnimDelaySec = 0` (статическое свойство интеропа), затем `TryClickAnswer()` перебирает `chat.answerPanels`, находит первую видимую и `interactable` панель и вызывает `AnswerPanel.OnClicked()`. Между нажатиями пауза 0.4 с (`nextAnswerClickTime`), чтобы не проскочить два узла сюжета.
- Если панели ответов не показаны, а `ChatPanel.printPreview` активен — вызывается `ChatPanel.PreviewOrSkipProcess()` (аналог тапа по чату).
- Диалоговые попапы: `SkipDialogPopups()` берёт `DialogPopup` и `DialogPopup2`, ставит `msgAnimDelaySec` / `msgDelaySec` в `0`, затем `TryPressButton(popup.skipAllBtn)`, при отсутствии — `nextBtn`. Кнопка нажимается только если объект активен и `interactable`.
- `isSkipClicked` не блокирует `nextBtn`, чтобы диалог не завис после «Пропустить всё».
- Диалоги только с кнопкой закрытия не трогаются.

### Проверки
- Release-сборка: 0 ошибок, 0 предупреждений.
- Mono.Cecil: `TryAutoSkipDialogs` 5 вызовов, `SkipStoryChat` 10, `TryClickAnswer` 12, `SkipDialogPopups` 22, `OnGUI` 59, `OnUpdate` 20 — заглушек 0.
- Особенности API: `ChatPanel.printAnimDelaySec`, `DialogPopup.msgAnimDelaySec`, `DialogPopup2.msgDelaySec` — статические свойства в интеропе, обращение через имя типа (CS0176, если через экземпляр). `DialogPopup2.nextBtnStub` — массив `TextMeshProUGUI`, не кнопок, поэтому не используется.

### Репозиторий (1.7.0)
- Коммит `7ba378c` в `main`, тег `v1.7.0`.
- GitHub Release `v1.7.0` (id `479451884`), ассет `AutoMerge.dll` (20 480 байт), digest `sha256:ad1a39a4aa012ca492a598bdab8bc849d63c1de7b2a2ae242c42c81c4a3c2ef8`.
- README обновлён: семь тумблеров, раздел «Автоскип диалогов».

## Версия 1.7.1 — хотфикс автоскипа

### Симптом
Игра падала с системной ошибкой `Exception Processing Message 0xc0000005 - Unexpected parameters`. В журнале Windows (Application, 12.12.2026 15:26:24) — событие `.NET Runtime` id 1023: процесс `PussyIsland.exe` завершён из-за внутренней ошибки рантайма, exit code `c0000005`. Падение случилось в конце прохождения здания: в `Player.log` последние строки — `[Completion] rewards shown` → `[Completion] stageCompletion shown` → `[Completion] show buildingPanelBig`.

### Причина
В 1.7.0 `SkipDialogPopups()` раз в 0.2 с повторно вызывала `TryPressButton(popup.skipAllBtn)` и `nextBtn` у активных `DialogPopup` / `DialogPopup2`. При завершении уровня попап уже закрывался, а мод продолжал долбить его кнопки — это ломало асинхронный сценарий показа наград/завершения (`ShowAndClose`, `openCloseCS`), что и привело к падению.

> **Уточнение от 12.12.2026:** эта гипотеза оказалась неверной. Реальная причина — запись статических полей игры через Il2CppInterop; подробности в разделе «Версия 1.7.2». Изменения 1.7.1 (однократное нажатие, ожидание `openCloseCS`) оставлены, потому что они полезны сами по себе.

### Исправление
- «Пропустить всё» теперь нажимается **один раз на активацию попапа**; после нажатия мод не трогает диалог (`dialogSkipPressed` / `dialog2SkipPressed`).
- Перед первым нажатием ожидается завершение анимации открытия: `openCloseCS.Task.IsCompleted` (через `IsDialogStageReady`). Если флаг так и не завершился, через 1.5 с срабатывает защитный таймаут, чтобы диалог не завис.
- `nextBtn` (если «Пропустить всё» нет) нажимается не чаще раза в 0.5 с (`nextDialogNextTime`).
- Пока активен буст `Time.timeScale` от Instant reveal, диалоговые попапы не трогаются.
- Статические задержки (`ChatPanel.printAnimDelaySec`, `DialogPopup.msgAnimDelaySec`, `DialogPopup2.msgDelaySec`) запоминаются при включении и восстанавливаются при выключении тумблера и в `OnDeinitializeMelon`.
- История (`ChatPanel`) осталась без изменений: `AnswerPanel.OnClicked()` раз в 0.4 с + `PreviewOrSkipProcess()`.

### Проверки
- Release-сборка: 0 ошибок, 0 предупреждений.
- Mono.Cecil: `TryAutoSkipDialogs` 7 вызовов, `ApplyFastDialogDelays` 9, `RestoreDialogDelays` 4, `SkipStoryChat` 8, `TryClickAnswer` 12, `SkipDialogPopups` 8, `HandleDialogPopup` 12, `HandleDialogPopup2` 12, `IsDialogStageReady` 2, `OnGUI` 59, `OnUpdate` 20 — заглушек 0.
- Падение вживую не воспроизводилось: для окончательной проверки нужен игровой прогон с завершением здания.

### Репозиторий (1.7.1)
- Версия в `MelonInfo` и заголовке оверлея — `1.7.1`.
- Коммит `01b8e77` в `main`, тег `v1.7.1`.
- GitHub Release `v1.7.1` (id `479465441`), ассет `AutoMerge.dll` (21 504 байта), digest `sha256:77c7cf2bfe42cced1789b3247e580ca860bb9163980fbfdedd0d67e10692a99f` (скачан и сверен).
- README (локальный и плоский) обновлён; DLL установлен в `Mods`.

## Версия 1.7.2 — реальная причина крэша

### Симптом
После обновления игры Steam (12.12.2026, 15:20–15:22, build 27321008, 88 файлов) игра падала уже при загрузке: `Exception Processing Message 0xc0000005 - Unexpected parameters`. В журнале Windows — `.NET Runtime` id 1023, exit code `c0000005`, CoreCLR 6.0.36, одинаковый IP. Сессия 1.7.1 умирала через ~7 с после старта, `Player.log` обрывался на инициализации Balancy, процесс оставался висеть с 0% CPU.

### Диагностика
- Зависший процесс (`PussyIsland.exe`, PID 13068) снят полным дампом через `MiniDumpWriteDump` (1,03 ГБ) — дамп писать только на `D:`.
- `dotnet-dump analyze` → `clrthreads` / `clrstack -a`: главный поток находился в `AutoMergeMod.ApplyFastDialogDelays()` → `ChatPanel.set_printAnimDelaySec(0)` → `Il2CppInterop.Runtime.IL2CPP.il2cpp_field_static_set_value()`, на потоке `System.ExecutionEngineException` (HRESULT `0x80131506`).
- Итог: запись статических полей `ChatPanel.printAnimDelaySec`, `DialogPopup.msgAnimDelaySec`, `DialogPopup2.msgDelaySec` через Il2CppInterop после обновления игры валит рантайм. Это же объясняет крэш 1.7.0 при завершении здания (первое обращение к этим полям) — гипотеза про «повторные клики» была неверной.

### Исправление
- Удалены `ApplyFastDialogDelays()`, `RestoreDialogDelays()`, поля `dialogDelaysCaptured` / `originalChatPrintDelay` / `originalDialogMsgDelay` / `originalDialog2MsgDelay` и все обращения к статическим полям задержек.
- Автоскип сохранён: ответы в истории (`AnswerPanel.OnClicked()`), `PreviewOrSkipProcess()` при видимом «Далее >>», однократное нажатие «Пропустить всё» в попапах с ожиданием `openCloseCS`, «Далее» не чаще 0.5 с.
- Плата за стабильность: текст печатается с обычной скоростью, но реплики листаются автоматически.

### Проверки
- Release-сборка: 0 ошибок, 0 предупреждений; в DLL нет строк `DelaySec` (Cecil `strings`), то есть статические поля больше не используются.
- Mono.Cecil: `TryAutoSkipDialogs` 5 вызовов, `SkipStoryChat` 8, `TryClickAnswer` 12, `SkipDialogPopups` 8, `HandleDialogPopup` 12, `HandleDialogPopup2` 12, `IsDialogStageReady` 2, `TryPressButton` 5, `OnGUI` 59, `OnUpdate` 20 — заглушек 0.
- Живой запуск: игра загрузилась, оверлей `1.7.2`, сюжетный диалог идёт, событий 1023 нет, выход штатный (`Preferences Saved!`).
- Отдельно: сборочный инструмент `ceciltest` один раз уронил сам себя (неверные аргументы) и оставил дамп на `C:`; дамп удалён, каталог `%TEMP%\opencode` пуст.

### Репозиторий (1.7.2)
- Версия в `MelonInfo` и заголовке оверлея — `1.7.2`.
- Коммит `685b649` в `main`, тег `v1.7.2`.
- GitHub Release `v1.7.2` (id `479481714`), ассет `AutoMerge.dll` (20 992 байта), digest `sha256:02d7e96da7aa239015ccc051ba84f57cbbde1263f15162f2a5cb32b3b920dc3f` (скачан и сверен).
- README (локальный и плоский) обновлён: убрано обещание мгновенной печати, добавлен раздел про причину `0xc0000005`.
- DLL установлен в `Mods`, локальный `Releases/AutoMerge.dll` совпадает с релизом.

## Версия 1.7.3 — автоскип попапов и правильные ответы

### Симптом
- Диалоги зданий («Бухта русалки», «Фургон», «Амели», «Блейз») показывали сообщение и «Далее >>», но мод их не пролистывал.
- На экране «Свидания» мод выбирал первый вариант ответа, из-за чего свидание сразу заканчивалось («Она больше не хочет общаться»).

### Диагностика
- MelonLoader-лог в файле во время работы пуст (пишется только при выходе), поэтому консоль запущенного процесса читалась через `AttachConsole` + `ReadConsoleOutputCharacterW` и выгружалась в `_work/tmp/console_dump.txt`.
- По зависшему диалогу лог показал: `dialog2 id=60320 skip=off+ next=off+ isSkip=False canAdv=True open=pending`. То есть `canAdvance` уже `true` (игра ждёт тап), но компонент `nextBtn` выключен (`isActiveAndEnabled == false`), а активная надпись «Далее >>» не имеет Button-родителя — нажатие `nextBtn.onClick` уходило в пустоту.
- В `DialogPopup2` видимая «Далее >>» обрабатывается методом `OnNextBtn()`, а не компонентом `nextBtn`; в `DialogPopup` — `PreviewOrSkipProcess()`.

### Исправление
- `HandleDialogPopup2`: после «Пропустить всё» (если кнопка доступна и не сработала за 1.5 с) вызывается `popup.OnNextBtn()` каждые 0.4 с; резерв — `nextBtn`, `bg`, клик по активной надписи «Далее», завершение `currentPreviewCs`.
- `HandleDialogPopup`: аналогично вызывается `popup.PreviewOrSkipProcess()` с теми же резервами.
- `TryClickAnswer`: читается `ChatPanel.answerBlock.WrongVariant`, вариант с этим `inx` пропускается — выбирается первый **не ошибочный** ответ (свидания и сюжет).
- `SkipStoryChat` обходит **все** активные `ChatPanel` (в игре их несколько), а не первый найденный; добавлен резервный клик по активной надписи «Далее».
- Периодическая диагностика (`dialog2 id=...`, `chat: count=...`) выключена константой `VerboseDiagnostics = false`; в релизе остаются только логи действий (`answer: inx=... wrong=...`, `pressed 'Далее >>'`, `pressed skip-all`).

### Проверки
- Release-сборка: 0 ошибок, 0 предупреждений; Cecil — заглушек 0, строк `DelaySec` в DLL нет.
- Живой запуск: диалог «Фургон»/«Блейз» после `OnNextBtn()` пошёл сам (в логе `canAdv=True` → следующее сообщение `canAdv=False` → диалог закрылся), жалоб на крэши нет.
- Пользователь подтвердил: «работает».

### Репозиторий (1.7.3)
- Версия в `MelonInfo` и заголовке оверлея — `1.7.3`.
- Коммит `c829a4b` в `main`, тег `v1.7.3`.
- GitHub Release `v1.7.3` (id `479502119`), ассет `AutoMerge.dll` (26 624 байта), digest `sha256:7fcaf66bfb2d998fc4edc5f04ed1a9770aea000ca615bfa1d71cd6d58fcdb1f1` (скачан и сверен).
- README (локальный и плоский) обновлён: `OnNextBtn` для попапов, неверные ответы пропускаются.
- Локальный `Releases/AutoMerge.dll` совпадает с релизом; в `Mods` установлена сборка с включённой диагностикой (`D250AC5A…`) — после выхода из игры заменится релизной.

## Версия 1.7.4 — ответы только по сообщению и при запасе ответов

### Симптом
- На «Свиданиях» при нулевом запасе ответов (конверт «0», таймер восстановления) мод продолжал жать варианты ответа, из-за чего снова и снова открывался попап «Пополнить запас ответов» (+10 за 40 кристаллов). Пользователь: «если не хватает ответов то скрипт повторяет попытку, сделай чтобы работал только если есть сообщения».

### Причина
- `TryClickAnswer` нажимал любой активный и `interactable` вариант ответа без проверки состояния чата. После ответа кнопки вариантов ещё какое-то время остаются на экране, поэтому мод успевал нажать следующий вариант до прихода новой реплики персонажа и тратил запас ответов; при нуле клик открывал попап пополнения.
- `ChatPanel` хранит `chatHasMessage`, `lastMessageWasChar`, `answerBlock`, `resetPanel`; у `Player` есть `ChatEnergyRestoreHandler.Energy` — текущий запас ответов.

### Исправление
- `IsWaitingForAnswer`: ответ нажимается только если `chatHasMessage == true`, `lastMessageWasChar == true` (последняя реплика от персонажа), `shownStory` не завершён, `resetPanel` не активен (экран «Попробуй ещё раз») и `answerBlock != null` (игра ждёт выбор варианта). Пока реплика персонажа печатается или чат закрыт, мод варианты не трогает.
- `HasAnswerEnergy`: при `ChatEnergyRestoreHandler.Energy <= 0` ответы не нажимаются; в лог один раз пишется `answers: 0 left, waiting for restore`, после восстановления — `answers: restored, resuming`. Попап пополнения больше не провоцируется.
- Диагностика `chat:` дополнена полями `has=`, `lastChar=`, `block=`, `energy=` (выводится только при `VerboseDiagnostics`).

### Проверки
- Release-сборка: 0 ошибок; Cecil — заглушек 0, строк `DelaySec` в DLL нет.

### Репозиторий (1.7.4)
- Версия в `MelonInfo` и заголовке оверлея — `1.7.4`.
- В GitHub не публиковалась: изменения вошли в релиз 1.7.5.

## Версия 1.7.5 — автооткрытие ящиков и все тумблеры по умолчанию

### Симптом
- На доске лежат открываемые ящики (`chest-energy-*`, `chest-res-small/big/mega-0`), но мод их не трогал. Пользователь: «сделай чтобы сундуки сам открывал».
- После первой реализации выяснилось: «выбирает но надо нажимать дважды по ящику чтобы из него выпадало что-то», затем «довольно медленно нажимает» и «по ящикам и подобным можно быстро нажимать».

### Причина
- Ящик — это `Item` с `MergeItemType.Chest` (enum: `Base=1`, `Booster=3`, `Generator=4`, `Chest=5`, `Resource=7`), а не генератор и не «обёртка» (`ItemWrapperType` бывает только `None/Sand/Bubble/GrayLock`). Обычные слияния и сбор такие предметы пропускали.
- Игровой `BoardManager.HandleClick(view)` по ящику только выделяет его; второй клик запускает открытие. Одиночный клик раз в 1.2 с выглядел как «мод ничего не делает».

### Реализация
- `TryOpenOneChest`: перебирает `BoardManager.slots`, берёт `GridItemView` с `Item.ItemType == MergeItemType.Chest`, пропускает обёрнутые/заблокированные (`IsWrappedBoxOrWeb`), предметы в драге, релизе и активном твине.
- Мод «залипает» на выбранном ящике (`chestTargetView`): первый тап — `start`, дальше `repeat` каждые ~0.1 с, пока не кончатся заряды или пока ящик не пропадёт/перестанет быть ящиком. Лимиты: 60 нажатий, 25 секунд, затем кулдаун 4 с и переход к другому ящику.
- Открытие идёт через тот же `BoardManager.HandleClick(view)`, что и клик игрока: игра сама выбирает награду, спавнит её рядом и расходует заряд. Кристаллы не тратятся.
- В `OnUpdate` ящики получили отдельный быстрый ритм: после успешного тапа следующая попытка через 0.12 с, остальные действия — через 0.45 с. Пока идёт автооткрытие, merge/collect в этом кадре не выполняются.
- Добавлен тумблер **Auto-Open chests** (`autoOpenChestsEnabled`, по умолчанию `true`), окно оверлея увеличено по высоте. Все тумблеры по умолчанию включены: `Auto-Merge`, `Auto-Collect`, `Auto-Open chests`, `Auto-Bubble`, `Auto-Claim`, `Instant reveal`, `Auto-skip dialogs`, `Quest protection`.

### Проверки
- Release-сборка: 0 ошибок; Cecil — заглушек 0. Логи в игре: `chest tap (start): chest-energy-0 taps=1`, далее `repeat taps=2…12`, после чего ящик исчезает.
- Пользователь подтвердил: «работает», затем «отлично работает» (быстрый ритм).

### Репозиторий (1.7.5)
- Версия в `MelonInfo` и заголовке оверлея — `1.7.5`; `VerboseDiagnostics = false`.
- README (локальный и плоский) обновлён: ящики, быстрый ритм, восемь тумблеров по умолчанию.
- Коммит `7abb632` в `main`, тег `v1.7.5`.
- GitHub Release `v1.7.5` (id `479528275`), ассет `AutoMerge.dll` (30 208 байт), digest `sha256:cdb3a3362d5af3c85fd1ce857fb3709e4d67e85c68418112934e4736843bf634` (скачан и сверен).
- Сборка для релиза сделана из клона `_work/repo/piam-repo`, локальный `Releases/AutoMerge.dll` совпадает с ассетом.

## Версия 1.7.6 — ящики не открываются при переполненной доске

### Симптом
- Когда все клетки доски заняты, мод продолжал нажимать ящики: игра показывала «Поле переполнено!», предметы не появлялись, а заряды/время тратились. Пользователь: «если поле заполнено то надо скрещивать а не открывать ящики».

### Причина
- `TryOpenOneChest` не проверял наличие свободного места. Открытие ящика при полной доске ничего не даёт, а приоритет ящиков в `OnUpdate` (быстрый ритм 0.12 с) не давал моду дойти до слияний, которые освободили бы клетки.

### Исправление
- `HasFreeBoardSlot`: перебирает незакрытые слоты (`!Slot.isClosed`) и ищет пустой `ItemView` (или `Item == null`).
- `TryOpenOneChest` при отсутствии свободной клетки сразу выходит (сбрасывает текущую цель без кулдауна), поэтому в этом же кадре `OnUpdate` переходит к `Auto-Bubble` → `Auto-Merge` → `Auto-Collect`.
- Слияние/сбор освобождают клетку, и на следующем шаге ящики снова открываются. Заблокированные слоты (`isClosed`) за свободные не считаются.

### Проверки
- Release-сборка: 0 ошибок; Cecil — заглушек 0.
- Пользователь подтвердил: «всё отлично».

### Репозиторий (1.7.6)
- Версия в `MelonInfo` и заголовке оверлея — `1.7.6`; `VerboseDiagnostics = false`.
- README (локальный и плоский) обновлён: ящики ждут свободной клетки.
- Коммит `bb18f35` в `main`, тег `v1.7.6`.
- GitHub Release `v1.7.6` (id `479537473`), ассет `AutoMerge.dll` (30 208 байт), digest `sha256:e670a00e91d7447707a5a563bf3813a0d6770c377672b954cdde3c3513eca8db` (скачан и сверен).

## Версия 2.0.0 — автозакрытие окон-офферов и чистка логов

### Симптом
- Попап «Ночь без запретов» ($16.99) завис: не покупался и не закрывался крестиком, блокируя игру.
- Первая версия авто-закрытия трогала стартовые `ChainOfferPopup`/`ClickerEntryPopup` (у них нет обработчика крестика) и после закрытия через `PopupBase.Close()`/`ScreenBase.ClosePopup()` переставала открываться любая игровая вкладка (инвентарь, магазин, акции, событие). Версия выше 2.0.0 без разрешения пользователя не поднимается.

### Что добавлено
- `ModSource/AutoMergeMod.Popups.cs`: `TryAutoCloseOfferPopups()` раз в 0.5 с (2x; 0.15 с на Максе) ищет только офферы с нативным обработчиком закрытия: `OfferPopup`, `FirstPurchasePopup`, `OfferGroupOnePopup` (`OfferPopupRestoreBroken`, `ChainOfferPopup`, `ClickerEntryPopup` и остальные не трогаются вообще).
- Через 0.8 с после появления (0.25 с на Максе) вызывается тот же обработчик, что у крестика: `OfferPopup.OnCloseBtn()`, `FirstPurchasePopup.OnCloseBtn()`, `OfferGroupOnePopup.ClosePopup()`. Повторная попытка через 1.2 с (0.5 с на Максе), перед ней — освобождение ожиданий (`doneCS.TrySetResult(false)`, `releaseShowAndClose`, `isBuying=false`, `closing=true`).
- `ScreenBase.ClosePopup()`, `PopupBase.Close()` и `SetActive(false)` не вызываются: обход штатного закрытия ломает игровой поток попапов.
- Снятие зависшего `UIBlocker`: только когда оффер уже закрыт/скрыт, но `UIBlocker.IsUIBlocked` держится ≥2 с (0.8 с на Максе) в течение 5 с после него — вызывается `UnblockUI()` и лог `UIBlocker stuck with offer popup -> UnblockUI()`. Пока оффер на экране, блокировка не трогается.
- Тумблер «Автозакрытие окон-офферов» (`autoCloseOffers`, по умолчанию ON) на вкладке «Основное» с подсказкой «ⓘ»; высота вкладки увеличена до 342.
- Убран дублирующийся префикс `[UltimatePIMOD] ` из строк логов (MelonLoader добавляет его сам) — 102 вхождения.
- Версия возвращена на `2.0.0` (MelonInfo и заголовок оверлея).

### Проверки
- Release-сборка: 0 ошибок; Cecil — заглушек 0.
- Live-проверка после правки: пользователь тестирует вручную (синтетические клики игровой UI не принимает, игру больше не перезапускаю без просьбы).

## Версия 2.0.0 — блокировка кликов сквозь оверлей и настройки внешнего вида

### Блокировка кликов (Click-through)
- `ModSource/AutoMergeMod.cs`: `UpdateGameInputGuard` при наведении курсора на оверлей (и до отпускания зажатой кнопки мыши после выхода) глушит игровой ввод:
  - отключает все активные `InputAction` игры через `InputSystem.ListEnabledActions()` / `InputAction.Disable()`, при отпускании возвращает через `Enable()`;
  - временно отключает `EventSystem.current` (с сохранением `enabled`) и сбрасывает указатели `InputSystemUIInputModule.ResetPointers()` при возврате;
  - временно отключает `CameraMoveStandalone`, `CameraMove`, `BoardDragManager`, `ZoomHandler`, сохраняя их исходное состояние `enabled`; у `BoardDragManager` вызывается `TryCancelClick()`;
  - логи `input guard: game input suppressed (actions=N ...)` / `input guard: game input released`; при выгрузке мода ввод восстанавливается в `OnDeinitializeMelon`.
- `Mouse.current` не отключается — оверлей продолжает использовать его для перетаскивания/ресайза. Лимит: максимум 2 попытки, live-тест — вручную пользователем.

### Вкладка «Внешний вид»
- Прозрачность фона: `GUI.HorizontalSlider` + `GUI.TextField` (0–99%, взаимная синхронизация, валидация). Прозрачность применяется только к фону, акцентная рамка остаётся видимой. Диапазон `uiOpacity` в настройках 0–0.99.
- Размер окна: убраны кнопки/пресеты масштаба; ресайз перетаскиванием правого края, нижнего края и правого нижнего угла (маркер-уголок), масштаб 80–150%, пропорциональный пересчёт всех элементов, сохранение в `uiScale`. Подсказка в футере обновлена.
- Размер текста: слайдер + поле ввода `uiFontSize` (8–24, по умолчанию 12), все `GUIStyle` пересчитываются относительно базового размера.
- Цвета: 5 HEX-полей `#RRGGBB` с валидацией и свотчами — `colorBackground`, `colorText`, `colorToggleOn`, `colorToggleOff`, `colorAccent`; цвета применяются ко всем элементам UI. Миграция старых настроек: при отсутствии цветовых полей берутся из `accentPreset`.
- «Сбросить оформление» сбрасывает прозрачность, масштаб, размер текста и цвета. Высота вкладки «Внешний вид» — 254.
- Настройки: новые поля добавлены в `ModSettings`, `CloneSettings`, `CopyUiFieldsFromDraft`, `JsonHasUiFields`, `EnsureResourceDefaults` (клэмпы/нормализация).

### Проверки
- Release-сборка `ModSource\bin\Release\net6.0\UltimatePIMOD.dll` (121 344 байта, 15:22:32): 0 ошибок (только старое предупреждение CS0414 `nextGenPullWarnTime`).
- Cecil: `AutoMergeMod` 194 метода / 0 заглушек, `TOTAL CALLS=3455 STUBS=0`, `FreePurchaseBypass` `STUBS=0`.
- Live-тест — вручную пользователем после установки DLL (игра была запущена, файл в `Mods` не перезаписывался).

## Версия 2.0.0 — плоский UI, инверсия прозрачности и новые лимиты

### Внешний вид
- `ModSource/AutoMergeMod.UI.cs`:
  - Прозрачность инвертирована и стала интуитивной: 0% — полностью непрозрачный фон (`alpha = 1.0`), 99% — почти прозрачный (`alpha = 0.01`). В `uiOpacity` по-прежнему хранится alpha; слайдер/поле показывают `Прозрачность % = (1 - alpha) * 100`. Диапазон в настройках — `0.01..1.0`.
  - Собственная `Texture2D` 1×1 белого цвета (`flatWhiteTexture`) используется как фон окна и элементов через `GUI.color`/`GUI.backgroundColor` — HEX-цвет (например `#FFFFFF`) отображается точно, без тёмных полупрозрачных текстур стандартного скина.
  - Все `GUIStyle` пересобраны с нуля (не от `GUI.skin.button/box/textField`): плоские однотонные стили без градиентов, фасок, теней и дублирующих отрисовок; шрифт `GUI.skin.font`.
  - Тонкая чёрная обводка 1px (`#000000`) вокруг окна, кнопок, тумблеров, вкладок, полей ввода, свотчей и тултипа; окно — заливка фона с учётом прозрачности + непрозрачная чёрная рамка.
  - Слайдеры переведены на плоские стили (собственная 3×3 текстура с рамкой 1px, кэш по цвету).
  - Лимиты: `MaxOverlayScale` 1.5 → 2.0 (80–200%), `MaxUiFontSize` 24 → 16 (8–16). Размеры шрифтов считаются строго пропорционально `fontSize * uiScale` (убран нижний порог, ломавший масштабирование). Подсказки «ⓘ» обновлены.
- `ModSource/AutoMergeMod.Settings.cs`: клэмп `uiOpacity` изменён на `MinUiOpacity (0.01)..1.0`; `uiScale`/`uiFontSize` используют общие константы.

### Проверки
- Release-сборка: 0 ошибок (только старое предупреждение CS0414 `nextGenPullWarnTime`).
- Cecil: `AutoMergeMod` 208 методов / 0 заглушек, `TOTAL CALLS=3553 STUBS=0`, `FreePurchaseBypass` `STUBS=0`.
- Live-тест — вручную пользователем.

## Версия 2.0.0 — тема, единая прозрачность, без серого хардкода, авто-подгонка текста

### Внешний вид
- `ModSource/AutoMergeMod.UI.cs`:
  - Кнопка «Тема» в шапке справа (левее `v2.0.0`); по умолчанию тёмная палитра, клик включает светлую (`#F2F4F8` фон, `#161A22` текст, `#2E9E5B`/`#C25E5E` тумблеры, `#2F7FE0` акцент) и обновляет HEX-буферы, повторный клик возвращает тёмные дефолты. Перетаскивание окна за кнопку не срабатывает.
  - Единая прозрачность: `DrawFlatRect`/`DrawFlatBorder` умножают alpha на `GetOpacityAlpha()`; кнопки, поля ввода, слайдеры и подписи рисуются под `GUI.color` с той же alpha. Фон окна больше не умножается дважды.
  - Убран серый хардкод: обычные кнопки и неактивные вкладки — `colorBackground`, активная вкладка — `colorAccent`, задизейбленные кнопки — производный от `colorToggleOff`; поля ввода — заливка `colorBackground` + текст `colorText` (красный только при неверном HEX).
  - Кнопки/поля рисуют заливку и рамку сами (стили без фонов), текст — через `GUIStyle` с цветом настроек; слайдеры — плоские 3×3 текстуры.
  - Авто-подгонка текста: `FindFitFontSize` через `CalcSize`/`CalcHeight` уменьшает локальный `fontSize` под Rect с внутренним отступом; применяется к кнопкам, вкладкам и лейблам.
  - Размеры: `OverlayBaseWidth` 480 → 620, `HeaderBaseHeight` 132, `FooterBaseHeight` 24, увеличены высоты вкладок/строк/контента; расширены кнопки шапки (206/174), поля и колонки ресурсов, строки карточек; тултипы и подсказки обновлены.
- `ModSource/AGENT_LOG.md`: этот раздел.

### Проверки
- Release-сборка: 0 ошибок (только старое предупреждение CS0414 `nextGenPullWarnTime`).
- Cecil: `AutoMergeMod` 214 методов / 0 заглушек, `TOTAL CALLS=3671 STUBS=0`, `FreePurchaseBypass` `STUBS=0`.
- DLL `127 488` байт установлен в `Mods` (игра была закрыта).
- Live-тест — вручную пользователем.

## Версия 2.0.0 — пасхалка-картинка и система триггеров окон

### Пасхалка
- `ModSource/AutoMergeMod.EasterEgg.cs` (новый partial-файл):
  - отрисовка картинки из Embedded Resource (`AutoMergePlugin.Assets.ui_cache.dat`) в `OnGUI()` независимо от видимости меню F8; текстура создаётся один раз через `Texture2D` + `ImageConversion.LoadImage`, при отсутствии/ошибке ресурса — нейтральное предупреждение в лог, без падений; info-логи пасхалки убраны;
  - позиция и размер — последний `overlayRect` (после открытия меню) либо область окна по центру экрана, если меню ещё не открывалось; соотношение сторон картинки сохраняется;
  - плавное появление (fade-in 0.6 с) через alpha `GUI.color`; итоговая прозрачность `clamp(GetOpacityAlpha(), 0.5, 1.0)` — синхронизирована с настройкой прозрачности UI, но не прозрачнее 50%;
  - картинка не исчезает сама: закрывается только кликом по её области, клик поглощается (область учтена в `IsPointerOverOverlay()` и click-through guard), после закрытия — кулдаун 60 с от последнего закрытия (кликом или закрытием целевого окна при видимой картинке; при повторном открытии окна не сбрасывается); в том же окне до его закрытия/переоткрытия повторно не показывается;
  - расширяемый реестр триггеров `{ Id, IsOpen }`: `dates_screen` (`StoryScreen`), `event_game_screen` (`EventGameScreen`), `gallery_screen` (`GalleryScreen`), `gallery_viewer` (`GalleryViewerAnimator.IsOpen`);
  - показ после 10 с бездействия игрока в целевом окне; ввод определяется по `Mouse.current` / `Keyboard.current` / `Gamepad.current` (кнопки, стики, движение мыши, скролл), автодействия мода на триггер не влияют.
- `ModSource/AutoMergeMod.cs`: `overlayEverShown`, вызов `UpdateEasterEggState()` в `OnUpdate`, `DrawEasterEggOverlay()` в `OnGUI()` вне условия `overlayVisible`, учёт прямоугольника пасхалки в `IsPointerOverOverlay()`.
- `ModSource/AutoMergeMod.Settings.cs`: скрытый тумблер `enableEasterEggs = true` в `ModSettings`, клонирование в `CloneSettings`, вывод в лог `ApplyActiveSettings`.
- `ModSource/AutoMergeMod.UI.cs`: 5 быстрых кликов по версии `v2.0.0` в шапке (интервал между соседними кликами ≤ 0.5 с, при паузе счётчик сбрасывается) открывают скрытую строку «Пасхалки: ON/OFF» первой строкой на вкладке «Основное»; строка видна до перезапуска (не сохраняется), область версии исключена из перетаскивания окна, высота вкладки учитывает добавленную строку, добавлена подсказка `enableEasterEggs`.
- `ModSource/AutoMerge.csproj`: ссылка на `UnityEngine.ImageConversionModule.dll` и `<EmbeddedResource Include="Assets\ui_cache.dat" LogicalName="AutoMergePlugin.Assets.ui_cache.dat" />`.
- `ModSource/Assets/ui_cache.dat`: реальная картинка `megabrainDrojish.jpeg` (JPEG, 19 867 байт) под нейтральным именем и расширением, хранится только как embedded-ресурс внутри DLL; временная заглушка `easter_egg.png` удалена.

### Проверки
- Release-сборка: 0 ошибок (только старое предупреждение CS0414 `nextGenPullWarnTime`), DLL 154 112 байт.
- Cecil: `AutoMergeMod` 230 методов / 0 заглушек, `TOTAL CALLS=3872 STUBS=0`, `FreePurchaseBypass` `TOTAL CALLS=32 STUBS=0`.
- Поправка (кулдаун 60 с, не сбрасывается при переоткрытии окна; подсказка в UI обновлена): собрано 29.12.2026 21:40, игра была запущена — DLL оставлена в `ModSource\bin\Release\net6.0\`, в `Mods` не перезаписывалась.
- В DLL присутствует embedded resource `ui_cache.dat` с JPEG-байтами картинки; упоминаний `easter_egg` в DLL нет.
- Live-тест — вручную пользователем.

### Радужный тумблер пасхалки
- `ModSource/AutoMergeMod.UI.cs`:
  - добавлена статичная текстура-градиент `rainbowGradientTexture` (256×1, горизонтальный HSV hue 0→1, насыщенность 0.55, создаётся один раз и кэшируется);
  - скрытая строка «Пасхалки: ON/OFF» рисуется через `DrawRainbowToggleRow`/`DrawRainbowButton`: фон кнопки — растянутый градиент с учётом общей прозрачности `GetOpacityAlpha()`, рамка чёрная 1px, текст тёмный (`uiRainbowButtonStyle`, `Color.black`); кнопка `i` остаётся обычной;
  - остальные тумблеры и элементы интерфейса не изменены; градиент статичный (без анимации), работает в обеих темах, при любом масштабе и прозрачности.
- Проверки: Release-сборка 0 ошибок (только старое предупреждение CS0414 `nextGenPullWarnTime`), DLL 155 136 байт; Cecil: `AutoMergeMod` 234 метода / 0 заглушек, `TOTAL CALLS=3914 STUBS=0`, `FreePurchaseBypass` `TOTAL CALLS=32 STUBS=0`; embedded-ресурс `ui_cache.dat` на месте.
- DLL установлена в `Mods` (игра была закрыта). Live-тест — вручную пользователем.

### Оптимизация производительности (снижение частоты сканов сцены)
- `ModSource/AutoMergeMod.EasterEgg.cs`: проверка целевых окон (`FindObjectsOfType`) теперь не чаще раза в 1.5 с (`EasterEggWindowScanInterval`, `nextEasterEggWindowScanTime`, кэш `easterEggScannedWindowId`); бездействие 10 с, fade-in, клик и кулдаун 60 с остаются покадровыми и используют кэш. При выключенных пасхалках или отсутствии текстуры таймер скана сбрасывается.
- `ModSource/AutoMergeMod.cs`:
  - `TrySpeedUpRewardReveal`: интервал скана `ScaledDelay(0.1, 0.05)` → `ScaledDelay(0.4, 0.2)` (2x/3x/Макс — 0.2 с);
  - `TryAutoSkipDialogs`: `ScaledDelay(0.2, 0.1)` → `ScaledDelay(0.6, 0.3)`;
  - фолбэк `TryPressLabelButton(NextLabels, "story next")` (скан всех `TextMeshProUGUI`) ограничен отдельным таймером `nextStoryLabelScanTime` — не чаще раза в 0.5 с;
  - `TryAutoClaim`: `ScaledDelay(0.2, 0.1)` → `ScaledDelay(0.5, 0.25)`.
- `ModSource/AutoMergeMod.Cheats.cs`: `TryAutoClaimQuests` — `ScaledDelay(0.25, 0.1)` → `ScaledDelay(0.6, 0.3)`.
- `ModSource/AutoMergeMod.Buildings.cs`: `TryAutoUpgradeBuildings` — `ScaledDelay(0.5, 0.15)` → `ScaledDelay(0.8, 0.4)`.
- `ModSource/AutoMergeMod.Popups.cs`: `TryAutoCloseOfferPopups` — `ScaledDelay(0.5, 0.15)` → `ScaledDelay(0.8, 0.4)`.
- Проверки: Release-сборка 0 ошибок (только старое предупреждение CS0414 `nextGenPullWarnTime`), DLL 155 136 байт; Cecil: `AutoMergeMod` 234 метода / 0 заглушек, `TOTAL CALLS=3918 STUBS=0`, `FreePurchaseBypass` `TOTAL CALLS=32 STUBS=0`; ресурс `ui_cache.dat` на месте.
- DLL установлена в `Mods` (игра была закрыта). Live-тест — вручную пользователем.

## Статус
- [x] Debug-код удалён
- [x] Горячие клавиши режимов удалены
- [x] Оверлей F8 с тумблерами
- [x] Quest protection можно отключить
- [x] Версия 1.5.0
- [x] README.md
- [x] Release DLL собран
- [x] OnGUI без GUILayout/Event.current
- [x] main чистый, DLL в GitHub Releases
- [x] Окно двигается без движения игры
- [x] Auto-Claim: авто-получение наград с ускорением анимации
- [x] Версия 1.6.0, Release `v1.6.0`, README обновлён
- [x] Instant reveal: пропуск анимации открытия, Release `v1.6.1`
- [x] Auto-skip dialogs: история и диалоговые попапы, Release `v1.7.0`
- [x] Хотфикс автоскипа (краш `0xc0000005` при завершении здания), Release `v1.7.1`
- [x] Убраны записи статических полей игры (реальная причина `0xc0000005`), Release `v1.7.2`
- [x] Диалоги зданий листаются через `OnNextBtn`, ответы на свиданиях — не ошибочные, Release `v1.7.3`
- [x] Ответы на свиданиях только при новом сообщении и запасе ответов, попап пополнения не провоцируется (1.7.4)
- [x] Автооткрытие ящиков на доске, быстрый ритм нажатий, все тумблеры по умолчанию включены, Release `v1.7.5`
- [x] Ящики не открываются при переполненной доске — сначала слияние/сбор, Release `v1.7.6`
- [~] 2.0.0: автозакрытие окон-офферов (только `OfferPopup`/`FirstPurchasePopup`/`OfferGroupOnePopup` через нативный обработчик крестика), снятие зависшего `UIBlocker`, тумблер `autoCloseOffers`, чистка префикса логов — ждёт проверки пользователем
- [~] 2.0.0: блокировка кликов сквозь оверлей (InputActions + EventSystem + контроллеры), вкладка «Внешний вид» (слайдеры прозрачности/текста, ресайз за край/угол, HEX-цвета) — собрано, ждёт установки и проверки пользователем
- [~] 2.0.0: плоский UI на собственной текстуре, чёрная обводка 1px, инверсия прозрачности (0% — непрозрачно, 99% — alpha 0.01), лимиты окна 80–200% и шрифта 8–16 — собрано, ждёт проверки пользователем
- [~] 2.0.0: кнопка «Тема» (светлая/тёмная), единая прозрачность всех элементов, цвета фона/акцента без серого хардкода, авто-подгонка текста и увеличенные размеры окна/элементов — собрано, ждёт проверки пользователем
- [~] 2.0.0: пасхалка-картинка поверх игры независимо от F8 (10 с бездействия в окнах свиданий/галереи/событий/просмотра, fade-in, закрытие кликом, кулдаун 60 с от последнего закрытия, не сбрасывается при переоткрытии окна), реестр триггеров окон, скрытый тумблер `enableEasterEggs` (5 кликов по версии), картинка `megabrainDrojish.jpeg` спрятана в embedded-ресурсе `ui_cache.dat` — собрано, ждёт установки при закрытой игре и проверки пользователем
