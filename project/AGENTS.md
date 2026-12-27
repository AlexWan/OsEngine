# AGENTS.md — Правила для ИИ-агентов

> Действует на корень проекта и подкаталоги. Собственный `AGENTS.md` в подкаталоге имеет приоритет.

## Перед работой

1. [`CONTEXT.md`](CONTEXT.md) — карта проекта.
2. [`CONTEXT_CODING_GUIDELINES.md`](CONTEXT_CODING_GUIDELINES.md) — стиль кода.
3. Доменный `CONTEXT_*.md` по задаче.
4. Работа с коннекторами (`OsEngine/Market/Servers/`) → [`CONTEXT_CONNECTORS.md`](CONTEXT_CONNECTORS.md).

## Принципы

- Код изменяется только через инструменты (`WriteFile`, `StrReplaceFile`, `Shell`). Показать код в чате — не замена.
- Минимальные изменения. Сохраняй стиль и сигнатуры.
- Не ломай обратную совместимость без необходимости.
- Сохраняй кодировку файлов: не снимай UTF-8 BOM, если он был, и не меняй CRLF на LF — это засоряет дифф.
- Собирай и тестируй после правок.

## Сборка и тесты

```bash
# Завершить процесс, если запущен
taskkill /F /IM OsEngine.exe

# Сборка основного проекта (обычный случай)
dotnet build OsEngine/OsEngine.csproj

# Полная сборка решения — только если тронуты Tests/*
# (DividendsUpdater, McpTestStand и т.п.) или перед релизом
dotnet build OsEngine.sln

# Тестовый стенд MCP
cd Tests/McpTestStand/OsEngine.McpApi.TestStand/bin/Debug/net10.0
./OsEngine.McpApi.TestStand.exe

# Только выбранные модули: номер или подстрока имени, через запятую
# (1 Protocol, 2 Logs, 3 Settings, 4 Config, 5 ServerManagement,
#  6 ServerInstance, 7 SSE, 8 Errors, 9 WikiRobots, 10 WikiIndicators,
#  11 WikiSecurities, 12 WikiDividends, 13 Data, 14 Tester, 15 Terminal,
#  16 SystemLoad, 17 ComparePositions, 18 Proxy, 19 Optimizer, 20 Encryption,
#  21 StreamableHttp, 22 CapitalAllocation, 23 CapitalAllocationCycle,
#  24 ConfigTabPair, 25 WikiFunding)
./OsEngine.McpApi.TestStand.exe --module Tester
./OsEngine.McpApi.TestStand.exe --module 5,6
```

Фактические результаты тестов:
- MCP полные (до последних правок, 24.12.2026): **V2 — 275/281**, **V1 — 252/261**, protocol violations нет; targeted закрыты `Data` V1 **19/19**, `Optimizer` V1/V2 **22/22**, `ConfigTabPair` V2 **23/23**, `ServerInstance` V1 **8/8**, `WikiFunding` V1/V2 **10/10**.
- OsTester полные (до последних правок, 24.12.2026): **V2/V1 — 58/65**; известные не-фандинговые падения `MarketDepthAllCandleState 5/9` и `Pair 2/3`. Binance-кейсы `Funding`/`FundingParity` зависят от VPN.
- Targeted 24.12.2026 после performance-правок: `FundingUnits` **249/249**; OsTester `FundingSpreadCapture` **1/1**, `FundingSpreadCaptureOptimizer` **1/1**, `Funding` MOEX **5/5**, `Funding` Bybit **5/5**, `FundingMoexSourcesTester` **2/2**, `FundingMoexSourcesOptimizer` **2/2**, `FundingParity` MOEX **1/1**; MCP `WikiFunding` V1/V2 **10/10**, `Optimizer` V1/V2 с `OSENGINE_FUNDING_TEST_EXCHANGE=Binance` **22/22**.
- Полные прогоны после финальных performance-правок не перезапускались.

**Важно:** тестовый стенд MCP API (`OsEngine.McpApi.TestStand.exe`) запускать только с **явного разрешения пользователя**.

Стенд работает в foreground. При запуске из Kimi Shell он создаёт собственное видимое консольное окно; вывод дублируется в это окно, в исходный stdout и в лог-файл `mcp-test-stand-yyyyMMdd-HHmmss.log` рядом с `.exe`. Запрещено использовать `run_in_background=true`. Длительность прогона — от ~10 минут, при сетевых таймаутах может достигать ~50 минут; дожидаться завершения через `TaskOutput(block=true)` или автоматическое уведомление.

## Исследование кода

- Известный путь / 1–2 запроса: `ReadFile`, `Grep`.
- Больше 3 запросов или незнакомый модуль: `Agent(subagent_type="explore")`.
- Планирование: `Agent(subagent_type="plan")`.
- Сложная задача: `Agent(subagent_type="coder")`.

## Запрещено без разрешения пользователя

- `git commit`, `git push`, `git reset`, `git rebase`.
- Изменения файлов за пределами рабочей директории.
- Установка ПО за пределами рабочей директории.
- Операции с правами администратора.

## Обновляй документацию

Если меняешь:

- MCP API (V2, рекомендуемая) → `CONTEXT_MCP_V2.md`.
- MCP API (V1, легаси) → `CONTEXT_MCP_V1.md`.
- Сценарии MCP → `CONTEXT_MCP_SCENARIO_V2.md` (V2) / `CONTEXT_MCP_SCENARIO_V1.md` (V1, легаси).
- Соглашения → `CONTEXT_CODING_GUIDELINES.md`.
- Карту проекта → `CONTEXT.md`.
- Правила агентов → этот файл.

## Среда

- Windows, Git Bash.
- Пути в Shell: используй относительные пути от рабочей директории проекта (`./OsEngine/...`, `./Tests/...`).
- Долгие операции — с `run_in_background=true`.

## Спрашивай пользователя

- Несколько валидных подходов.
- Неясный масштаб или требования.
- Нужны реальные учётные данные для тестов.

## Чек-лист перед ответом

- [ ] Код записан в файловую систему.
- [ ] Сборка успешна (`dotnet build OsEngine/OsEngine.csproj`; для `Tests/*` — `dotnet build OsEngine.sln`).
- [ ] Релевантные тесты пройдены.
- [ ] Документация обновлена при необходимости.
- [ ] Git не мутировал без разрешения.
