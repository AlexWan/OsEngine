# Tests/FundingUnits — offline-юниты Funding Layer

Офлайн-тесты слоя фандинга. Без сети, без пользовательской базы (изолированный temp-каталог).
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
| `Program.cs` | storage: round-trip трёх бирж, изоляция трёх папок, атомарная запись, ноль vs отсутствие, битый файл не ломает другие биржи, кэш + сброс, санитизация имени; резолвер биржи: `.txt`, `Settings.txt` (MoexDataServer/Finam/TData/Bybit/Binance спот+перп), hint, кэш + `Reset` |
| `DownloadCases.cs` | источники через FakeTransport: MOEX (`SWAPRATE`+`SETTLEPRICE`→`FundingRate`, MSK→UTC, сериализация + дозаполнение `FundingRate`, отсутствие `LotVolume`), Bybit (без mark), Binance (markPrice+rateType); списки бессрочных фьючерсов (`FundingInstrumentSource`); сервис Full/Range (перезапись + защита при 0 событий) и Incremental (водяной знак − 7 дней, слияние); `FundingTimeZoneHelper` |
| `CalculatorCases.cs` | golden-юниты калькуляторов: Long/Short × Positive/Negative/Zero (Linear и MOEX, без лотов); тождество `ProfitPortfolioAbs` синтетической позиции `*_funding` сумме начисления (Вариант А) |
| `MasterAndCacheCases.cs` | общий кэш сторов между экземплярами (UI/акруэл/робот/MCP видят одни данные); `FundingUpdateMaster` (старт/повтор/отмена/штатное завершение, прогресс, `FinishedEvent`) |
| `McpCases.cs` | вики-провайдер `WikiFundingApi` (`wiki_funding_*`): схемы инструментов, статус базы, история, список инструментов, закачка через `FakeTransport`; `WikiMaster.GetFundingHistory` |
| `AutoUpdateCases.cs` | `FundingAutoUpdateMaster` (BuildRequests по каждой бирже отдельно, конфиг + персистенция `autoupdate.json` с секциями `moex`/`bybit`/`binance`, RunOnce через `FakeTransport`); `WikiMaster.GetFundingAverageRate` (фильтры `null`/`Special`, среднее, недостаток данных) |

Целевой результат: **157/157** (по состоянию на момент написания).

## Конвенции тестов

- Каждый кейс использует изолированный под-каталог temp (`NewDownloadRoot`, `_tempRoot/<case>`).
- `FakeTransport` регистрирует ответы по подстроке URL и записывает все запрошенные URL.
- При чтении из `*FundingStore` после записи через `FundingUpdateService` вызывать `store.ClearCache()`, чтобы не получить старую версию из кэша тестового стора.
- Сравнение `decimal` и `DateTimeOffset` — точное (`==`), JSON пишется/читается в инвариантной культуре.
