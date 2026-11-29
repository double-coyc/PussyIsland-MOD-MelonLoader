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

## Статус
- [x] Debug-код удалён
- [x] Горячие клавиши режимов удалены
- [x] Оверлей F8 с тумблерами
- [x] Quest protection можно отключить
- [x] Версия 1.5.0
- [x] README.md
- [x] Release DLL в `Releases`
- [x] Коммит и push
