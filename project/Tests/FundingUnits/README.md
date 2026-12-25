# Tests/FundingUnits — offline-юниты Funding Layer

Офлайн-тесты слоя фандинга. Без сети и без пользовательской базы. Storage/source/service-кейсы используют изолированный temp-каталог; тесты статического `WikiMaster` используют уникальные временные инструменты в `Wiki/Funding` каталога тестового вывода с очисткой файлов и кэша.
Ссылаются на собранный `OsEngine.dll` (`..\..\OsEngine\bin\Debug`).

## Сборка и запуск

```bash
# пересобрать движок (новый код FundingLayer попадает в OsEngine.dll)
dotnet build OsEngine/OsEngine.csproj

# собрать и запустить юниты
dotnet build Tests/FundingUnits/OsEngine.FundingUnits.csproj
Tests/FundingUnits/bin/Debug/OsEngine.FundingUnits.exe
```

Выход: `0` — все кейсы зелёные; `1` — расхождение; `2` — fatal/preflight.

## Покрытие (по файлам)

| Файл | Что проверяет |
|---|---|
| `Program.cs` | storage: round-trip трёх бирж, изоляция трёх папок, атомарная запись, ноль vs отсутствие, битый файл не ломает другие биржи, кэш + сброс, санитизация имени; резолвер биржи: `.txt`, Finam perpetual alias `F202409 → F`, `Settings.txt` (MoexDataServer/Finam/TData/Bybit/Binance спот+перп), hint, российские торговые коннекторы с общим классом `Futures`, HTX-negative case, кэш + `Reset` |
| `DownloadCases.cs` | источники через FakeTransport: MOEX (`SWAPRATE`+`SETTLEPRICE`→`FundingRate`, MSK→UTC, сериализация + дозаполнение `FundingRate`, отсутствие `LotVolume`, Current Indicative→%, пагинация истории по `history.cursor` страницами по 100 строк), Bybit (без mark, Current→% + Next/Interval), Binance (markPrice+rateType, Current→% + Next); списки бессрочных фьючерсов (`FundingInstrumentSource`); сервис Full/Range (перезапись + защита при 0 событий) и Incremental (водяной знак − 7 дней, слияние); `FundingTimeZoneHelper` |
| `CalculatorCases.cs` | golden-юниты калькуляторов: Long/Short × Positive/Negative/Zero (Linear и MOEX, без лотов); тождество `ProfitPortfolioAbs` синтетической позиции `*_funding` сумме начисления (Вариант А) |
| `MasterAndCacheCases.cs` | общий кэш сторов между экземплярами (UI/акруэл/робот/MCP видят одни данные); `FundingUpdateMaster` (старт/повтор/отмена/штатное завершение, прогресс, `FinishedEvent`) |
| `McpCases.cs` | вики-провайдер `WikiFundingApi` (`wiki_funding_*`): схемы инструментов, статус базы, история (включая фильтры `date_from`/`date_to` и `limit` при обратном сборе хвоста), список инструментов, закачка через `FakeTransport` (включая case-insensitive `mode`, неизвестный режим, reversed Range и неправильные типы полей); `WikiMaster.GetFundingHistory` |
| `AutoUpdateCases.cs` | `FundingAutoUpdateMaster` (BuildRequests по каждой бирже отдельно, конфиг + персистенция `autoupdate.json` с секциями `moex`/`bybit`/`binance`, RunOnce через `FakeTransport`, сохранение Current/Next/Previous, robot-заявки с независимым Off, минимальным активным интервалом, несколькими биржами одного робота и очисткой устаревших заявок); `WikiMaster.GetFundingAverageRate` (прямой расчёт по store без MCP/DTO: среднее, недостаток данных, regression-хвосты `null`/`Special` с расширением окна истории); `WikiMaster.GetFundingTimes` (бинарный поиск по отсортированным событиям) и Real-only Current (Real vs historical `asOf`) |
| `MonitorThemeCases.cs` | `FundingWikiMonitor`: тематические ForeColor/BackColor строк и ячеек, форматирование Current/Last/Average в процентах до 6 знаков, buffered-перерисовка всех строк независимо от limiter и разделение одинаковых имён с разных бирж |
| `SpreadCaptureCases.cs` | `FundingSpreadCapture`: каркас и параметры, спред и направления, правило пары (`ShouldSkipSpotLeg`: при одинаковом направлении остаётся фьючерсная нога, спот пропускается; противоположные — хедж; одиночная нога при `Off`), sync-gate по `TimeStart` последних завершённых свечей (null/empty/mismatch/match), exposure/hedge deviation, VolumeStep, second-leg timeout, Real-only Current filter с freshness по LastWriteTimeUtc, восстановление `_fundingTimeUtc`, после-событийные свечи (обратный скан с ранним выходом; учитываются только завершённые: `TimeStart >= funding` и `TimeStart < serverTimeUtc`, чтобы свеча тестера с `TimeStart == serverTimeUtc` не закрывала позицию в момент фандинга; кэш `TimeZoneInfo`) и Max holding |

