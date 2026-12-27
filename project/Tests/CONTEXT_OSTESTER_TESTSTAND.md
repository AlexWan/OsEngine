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

- **4.10.1.** Round-trip настроек `tester_funding_get_config`/`set_config` (флаги трёх бирж + таймзоны `UTC`/`Russian Standard Time`) с восстановлением исходных значений через `finally` и контрольным перечитыванием.
- **4.10.2.** Невалидная таймзона, неправильный тип флага и неизвестное поле `tester_funding_set_config` отклоняются; mixed payload с ошибкой не меняет ни одну из шести настроек. Исходные значения восстанавливаются через `finally` с контрольным перечитыванием.
- **4.10.3.** Smoke/интеграционные E2E по трём биржам: скачать фандинг (`wiki_funding_download_start` Range) и свечи перпа через OsData, явно включить только биржу кейса и её таймзону, прогнать тестер. `tester_funding_get_records` отклоняет неправильный тип и неизвестную непустую `exchange`; omitted/empty `exchange` по-прежнему означает отсутствие фильтра. `tester_funding_get_records` и `cash_flows` должны совпасть по количеству и сумме; каждая выданная запись сверяется с settled-событием базы по времени, ставке, доступной цене и формуле суммы. Полнота начисления всех возможных событий за весь прогон этим smoke не доказывается. Настройки восстанавливаются локально после каждого кейса.
- **4.10.4.** Robot smoke `FundingHistoryScreener` на Bybit: денежный фандинг отключён, чтобы synthetic positions не попадали в счётчик; требуется `trades > 0`. Проверки логов «без ошибок» тест не заявляет.

Факт (21.12.2026): targeted Bybit-прогон после усиления config/get_records-валидации — **4/4 V1**; начисления ранее подтверждены на всех трёх биржах. Из-за гео-блокировок полный набор запускался раздельно: без VPN MOEX+Bybit PASS (Binance FAIL: архив `BinanceData` недоступен), с VPN Binance+Bybit PASS (MOEX FAIL: ISS режется). Логика начисления проверена на всех трёх биржах.

Факт (24.12.2026, после performance-правок): `Funding` с `OSENGINE_FUNDING_TEST_EXCHANGE=MOEX` при VPN off — **5/5** (304,7 с), с `Bybit` — **5/5** (306,9 с); protocol violations нет. Config-проверки и smoke-роботы входят в оба запуска. `FundingAccrual` ищет окно событий бинарным поиском в UTC и кэширует `TimeZoneInfo`; суммы и записи сверены тестом с settled-базой.

### 4.12. FundingSpreadCapture (Tester)

На временном сете `McpFundingSpreadBybit` проверяется одиночная spot-нога с `Futures mode=Off`, `Spot mode=OnlyLong`: вход в окне funding и выход через одну после-событийную свечу. Торговая логика вызывается только из `CandleFinishedEvent`; новый вход разрешён после совпадения `TimeStart` последних завершённых свечей futures/spot. Денежный funding отключён, чтобы synthetic позиции не влияли на счётчик сделок. Модуль запускается отдельно: `--module FundingSpreadCapture`.

Особенность Tester/Optimizer (записано 24.12.2026): свечной поток отдаёт свечу в её `TimeStart` и сразу считает её завершённой, а market-заявка, созданная на этой свече, исполняется на следующей (`order.TimeCreate >= lastCandle.TimeStart`). Поэтому `Exit candles after funding = 1` при фандинге в 16:00 на `Min15` означает: свеча с `TimeStart == 16:00` не должна считаться завершённой в момент 16:00 (`TimeStart < serverTimeUtc`), иначе робот отправлял закрытие ровно в момент фандинга, позиция переходила в `Closing` до `CheckFunding(16:00)` и начисление пропускалось. После исправления решение на закрытие принимается в 16:15, а исполнение в журнале — на следующей свече 16:30; в реале решение и исполнение происходят в 16:15. Поэтому `FundingMoexSourcesTester` с `Exit candles after funding = 2` удерживал позицию через `CheckFunding`, а smoke `FundingSpreadCapture` был зелёным при выключенном денежном фандинге — дефект `Exit candles after funding = 1` с включённым начислением этими тестами не покрывался.

Направления входа (записано 24.12.2026): если обе активные вкладки дают одинаковое направление, открывается только фьючерсная (фандинговая) нога, спот пропускается. Например, `Futures On + Spot OnlyLong` при отрицательном спреде (futures Buy, spot Buy) покупает только фьючерс; спот участвует, если его режим даёт противоположную сторону (`Spot On` или `Spot OnlyShort` для Sell). Противоположные направления открываются обе как хедж; одиночная нога при `Off` другой вкладки сохранена. Пропуск спота по этому правилу не считается ошибкой второй ноги в `Check second leg`.

