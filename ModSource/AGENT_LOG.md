# AGENT_LOG - PussyIsland AutoMerge

## Правила этапа
- Бюджет: не более 6 батчированных вызовов инструментов.
- Перед вызовом фиксируется обоснование, после — результат.

## Вызов 1 — обоснование
Нужно одним пакетом: (а) проверить, является ли `QuestsService` наследником MonoBehaviour (иначе `FindObjectOfType` невозможен), (б) посмотреть члены `PricePanel`/`PriceButton`/`StateBubble` для пути разблокировки пузыря, (в) подтвердить объявление `Player`. Без этого нельзя безопасно написать доступ к заданиям и покупке пузырей.

## Вызов 1 — результат
- `QuestsService : MonoBehaviour` → доступен через `UnityEngine.Object.FindObjectOfType<QuestsService>()`.
- `Quest.RequirementData` → `Il2CppReferenceArray<RequirementData>`; у элемента есть `Id`, `TargetCount`, `CurrencyType`, `IsCompleted`, `progressCount`.
- `PriceButton.SetPrice(ItemPrice)` и `StateBubble.unlockPanel` подтверждают, что цена пузыря берётся из `Item.UnlockBubblePrice` (`ItemPrice{Type, Amount}`), а разблокировка идёт через `BoardManager.TryUnlockWrapper(GridItemView)` (другого публичного Unlock-метода у BoardManager нет).
- `Player` — обычный класс, экземпляр доступен как `BoardManager.player`; `GetResourceCount(ResourceType.Crystal)` даёт баланс кристаллов.

## Вызов 2 — обоснование
Переписать `AutoMergeMod.cs` (разблокировка пузырей с порогом кристаллов, защита предметов активных заданий, устранение пропуска слияний) и сразу проверить сборку.

## Вызов 2 — результат
- `AutoMergeMod.cs` перезаписан (v1.4.0).
- Сборка: FAILED, CS1579 — `IReadOnlyCollection<Quest>` не даёт `GetEnumerator`.

## Вызов 3 — обоснование
Исправить CS1579 и пересобрать: заменить обход `ActiveQuests` на конкретный `QuestsService.quests` (`HashSet<Quest>`) с явным enumerator.

## Вызов 3 — результат
- CS1579 исправлен.
- Сборка: FAILED, CS0012 — `HashSet<>` требует ссылку на `Il2CppSystem.Core`.

## Вызов 4 — обоснование
Добавить в `AutoMerge.csproj` ссылку `$(GameDir)\MelonLoader\Il2CppAssemblies\Il2CppSystem.Core.dll` и пересобрать.

## Вызов 4 — результат
- Ссылка добавлена.
- Сборка: SUCCESS (`dotnet`: "Сборка успешно завершена", 0 ошибок, 0 предупреждений).
- Выход: `ModSource\bin\Release\net6.0\AutoMerge.dll`.

## Вызов 5 — обоснование
Исправить повреждённую кодировку `AGENT_LOG.md` (следствие чтения UTF-8 как ANSI) и зафиксировать итог.

## Вызов 5 — результат
- Лог перезаписан в UTF-8, статус финализирован.

## Найденный API (использован в коде)
- Пузырь: `Item.Wrapper == ItemWrapperType.Bubble`; цена: `Item.UnlockBubblePrice` (`ItemPrice{ Type: ResourceType, Amount: int }`); покупка: `BoardManager.TryUnlockWrapper(GridItemView): bool`.
- Баланс: `BoardManager.player` → `Player.GetResourceCount(ResourceType.Crystal)`; `ResourceType.Crystal = 2`.
- Задания: `QuestsService.quests` (`HashSet<Quest>`, обход через `GetEnumerator`), `Quest.RequirementData` (`RequirementData.Id`, `TargetCount`, `IsCompleted`); игровой флаг `GridItemView.canBeUsedByQuests`.
- Слияние: `BoardManager.mergeableItems`, `BoardManager.slots`, `BoardManager.HandleMove(GridItemView, Slot)`.

## Причина пропуска слияний
- Предмет с `Wrapper == Bubble` не участвует в слиянии до разблокировки пузыря; старый код не различал такие предметы и тратил такт на пару, которую `HandleMove` молча не сливал.
- `mergeableItems` может быть устаревшим/пустым, и тогда слияния вообще не выполнялись.

## Что изменено в AutoMergeMod.cs
- `TryUnlockOneBubble()`: поиск пузырей по `BoardManager.slots`, покупка только за кристаллы, проверка `balance - price.Amount >= 150` (неснижаемый порог), вызов `TryUnlockWrapper`. Переключатель F7 (по умолчанию ON).
- `RefreshQuestProtection()`: раз в 3 сек собирает `Id → TargetCount` по активным заданиям (пропуская `IsCompleted`).
- `IsQuestProtected()` / `GetQuestNeed()`: учитывают данные заданий и `canBeUsedByQuests`; слияние разрешено только если после него останется нужное количество (`count - 2 >= need`), иначе пропускается только эта группа, а цикл идёт дальше (без ложного общего пропуска).
- Пузырьковые предметы исключены из кандидатов на слияние.
- Добавлен резервный проход `TryMergeFromSlots()` по `BoardManager.slots` при пустом/устаревшем `mergeableItems`.
- Управление: F5 — авто-слияние, F6 — авто-сбор, F7 — авто-разблокировка пузырей.

## Статус
- [x] Прочитаны AutoMergeMod.cs, Item.cs, BoardManager.cs
- [x] Определён API пузырей/квестов
- [x] Обновлён AutoMergeMod.cs
- [x] Сборка Release успешна (0 ошибок, 0 предупреждений)
- [x] Задача финализирована
