# NJR R063-candidate — контракт инженерной разгрузки
Дата 28.11.2026. Ветка-кандидат на основе исходников R061 (main 5ad747b88048e10e59de88100606586b85b1f3cd), не на основе R062. R062 предоставлен только бинарно, неизвестные изменения Codex НЕ включены. Не распаковывать поверх R062; нужен отдельный чистый R061 или слияние после получения исходников R062.

## Доказательства и исправленный дефект
В записи 20261128_130858_891_8d302d17.zip 59078 событий EndJobWith Succeeded для RHF_UnloadPodCargoS41 на тиках 50807–63007. Это число событий, не уникальных job ID. Физических построек не зафиксировано. В доступном R061 RHFPodSupplyS41.Unload возвращает void; JobDriver выполняет DoAtomic и не проверяет реальный перенос, в том числе при неверной клетке/фракции/стадии или отказе TryDrop. Связь с точным путем выполнения R062 пока не доказана.

## Изменения
- JobDriver_RHFPodCargoS41.cs: единый предикат этапа, владельца, геометрии и приемной клетки; нативное резервирование; выбор одного совместимого штабеля; успешное завершение только при реальном размещении и уменьшении количества отслеживаемого груза. Нулевой перенос: Incompletable, задержка повторной попытки 90 тиков, исключение неудачной клетки на 300 тиков, запрос перепланирования, диагностические записи. Состояние отказов временное, отдельное для операции/пешки, не сохраняется. При отсутствии подходящих мест рейд не получает бесплатные материалы.
- RHFRescueRoleJobGiverS41.cs: обе ветви разгрузки пользуются проверенным конструктором задания.
- RHFPodPlannerS41.cs: раздельные приемные клетки носильщиков в фазе 3; охрана не занимает их.
- RHFVipEvacS311.cs: ранняя разгрузка через обычное задание, первая стена может планироваться, пока все свободные строители заняты доставкой. Это не полная переработка многопроектного планировщика.
- Диагностика: R063-candidate; новый fixture извлечен из реального лога. Тесты старых строк контракта обновлены на новые эквивалентные проверки, не отключены. Добавлена отдельная проверка исходников и абстрактная модель ограничения повторов. 119/119 Python-команд workflow прошли (см. R063_CANDIDATE_CI_RESULTS.txt). Структурная проверка C# не является компиляцией.

## Не закрытые P0
1. Получить исходники R062 и сверить изменения Codex; интегрировать только подтвержденные исправления. Не объявлять R063 готовым релизом и не перетирать R062.
2. C# build against actual RimWorld 1.7 and Harmony; verify API and CE. Verify actual inventory drops on empty cell, compatible stack, incompatible stack, full stack, destroyed/moved target, no safe cell, path failure before atomic, interruption, phase switch, save/load, five parallel carriers. Path failure before atomic still needs independent validation (the guard prevents known no-op atomic loop, not proof of all job failures). No runtime or compilation verification yet.
3. Early engineering dispatch: plan all useful walls on landing; execute immediately and in parallel with launcher/pod and minimal rescue wing without blocking VIP. Reject late construction. Test actual jobs and completed structures, not only blueprints.
4. Post-launch teardown and withdrawal: no indefinite wait, cancel all stale engineering orders, reachable exits and concrete obstruction removal per disconnected group. Reproduce successful launch but stuck squad on 130730. Not changed in this candidate.
5. Budget and roster scaling: no invented points, one budget per faction, population and wealth via native threat calculation, explain actual native generation/unused balance and scale strength; walls based on budget, capacity, geometry and legitimate available materials. Remove arbitrary thresholds only on balanced design, not another arbitrary constant. Bioferrite always winning is not proof of availability/optimality. Not changed in this candidate.
6. Ground rescue failures: analyze separately, no forced success. See full R062 audit, original master TZ and R062 raw evidence in full archive.

## Acceptance
On a separate clean R061-derived test branch, compile, then reproduce the original scenario and confirm no zero-progress Succeeded for unload, no flood of retries, resources physically delivered and consumed. If safe cells are absent, diagnose and recover without false success. Even if this passes, do not claim the other P0s fixed.