Производительность (24.12.2026): выход считает свечи с конца списка с ранним выходом при достижении `Exit candles after funding` и кэширует `TimeZoneInfo`; начисления `FundingAccrual` ищут окно событий бинарным поиском в UTC. Суммы и записи не менялись.

Фактический targeted-результат (24.12.2026): **1/1**, `trades=89`.

### 4.13. FundingSpreadCaptureOptimizer

Тот же цикл одиночной spot-ноги в Оптимизаторе. Проверяется `positions_count > 0`. Модуль запускается отдельно: `--module FundingSpreadCaptureOptimizer`.

Изоляция теста: модуль ожидает один отчёт Оптимизатора (`iteration_count=1`). Если в локальном `Engine/FundingSpreadCapture_StandartOptimizerParametersOnOff.txt` включена оптимизация параметра (например `Exit candles after funding`), тест получит несколько отчётов; перед targeted-прогоном OnOff временно сбрасывается и восстанавливается после.

Фактический targeted-результат (24.12.2026): **1/1**, `positions_count=89` (87,8 с).

### 4.14. FundingMoexSourcesTester

Два независимых кейса проверяют свечи `Finam` (`SBERF202409` → settled `SBERF`) и `TDataHistory` (`CNYRUBF`) с funding `MOEX`. Используется локальная база реальных settled-событий, ранее скачанных через `MoexDataServer`; если нужной истории нет, выполняется Range-скачивание. Для каждого источника заново создаются сеты `McpFundingMoexFinam`/`McpFundingMoexTData`; `data_set_settings_get` должен подтвердить ожидаемые `source` и `source_name`. В `FundingSpreadCapture` используется `Funding exchange=Auto`, одиночная нога `OnlyLong`, обязателен `trades > 0`. Выход через две после-событийные свечи удерживает позицию до `CheckFunding`, который Tester вызывает после обработки ордеров. После прогона каждая запись `tester_funding_get_records` сверяется с MOEX settled-событием по времени, `swap_rate`, доступной цене, направлению, объёму и сумме; количество и сумма также сверяются с `cash_flows`. Модуль запускается отдельно: `--module FundingMoexSourcesTester`.

Фактический targeted-результат (24.12.2026, VPN выключен): **2/2** (225,0 с). Finam: 20 записей, `filtered_sum=-2.83435`; TDataHistory: 20 записей, `filtered_sum=-0.12843`. Protocol violations нет.

### 4.15. FundingMoexSourcesOptimizer

Те же Finam/TDataHistory-сеты и Auto-сопоставление проверяются в Оптимизаторе. Для каждого источника выполняются прогоны funding OFF/ON. `positions_count` включает synthetic `*_funding` позиции: их добавленное количество должно равняться числу settled-событий, а разница `total_profit` ON/OFF должна точно совпасть с ожидаемой MOEX-суммой для одиночной long-ноги объёмом 1. Модуль запускается отдельно: `--module FundingMoexSourcesOptimizer`.

Как и в 4.13, при включённом `FundingSpreadCapture_StandartOptimizerParametersOnOff.txt` тест получает лишние отчёты; OnOff временно сбрасывается и восстанавливается после прогона.

Фактический targeted-результат (24.12.2026): **2/2** (201,3 с). Finam: `20+20 funding`, OFF `-1.66`, ON `-4.49435`, дельта `-2.83435`; TDataHistory: `20+20 funding`, OFF `-0.070`, ON `-0.19843`, дельта `-0.12843`. Protocol violations нет.

Для модулей 14 и 15 переменная `OSENGINE_FUNDING_SOURCE=Finam|TDataHistory` ограничивает запуск одним источником. Недоступность сети или отсутствие свечей фиксируется как failed, а не как пропущенная успешная проверка.

### 4.11. Parity Тестера и Оптимизатора (FundingParity)

Модуль 11 последовательно перезапускает OsEngine в `-testerlight` и `-optimizer` и для каждой биржи MOEX/Bybit/Binance выполняет четыре прогона на одном подготовленном сете: Tester OFF/ON и Optimizer OFF/ON. Условия одинаковые: ноябрь 2026, Min30, `SmaTrendSample`, `Sma length=20`, фиксированный объём `Contracts=1`, стартовый депозит 1 000 000, комиссия None, нулевые проскальзывания, Touch, остальные начисления выключены. Фиксированный объём отделяет parity фандинга от различий динамического sizing по стоимости портфеля.

Одна итоговая проверка на биржу (`funding_parity_moex/bybit/binance`) требует:

- непустой `tester_funding_get_records`;
- совпадения количества и точной суммы synthetic `*_funding` позиций с `filtered_count`/`filtered_sum`;
- неизменности обычных позиций Тестера между OFF и ON;
- совпадения базовой прибыли OFF и итоговой прибыли ON у Тестера и Оптимизатора;
- совпадения funding-дельты Оптимизатора с ожидаемым эффектом `filtered_sum`.

