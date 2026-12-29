# CONTEXT_MCP_TESTSTAND — тестовый стенд MCP API (консольная программа)

> Описание тестового стенда `OsEngine.McpApi.TestStand` — детерминированная проверка
> MCP API OsEngine (всех групп инструментов) через HTTP/JSON-RPC.
> Это **эталонный стенд**, по образцу которого построены `OsDataTestStand` и `OsTesterTestStand`
> (см. [`CONTEXT_OSDATA_TESTSTAND.md`](CONTEXT_OSDATA_TESTSTAND.md) и [`CONTEXT_OSTESTER_TESTSTAND.md`](CONTEXT_OSTESTER_TESTSTAND.md)).

## 1. Цель

Дать готовый инструмент для штатной проверки MCP API OsEngine: прогнать все группы
инструментов (`server_*`, `data_*`, `wiki_*`, `tester_*`, `terminal_*`, `system_load_*`,
`proxy_*`, `optimizer_*` и т.д.) и получить структурированный отчёт pass/fail по проверкам.
Стенд не проверяет бизнес-логику OsEngine — он проверяет **контракт MCP**: что инструмент
отвечает, в правильном формате, с корректными ошибками и протоколом.

## 2. Расположение и имя

- Путь: `project\Tests\McpTestStand\OsEngine.McpApi.TestStand\`.
- Имя проекта: `OsEngine.McpApi.TestStand` (`.csproj`, `net10.0`, консоль).
- Работает только через MCP — **без прямой ссылки на OsEngine** (всё по HTTP).

## 3. Как устроен

- `Program.cs` — вход: лог-файл, отдельное консольное окно, парсинг аргументов,
  перебор модулей через `RunModule` (каждый модуль **перезапускает OsEngine перед собой**
  и гасит после).
- `OsEngineProcessController.cs` — запуск/остановка OsEngine, ожидание готовности MCP-порта.
- `McpApiClient.cs` — MCP-клиент (`ToolsCall`, транспорт V1/V2).
- `ProtocolValidator.cs` — проверка протокола (заголовки, JSON-RPC, статус-коды).
- `TestContext.cs` — отчётность: `PrintHeader/PrintRequest/PrintResponse/RecordPass/RecordFail/PrintSummary`, маскирование секретов.
- `TestResult.cs` — pass/fail.
- `TestSecrets.cs` — файл с ключами/токенами (не в git).
- `Tests/*.cs` — 25 модулей тестов (см. п. 4).

## 4. Модули (что проверяет)

Режим `—` = дефолтный `MainWindow` (без спец. аргумента запуска).

| № | Модуль | Режим OsEngine | Что проверяет |
|---|---|---|---|
| 1 | Protocol | — | транспорт MCP (v1/v2), рукопожатие, JSON-RPC |
| 2 | Logs | — | получение логов сервера |
| 3 | Settings | — | инструменты настроек терминала |
| 4 | Config | — | конфигурацию MCP-хоста |
| 5 | ServerManagement | — | активация/список коннекторов, permissions, таймфреймы |
| 6 | ServerInstance | `-robotslight` | инстансы серверов (создание/параметры/подключение/бумаги/портфели/статус) |
| 7 | SSE | — | Server-Sent Events (транспорт v1) |
| 8 | Errors | — | обработку ошибок MCP |
| 9 | WikiRobots | — | вики роботов |
| 10 | WikiIndicators | — | вики индикаторов |
| 11 | WikiSecurities | — | вики бумаг |
| 12 | WikiDividends | — | вики дивидендов |
| 13 | Data | — | OsData: сеты, свечи/тики/стаканы, загрузка |
| 14 | Tester | — | тестер (прогон бэктестов); проверяет наличие в схеме `tester_start` булева `strict_specs` и отклонение не булева значения этого параметра (`strict_specs must be a boolean`), возврат ошибки (`isError`/`error`) при отказе `tester_start` на ненастроенном тестере; проверяет `market_slippage_steps` в `tester_execution_get/set_config` (`0 → 3 → 0`), отклонение `-1` без мутации состояния; проверяет `tab_capital`/`tab_balances` в ответах `tester_portfolio_get/set_config` (наличие полей, round-trip, очистка `{}`, отклонение отрицательного значения без мутации состояния); проверяет наличие массива `candle_time_frames` в `tester_get_securities` |
| 15 | Terminal | — | режимы терминала (открыть/закрыть) |
| 16 | SystemLoad | `-robotslight` | нагрузку системы (CPU/RAM) |
| 17 | ComparePositions | `-robotslight` | сравнение позиций (только ошибочные пути — реальные ордера не шлёт) |
| 18 | Proxy | `-robotslight` | роутер прокси (создаёт свой «мёртвый» прокси и удаляет его) |
| 19 | Optimizer | `-optimizer` | оптимизатор (проверяет наличие в схеме `optimizer_start` булева `strict_specs`, отклонение не булева значения и приём `strict_specs:true`; проверяет `market_slippage_steps` в `optimizer_trade_settings_get/set` (`0 → 3`), отклонение `-1` без мутации состояния и восстановление в cleanup; вкл. round-trip фандинга `optimizer_funding_get/set_config`: невалидный mixed payload отклоняется без частичного изменения шести настроек; smoke/интеграционные E2E MOEX/Bybit/Binance: полная загрузка сета, проверка funding-истории, изоляция настроек, диагностическое время ON/OFF без порога производительности; точная сумма этим live-тестом не проверяется). Дополнительно Bybit-case запускает `FundingHistoryScreener` с `Funding exchange=Auto`: биржа определяется из `Settings.txt` сета Оптимизатора, денежный фандинг выключен, требуется `positions_count > 0` |
| 20 | Encryption | `-robotslight` | шифрование паролей серверов (в зашифрованной ветке — только unlock, файлы не мутирует) |
| 21 | StreamableHttp | — | стандартный Streamable HTTP `/api/v2/mcp` (только при `--transport v2`) |
| 22 | CapitalAllocation | — | аллокация капитала: статус, боты (set/add/get/clear), настройки, кластеризация/HRP расчёт и результат |
| 23 | CapitalAllocationCycle | — | полный цикл: аллокация → сохранение в файл → перезапуск в тестер → создание робота → загрузка аллокации → проверка объёмов |
| 24 | ConfigTabPair | `-testerlight` | конфигурация Pair-вкладки через `bot_get/set_config_tab_pair`: схема, `create_pair`=max+1, round-trip, дедуп, негативы, тексты V1=V2 + live-фаза (2 проверки): OsData-скачивание BTCUSDT/ETHUSDT Min1 с BinanceData (data.binance.vision, без ключей) и прогон тестера на скачанных данных с реальной парой (`correlation_last`≠0). Моменты: tester-`set_name` передаётся без префикса `Set_` (его дописывает `SetNewSet`); очистка/создание сета — только в режиме `data`; бумаги источника появляются после connect. Факт 26.11.2026 (`GC-m24-live-v14`): 22/23; скачка OsData PASS (BTCUSDT/ETHUSDT 5761+5761 Min1); `pair_live_pair_run` FAIL — в `-testerlight` свечная серия плечей пары не стартует (Message38), разрыв движковый: воспроизведён и в UI `-tester` (эксперимент B, 26.11.2026 12:42, и на фича-бинаре 5af758ad5 — B2, 12:53: та же Message38, `sources` без плечей, `tester_start` отвергнут); разрыв проводки `GetConnectors`/`SubscribeCandles` в `BotTabPair`; детали — `CONTEXT_PAIRS_AND_FUTURES.md` |

| 25 | WikiFunding | — | вики фандинга: контракт `wiki_funding_*` (статус базы, история, список инструментов, скачивание, автообновление) на V1 и V2, live-скачивание Range за фиксированный ноябрь 2026 с проверкой `success`/`no_data`/непустой истории, байтовым восстановлением JSON и обновлением кэша OsEngine через MCP `refresh=true`; по умолчанию MOEX (10 проверок), через фильтр доступны Bybit/Binance (по 9 проверок, MOEX live-листинг и скачивание пропускаются); ошибка восстановления даёт FAIL |

## 5. Как запускать

```bash
cd Tests/McpTestStand/OsEngine.McpApi.TestStand
dotnet run -- [--port 6500] [--api-key ...] [--timeout 60] [--no-wait] [--transport v2] [--mode data] [--module/-m NAME]
```

- `--transport v2` — Streamable HTTP (**стандарт**; V1 устарел). Без флага по умолчанию `v1`.
- `--module/-m` — фильтр по номеру (1–25) или подстроке имени (без регистра), несколько — через запятую.
  Нумерация = порядок полного прогона. Пропущенные модули не перезапускают OsEngine (не тратят время).
  Если фильтр ни с чем не совпал — печатает нумерованный список модулей и завершается с ошибкой.
- Для модуля 19 переменная окружения `OSENGINE_FUNDING_TEST_EXCHANGE=MOEX|Bybit|Binance` ограничивает только funding E2E одной биржей; остальные проверки модуля выполняются как обычно. Это удобно для MOEX без VPN и Binance с VPN. Без переменной запускаются все три биржи.
- Для модуля 25 та же переменная выбирает live-скачивание одной биржи. Без неё выполняется прежний MOEX live-кейс (10 проверок). С фильтром Bybit/Binance MOEX live-листинг и скачивание пропускаются (9 проверок), чтобы Binance можно было проверять с VPN. MOEX — без VPN, Bybit — в любом состоянии VPN, Binance — с VPN.
- `--mode` — режим запуска OsEngine (переопределяет дефолтный режим модуля из таблицы в п. 4):
  - `robots` / `trader` / `botstation` → `-robots` (BotStation);
  - `robotslight` / `botstationlight` → `-robotslight` (BotStation light);
  - `tester` → `-tester`, `data` → `-data`, `optimizer` → `-optimizer`, `converter` → `-converter`;
  - без `--mode` модуль запускает OsEngine в своём режиме.
- `--no-wait` — не ждать нажатия клавиши при запуске из проводника.

## 6. Длительность

- **Полный прогон всех 25 модулей зависит от сетевых ожиданий.** Факт 21.12.2026: V2 — 612,2 с при раннем каскадном завершении части модулей; V1 — 3043,5 с из-за сетевых таймаутов. Ориентир «5–6 минут» не считать гарантированным.
  Основное время — перезапуск OsEngine перед каждым модулем, а не сами проверки.
- Отдельный модуль (`--module Name` или номер) — обычно **10–60 секунд** (перезапуск + вызовы).
- «Тяжёлые» по времени модули: `Data` (скачивание свечей), `Tester` / `Optimizer` (прогон), `SSE` (ожидание стрима), `ConfigTabPair` live-фаза (скачивание OsData с BinanceData ~4 мин + прогон).

## 7. Что на выходе

Фактические результаты:
- Полные прогоны до последних правок (24.12.2026): **V2 — 275/281**, **V1 — 252/261**, protocol violations нет; падения закрыты targeted-повторами: `Data` V1 **19/19**, `Optimizer` V2/V1 (с `OSENGINE_FUNDING_TEST_EXCHANGE=Binance` при VPN on) **22/22**, `ConfigTabPair` V2 **23/23**, `ServerInstance` V1 **8/8** (локальный `test-secrets.json`), `WikiFunding` V1/V2 **10/10**.
- Targeted 24.12.2026 после performance-правок: `WikiFunding` V2 **10/10** (6,3 с) и V1 **10/10** (6,5 с) при VPN off; `Optimizer` V2 **22/22** (107,8 с) и V1 **22/22** (130,9 с) с `OSENGINE_FUNDING_TEST_EXCHANGE=Binance` при VPN on. Без фильтра `Optimizer` на VPN on падает на MOEX funding timeout (ISS режется), на VPN off — на загрузке Binance-архива.
- Полные прогоны после финальных performance-правок и обновления не перезапускались.

Во время прогона — построчно:

```
[Module 5] ServerManagement
  Status:   PASS - ...
  Status:   FAIL - ...
```

В конце — схема сводки (показан формат вывода, а не результат конкретного прогона):

```
--- Module Summary ---
PROTOCOL:           X/X passed
SERVER_MANAGEMENT:  X/X passed
DATA:               X/X passed
TESTER:             X/X passed
TERMINAL:           X/X passed
OPTIMIZER:          X/X passed
STREAMABLE_HTTP:    X/X passed
...

Total: X/Y passed in <time>

--- Protocol Violations ---
none
```

- **`Total: X/Y passed`** — главный итог. При `> 0` failed стенд завершается с ненулевым кодом выхода.
- **`--- Protocol Violations ---`** — отдельно от падений: отклонения от протокола
  (заголовки/JSON-RPC/статус-коды), не считаются за фейл, но их видно отдельно.
- Модуль, упавший исключением, не останавливает прогон — пишет `[Name] Module failed` и идёт дальше.
- Вывод дублируется в консольное окно + stdout + лог-файл `mcp-test-stand-yyyyMMdd-HHmmss.log` рядом с `.exe`.
- Стенд запускается только по **явному разрешению пользователя**; работает в foreground
  (не использовать `run_in_background`), ждать завершения через блокирующий вывод/уведомление.

## 8. Примечания

- **Секреты коннекторов** (для модулей, требующих токен: `ServerInstance`, `Data`, `Tester`, …) грузятся по приоритету:
  1. env-переменные `OSENGINE_TEST_CONNECTOR_TYPE` + `OSENGINE_TEST_CONNECTOR_PARAMETERS` (JSON);
  2. файл `test-secrets.json` рядом с `.exe` — `{"connector":{"type":"TInvest","parameters":{"Token":"..."}}}`;
  3. интерактивный prompt (сохранит в `test-secrets.json`).
  Файл в `.gitignore`; в выводах значения, чьи имена содержат `token`/`key`/`secret`/`password`, маскируются.
- Транспорт V2 — текущий стандарт: [`CONTEXT_MCP_V2.md`](../CONTEXT_MCP_V2.md),
  сценарий работы: [`CONTEXT_MCP_SCENARIO_V2.md`](../CONTEXT_MCP_SCENARIO_V2.md).
- V1 устарел (будет удалён в 2027): [`CONTEXT_MCP_V1.md`](../CONTEXT_MCP_V1.md).
- Каждый модуль перезапускает OsEngine перед собой.
