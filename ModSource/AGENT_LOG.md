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