Публичные `profit_abs`/`total_profit` округлены движком до шести знаков. Поэтому ожидаемые значения отчётов вычисляются из необработанных `positions[].profit_abs` Тестера с тем же округлением; числовой допуск для реального расхождения не используется. Перед восстановлением источника данных вызывается `tester_stop`; настройки и файлы роботов восстанавливаются через `finally`.

Факт (21.12.2026): после исправления все три биржи — **1/1 V1** в раздельных запусках с требуемым состоянием VPN:

- MOEX: OFF `-0.039`, ON `-0.0338`, дельта `0.0052`, 1 запись;
- Bybit: OFF `4627.7`, ON `4654.298170`, дельта `26.598170`, 35 записей, точный `filtered_sum=26.598170340`;
- Binance: OFF `3572.3`, ON `3613.804430`, дельта `41.504430`, 34 записи, точный `filtered_sum=41.5044299202942636`.

Первый Binance-запуск выявил реальный дефект: Оптимизатор вызывал `CheckFunding(_serverTime)` и пропускал четыре события с миллисекундами, если `_serverTime` отставало от часов прогона и позиция успевала закрыться. Исправлено на `CheckFunding(TimeNow)`, как в Тестере. После однострочного исправления Binance прошёл, а повторные MOEX/Bybit подтвердили неизменность прежних результатов.

После fast-forward на `b20a33879` полный OsTester V2 дал `FundingParity 1/3`: Bybit PASS; MOEX упал только на восстановлении источника данных до явного `tester_stop`; Binance не подготовил архив свечей. После исправления cleanup targeted MOEX V2 — **1/1** с прежними OFF/ON и суммой. Bybit V2 — **1/1** в полном прогоне. Binance V2 повторно остаётся заблокирован на загрузке данных; нового parity-результата после обновления для него нет.

Повторно targeted MOEX (24.12.2026, VPN выключен): **1/1** (123,5 с), Tester OFF `-0.039`, ON `-0.0338`, delta `0.0052`, Optimizer OFF `-0.039`, ON `-0.0338`, delta `0.0052`, expected `0.0052`, records=1.

## 5. Как запускать

```bash
dotnet run -- [--module/-m NAME] [--set TesterSBER] [--port 6500] [--api-key KEY] [--timeout 60] [--no-wait] [--transport v1|v2]
```

- `--module/-m` — фильтр модулей (имя или номер, через запятую). Без флага — все 15 модулей разом.
- Для модулей 10 и 11 переменная окружения `OSENGINE_FUNDING_TEST_EXCHANGE=MOEX|Bybit|Binance` ограничивает funding E2E/parity одной биржей. В модуле 10 config-проверки и robot smoke Bybit выполняются всегда. Без переменной запускаются все три биржи. MOEX проверять без VPN, Binance — с VPN, Bybit — в любом состоянии VPN.
- Пример отдельного parity-запуска: `OsEngine.OsTester.TestStand.exe --module FundingParity --transport v1`. Модуль 11 сам переключает режимы Tester/Optimizer и завершается с остановкой дочернего OsEngine.
- `--set` — имя сета данных (по умолчанию `TesterSBER`).
- `--port` / `--api-key` — MCP OsEngine (по умолчанию `6500` / `osengine-mcp-default-key`).
- `--timeout` — таймаут ожидания MCP после запуска OsEngine (сек).
- `--no-wait` — неинтерактивный режим (не спрашивать секреты).
- `--transport v1|v2` — транспорт MCP (по умолчанию v2, Streamable HTTP).
- При ручном запуске Tester/Optimizer из UI или через MCP доступен опциональный флажок `StrictSpecs` / параметр `strict_specs: true` (по умолчанию выключен): при неполной спецификации в `SecuritiesSettings.txt` запуск блокируется и возвращается список проблемных бумаг/полей (см. `project/CONTEXT_MCP_V2.md`).


Пример — один модуль:

```bash
dotnet run -- -m Simple --set TesterSBER
```

## 6. Что на выходе

Во время прогона — построчно `[Module N] ...` + `Status: PASS/FAIL - ...`. В конце — схема сводки (не результат конкретного запуска):

```
--- Module Summary ---
Simple: X/X passed
...

Total: X/Y passed in <time>

--- Protocol Violations ---
none
```

Фактический полный V2/V1 до последних правок (24.12.2026): **58/65** оба, protocol violations нет. Воспроизводимые не-фандинговые падения: `MarketDepthAllCandleState` 5/9 (таймаут `TesterDepth`) и `Pair` 2/3 (известный пустой `sources` в `bot_get_sources`). Binance-кейсы `Funding` и `FundingParity` при VPN off падают из-за недоступного архива `BinanceData`, при VPN on MOEX режется — логика закрыта targeted-прогонами по биржам. Полный прогон после финальных performance-правок и обновления не перезапускался; актуальные targeted-результаты — в разделах 4.10–4.15.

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
| FundingParity | ~2 мин на одну биржу; четыре прогона + перезапуски, без учёта возможных сетевых задержек |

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
