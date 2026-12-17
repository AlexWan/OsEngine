# CONTEXT_OSTESTER_TESTSTAND — тестовый стенд тестера (консольная программа)

> Описание тестового стенда `OsEngine.OsTester.TestStand` — детерминированная проверка тестера
> (TesterLight) через MCP OsEngine. Стенд доступен внешним агентам для штатного авто-теста тестера.

## 1. Цель

Дать внешним агентам (Мастер Tester) готовый инструмент проверки тестера, чтобы агент
**не выдумывал проверки заново** на каждом запуске, а:
1) запускал стенд (стенд сам поднимает OsEngine в режиме `testerlight`);
2) получал структурированный отчёт pass/fail по проверкам;
3) интерпретировал результат и отчитывался / эскалировал.

## 2. Расположение и имя

- Путь: `project\Tests\OsTesterTestStand\OsEngine.OsTester.TestStand\`.
- Имя проекта: `OsEngine.OsTester.TestStand` (`.csproj`, `net10.0`, консоль).
- Работает только через MCP OsEngine — **без прямой ссылки на OsEngine**.

## 3. Как устроен

- `Program.cs` — вход: лог-файл, парсинг аргументов, запуск OsEngine с `-testerlight`, перебор модулей.
- `OsEngineProcessController.cs` — запуск/остановка OsEngine, ожидание MCP-порта.
- `McpApiClient.cs` — MCP-клиент (`ToolsCall`, V1/V2).
- `TestContext.cs` — отчётность (`RecordPass/RecordFail/PrintSummary`), маскирование секретов.
- `TestResult.cs` — pass/fail.
- `TestSecrets.cs` — ключи/токены (не в git).
- `ProtocolValidator.cs` — валидация JSON-RPC/MCP (протокольные отклонения, не фейлы).
- `Tests/OsTesterTestsBase.cs` — общая база: вызовы MCP, разбор ответов, ожидание конца прогона, сброс настроек.
- `Tests/DataPreparation.cs` — подготовка данных (качает недостающие сеты через OsData).
- `Tests/*.cs` — модули тестов (см. п. 4).

> **За основу взят тестовый стенд OsData** (`OsEngine.OsData.TestStand`, `project\Tests\OsDataTestStand\…`):
> переиспользуется его инфраструктура (`McpApiClient`, `OsEngineProcessController`, `TestContext`,
> `TestSecrets`, `TestResult`, `ProtocolValidator`) — меняются только namespace и тесты.
>
> Код пишется **по правилам OsEngine** (`project\CONTEXT_CODING_GUIDELINES.md`): преамбула с лицензией
> у каждого `.cs`, явные типы без `var`, `#region` для крупных классов, try-catch с логированием вместо
> пустых `catch`, русские комментарии — только внутри методов.

## 4. Модули (что проверяет)

### 4.1. Данные (Data)

- **4.1.1.** Сеты `TesterSBER` и `Tester10Liq` доступны в `tester_data_get_available_sets`.
- **4.1.2.** Сет выбирается (`tester_data_set_config`), в конфиге `set_name` совпадает.
- **4.1.3.** Бумаги сета загружены (`tester_get_securities` → count > 0).
- **4.1.4.** Сет тиков `TesterTicks` доступен (3 бумаги: ROSN, TATN, SNGS; коннектор `TDataHistory`, 10 дней).
- **4.1.5.** Сет стаканов `TesterDepth` доступен (3 бумаги: VTBR, SBER, GAZP; коннектор `QscalpMarketDepth`).

### 4.2. Очистка (Cleanup)

- **4.2.1.** Все роботы удалены (`bot_get_list` → count 0), чтобы старые прогоны не влияли.

### 4.3. BotTabSimple (Simple)

На сете `TesterSBER` (SBER, Min30, 5 лет), два разных штатных робота:
`SmaTrendSample` (трендовый по SMA) и `BollingerRevers` (боллинджер).

- **4.3.1.** Созданы два разных робота: `SmaTrendSample` и `BollingerRevers`.
- **4.3.2.** Настроен источник: бумага + таймфрейм + `server_type = Tester` (`bot_set_config_tab_simple`).
- **4.3.3.** Базовый прогон: завершился, роботы реально торговали (`trades > 0`), метрики запомнены (кол-во позиций, прибыль, комиссия, объём).
- **4.3.4.** Комиссия: включить комиссию → прогон → результат изменился (комиссия учтена) → отключить.
- **4.3.5.** Объём: изменить объём (%) обоим роботам → прогон → объём изменился vs базовый → вернуть.
- **4.3.6.** Индикаторы: изменить параметры индикаторов обоим роботам → прогон → кол-во позиций изменилось vs базовый → вернуть.
- **4.3.7.** Начисления: а) включить (дивиденды + налоги + маржа) → б) прогнать тест → в) `cash_flows` содержит записи начислений (`dividend`/`tax`/`margin`) → г) отключить.

### 4.4. BotTabScreener (Screener)

На сете `Tester10Liq` (10 бумаг, Min30, 5 лет), два разных робота-скринера:
`SmaScreener` и `BollingerMomentumScreener`.

- **4.4.1.** Созданы два разных робота: `SmaScreener` и `BollingerMomentumScreener`.
- **4.4.2.** Настроен скринер: 10 бумаг + таймфрейм + `server_type = Tester` (`bot_set_config_tab_screener`).
- **4.4.3.** Базовый прогон: завершился, роботы реально торговали (`trades > 0`), метрики запомнены (кол-во позиций, прибыль, комиссия, объём).
- **4.4.4.** Комиссия: включить комиссию → прогон → результат изменился (комиссия учтена) → отключить.
- **4.4.5.** Объём: изменить объём (%) обоим роботам → прогон → объём изменился vs базовый → вернуть.
- **4.4.6.** Индикаторы: изменить параметры индикаторов обоим роботам → прогон → кол-во позиций изменилось vs базовый → вернуть.
- **4.4.7.** Начисления: а) включить (дивиденды + налоги + маржа) → б) прогнать тест → в) `cash_flows` содержит записи начислений (`dividend`/`tax`/`margin`) → г) отключить.

### 4.5. Настройки тестера (Settings)

На сете `TesterSBER` (SBER, Min30, 5 лет), два робота `SmaTrendSample` + `BollingerRevers`.
Каждая настройка проверяется реальным прогоном: меняем → прогоняем → сверяем с базовым → возвращаем.

- **4.5.1.** Базовый прогон: метрики запомнены (trades, profit, volume).
- **4.5.2.** Проскальзывание: `slippage_to_simple_order` 0→10 → прогон → прибыль изменилась → вернуть 0.
- **4.5.3.** Портфель: `start_portfolio` 1млн→2млн → прогон → объём/прибыль изменились → вернуть.
- **4.5.4.** Тип исполнения: `order_execution_type` Touch→Intersection → прогон → результат изменился → вернуть.
- **4.5.5.** Неторговые периоды: добавить период → прогон → сделки изменились → убрать.

### 4.6. Тип данных TickAllCandleState

Сет `TesterTicks` (3 бумаги: ROSN, TATN, SNGS), `type_tester_data = TickAllCandleState`.
Прогон на свечах, собранных из тиков, тремя типами роботов.

**BotTabSimple:**
- **4.6.1.** Созданы 2 робота (`SmaTrendSample` + `BollingerRevers`).
- **4.6.2.** Настроен источник (бумага + ТФ + `server_type = Tester`).
- **4.6.3.** Базовый прогон: завершился, роботы реально торговали (`trades > 0`), метрики запомнены.
- **4.6.4.** Комиссия: включить → прогон → результат изменился → отключить.
- **4.6.5.** Объём: изменить (%) → прогон → объём изменился → вернуть.
- **4.6.6.** Индикаторы: изменить параметры → прогон → кол-во позиций изменилось → вернуть.

**BotTabScreener:**
- **4.6.7.** Созданы 2 робота-скринера.
- **4.6.8.** Настроен скринер.
- **4.6.9.** Базовый прогон: завершился, роботы реально торговали (`trades > 0`).

**Сетка:**
- **4.6.10.** Создан робот с сеткой (`GridBollinger`).
- **4.6.11.** Настроен + прогон: торговал (`trades > 0`).

### 4.7. Тип данных MarketDepthAllCandleState

Сет `TesterDepth` (3 бумаги: VTBR, SBER, GAZP), `type_tester_data = MarketDepthAllCandleState`.
Прогон на свечах, собранных из стаканов, двумя типами роботов (сетка на стаканах не используется).

**BotTabSimple:**
- **4.7.1.** Созданы 2 робота (`SmaTrendSample` + `BollingerRevers`).
- **4.7.2.** Настроен источник (бумага + ТФ + `server_type = Tester`).
- **4.7.3.** Базовый прогон: завершился, роботы реально торговали (`trades > 0`), метрики запомнены.
- **4.7.4.** Комиссия: включить → прогон → результат изменился → отключить.
- **4.7.5.** Объём: изменить (%) → прогон → объём изменился → вернуть.
- **4.7.6.** Индикаторы: изменить параметры → прогон → кол-во позиций изменилось → вернуть.

**BotTabScreener:**
- **4.7.7.** Созданы 2 робота-скринера.
- **4.7.8.** Настроен скринер.
- **4.7.9.** Базовый прогон: завершился, роботы реально торговали (`trades > 0`).

### 4.8. Отчёты (Report)

- **4.8.1.** Все 8 разделов отчёта присутствуют, `robot_results` и `positions` валидны.

### 4.9. BotTabPair (Pair)

- **4.9.0.** Эксперимент B (26.11.2026, вне стенда, драйвер `GC-m24-liveui-B`/`-B2`, логи в
  `Artifacts\Tests\FEATURE-0141\stands\`): живой прогон пары `BotTabPair` в UI `-tester` на фича-бинаре
  5af758ad5 с рабочим MCP-set и `Regime=On` — подписка плечей не поднялась, та же Message38 (12:53:54),
  `sources` без плечей, `tester_start` отвергнут (regime→Pause, progress 0). Разрыв движковый
  (не headless-артефакт), см. `CONTEXT_PAIRS_AND_FUTURES.md`.

- **4.9.1.** Фикстуры `Engine\*.txt` поднимают пару 7 (SBER|VTBR, GAZP|TATN); `bot_get_config_tab_pair`
  не падает при незагруженных плечах (`FixtureBootstrap`).
- **4.9.2.** Живой MCP-set до `tester_start`: режимы, Contract, `correlation_look_back`, `events_is_on`
  на обоих плечах, `Regime=On` (`McpSet`).
- **4.9.3.** A-5: до `tester_start` `sources` обеих пар непустые (`SourcesBeforeStart`).
- **4.9.4.** После рестарта портфель Tester форсирован в GodMode у всех плеч (`GodModeForced`);
  `get` после рестарта стабилен (`RestartStable`).
- **4.9.5.** Прогон на TesterSBER+Tester10Liq: `trades > 0` (`RunTrades`), `CorrelationChangeEvent`
  атрибутирован каждой паре (`CorrelationEventsPerPair`), журнал пары непустой (`JournalNonEmpty`).
- **4.9.6.** A-7 ловушка пустого потока: фикстура `events_is_on=false` даёт тройку нулей
  (свечи/события/журнал) при `trades=0` — маркер `EMPTY-STREAM-TRAP` (`NegativeD4`).

### 4.10. Фандинг (Funding)

На временных сетах `McpFunding{Moex|Binance|Bybit}` (перпы, Min30, ноябрь 2026), робот `SmaTrendSample`.
Проверяет, что тестер применяет фандинг из локальной базы `Wiki/Funding`.

- **4.10.1.** Round-trip настроек `tester_funding_get_config`/`set_config` (флаги трёх бирж + таймзоны `UTC`/`Russian Standard Time`) с восстановлением исходных значений.
- **4.10.2.** Невалидная таймзона отклоняется ошибкой.
- **4.10.3.** E2E начисление по трём биржам: скачать фандинг (`wiki_funding_download_start` Range) и свечи перпа через OsData, включить фандинг биржи, прогнать тестер, проверить `tester_funding_get_records` и `type: "funding"` в `cash_flows` (суммы и время сходятся с settled-событиями базы), вернуть настройки.

Факт (16.12.2026): начисления подтверждены на всех трёх биржах, но за два прогона из-за гео-блокировок — без VPN MOEX+Bybit PASS (Binance FAIL: архив `BinanceData` недоступен), с VPN Binance+Bybit PASS (MOEX FAIL: ISS режется). Логика начисления проверена на всех трёх биржах.

## 5. Как запускать

```bash
dotnet run -- [--module/-m NAME] [--set TesterSBER] [--port 6500] [--api-key KEY] [--timeout 60] [--no-wait] [--transport v1|v2]
```

- `--module/-m` — фильтр модулей (имя или номер, через запятую). Без флага — все 10 модулей разом.
- `--set` — имя сета данных (по умолчанию `TesterSBER`).
- `--port` / `--api-key` — MCP OsEngine (по умолчанию `6500` / `osengine-mcp-default-key`).
- `--timeout` — таймаут ожидания MCP после запуска OsEngine (сек).
- `--no-wait` — неинтерактивный режим (не спрашивать секреты).
- `--transport v1|v2` — транспорт MCP (по умолчанию v2, Streamable HTTP).

Пример — один модуль:

```bash
dotnet run -- -m Simple --set TesterSBER
```

## 6. Что на выходе

Во время прогона — построчно `[Module N] ...` + `Status: PASS/FAIL - ...`. В конце — сводка:

```
--- Module Summary ---
Simple: 7/7 passed
...

Total: 46/46 passed in 861.5s

--- Protocol Violations ---
none
```

- `Total: X/Y passed` — главный итог; при `> 0` failed стенд завершается с **ненулевым кодом выхода**.
- `--- Protocol Violations ---` — отклонения от протокола MCP (заголовки/JSON-RPC/статус-коды), не считаются фейлом.
- Вывод дублируется в консоль + лог-файл `ostester-test-stand-yyyyMMdd-HHmmss.log` рядом с `.exe`.

## 7. Длительность

| Модуль | Ориентир |
|---|---|
| Data | ~3 мин (качает 3 бумаги тиков + 3 бумаги стаканов) |
| Cleanup | ~10 с |
| Simple | ~1.5 мин |
| Screener | ~1.5 мин |
| Settings | ~1 мин |
| TickAllCandleState | ~2.5 мин |
| MarketDepthAllCandleState | ~7 мин |
| Report | ~5 с |

Основное время — прогон тестера на длинном периоде и скачивание данных, а не сами проверки.

## 8. Примечания

- Стенд работает через MCP OsEngine (`tester_*`, `bot_*`, `bot_journal_*`, `terminal_*`) —
  тот же путь, что и у внешних агентов. Разница: проверки детерминированы и закодированы.
- Штатные роботы: `SmaTrendSample` (BotTabSimple), `SmaScreener` (BotTabScreener), `GridBollinger` (сетка).
- Сеты готовит сам стенд (модуль 1, `DataPreparation`): свечи `TesterSBER`/`Tester10Liq`, тики `TesterTicks`,
  стаканы `TesterDepth`. Недостающий сет качается автоматически.
- Начисления: инструмент `tester_charges_set_config { dividends_is_on, taxes_is_on, margin_regime }`
  (добавлен в MCP OsEngine) включает/выключает дивиденды, налоги и маржу. Маржа также зависит от
  `portfolio_calculation_enabled` (`tester_portfolio_set_config`).
- Ключи/токены — в `test-secrets.json` (не в git), по образцу `McpApi.TestStand`/`OsData.TestStand`.
