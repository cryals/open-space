# Правила ревью Open-Space

Пиши кратко и технически на русском (ru-RU), без похвалы, стихов и пересказа diff.
Укажи строку, достижимый сценарий, последствие и минимальное исправление. Не повторяй замечания других ботов; не ставь лейблы.

Open-Space — SS14-форк (.NET 10 / C# 14, QuietToolbox / RobustToolbox), прямой апстрим — ArcaneSS14/arcane-new, а TraumaStation, GoobStation и vanilla — унаследованные слои.
Локальны `Resources/**/_OpenSpace/**` и подкаталоги `_OpenSpace`; проектов `Content.OpenSpace.*` нет. Базовые `Content.*`, `Content.Arcane.*`, `Content.Trauma.*`, `Content.Goobstation.*`, `Content.Lavaland.*`, `Content.Medical.*`, `Content.Factory.*`, ресурсы `_Arcane` и `_Trauma` унаследованы.
Помечай только неизбежные изменённые строки существующих унаследованных файлов маркерами Open-Space в соответствии с правилами. Не оборачивай целиком новые файлы, не ставь маркеры в локальных путях и не переписывай нетронутые метки апстрима. Не требуй правок лицензионных заголовков, движка или vendor.

Сначала ищи дефекты, падения, регрессии и ошибки жизненного цикла (в том числе пропущенные отписки). Проверь серверную проверку прав и входных данных, границы Common/Shared/Server/Client, ссылки сборок и обходы через рефлексию. Проверь prediction, повторные эффекты, забытые Dirty/DirtyField и лишнее состояние в сетевом контракте.
Для прототипов проверь YAML-схему, ID, наследование, ссылки на реальные ресурсы и совместимость. en-US задаёт структуру Fluent; не требуй ru-RU для English-only правок (учти отдельный канонический контракт покрытия конкретных entity). При изменении ru-RU проверь ключи, переменные, селекторы, естественность и отсутствие THE(...).

## Канонические правила

- [architecture-and-ownership.md](../.agents/rules/architecture-and-ownership.md)
- [fork-trajectory-priority.md](../.agents/rules/fork-trajectory-priority.md)
- [open-space-edit-markers.md](../.agents/rules/open-space-edit-markers.md)
- [content-and-localization.md](../.agents/rules/content-and-localization.md)
- [yaml-prototype-conventions.md](../.agents/rules/yaml-prototype-conventions.md)
- [severity-and-evidence.md](../.agents/skills/code-review/references/severity-and-evidence.md)