Фактический результат: **249/249** (проверено 24.12.2026), включая regression `SBERF202409.txt → SBERF` для Finam MOEX perpetual, правило пары `FSC11b` (при одинаковом направлении остаётся фьючерс, спот пропускается), sync-gate последних завершённых свечей `FSC25–26` и пагинацию MOEX-истории страницами по 100 строк (`M12`).

Дополнительные E2E OsTester (24.12.2026): `FundingSpreadCapture` Tester **1/1**, Optimizer **1/1**; `FundingMoexSourcesTester`: **2/2** и `FundingMoexSourcesOptimizer`: **2/2** (Finam и TDataHistory, по 20 сверенных MOEX-начислений и точные funding-дельты). `Funding` (Tester, Bybit или MOEX) — **5/5**; `FundingParity` (MOEX) — **1/1** (delta `0.0052`, records=1). MCP targeted: `WikiFunding` V1/V2 — **10/10**, `Optimizer` V1/V2 с `OSENGINE_FUNDING_TEST_EXCHANGE=Binance` — **22/22**.

### Производительность (24.12.2026)

Устранены четыре тяжёлых пути без изменения сумм и записей:
- `FundingAccrual`: окно событий ищется бинарным поиском в UTC (`positionOpenUtc..currentServerTimeUtc`) вместо линейного прохода с начала списка; `TimeZoneInfo` кэшируется, `eventLocal` считается только для событий из окна;
- `WikiMaster.GetFundingTimes`: бинарный поиск по уже отсортированным `file.Events` без копирования и `Sort()` на каждый вызов;
- `FundingSpreadCapture.CloseForFundingCandles`: обратный проход по свечам с ранним выходом при достижении `Exit candles after funding` вместо пересборки всего списка `CandlesFinishedOnly`; кэш `TimeZoneInfo`;
- `WikiMaster.GetFundingAverageRate` и `WikiFundingApi.GetHistory`: прямой расчёт средней по store и обратный сбор последних `limit` событий без построения DTO по всей истории (используется `FundingHistoryScreener` и `FundingWikiMonitor`).

`FundingAccrual` проверяется сквозными Tester/Optimizer E2E. Изолированного offline harness для журнала и fake open/close нет; при конкретном воспроизведённом дефекте `Process()` или `Reset()` добавляется targeted in-process кейс под него.

## Конвенции тестов

- Storage/source/service-кейсы используют изолированный под-каталог temp (`NewDownloadRoot`, `_tempRoot/<case>`).
- `TestWikiMasterFunding()` и `TestWikiMasterAverageRate()` используют уникальные GUID-имена в `AppDomain.CurrentDomain.BaseDirectory/Wiki/Funding`, поскольку статический `WikiMaster` не принимает temp-root. В `finally` удаляются только собственные файлы и очищается общий кэш стора.
- `FakeTransport` регистрирует ответы по подстроке URL и записывает все запрошенные URL.
- При чтении из `*FundingStore` после записи через `FundingUpdateService` вызывать `store.ClearCache()`, чтобы не получить старую версию из кэша тестового стора.
- Сравнение `decimal` и `DateTimeOffset` — точное (`==`), JSON пишется/читается в инвариантной культуре.
