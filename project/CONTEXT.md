# OsEngine — Контекст разработки

> Карта проекта. Агентам — сначала [`AGENTS.md`](AGENTS.md).

## Метаданные

| Параметр | Значение |
|----------|----------|
| **Платформа** | .NET 10 (`net10.0-windows`), WPF Desktop |
| **Язык** | C# |
| **Репозиторий** | https://github.com/AlexWan/OsEngine |
| **Сборка** | `dotnet build OsEngine/OsEngine.csproj` (всё решение — `dotnet build OsEngine.sln`) |
| **Исполняемый файл** | `OsEngine/bin/Debug/OsEngine.exe` |
| **Стартер** | `OsEngine/bin/Debug/osEngineStarter.exe` |
| **MCP (V2, рекомендуемый)** | `http://localhost:6500/api/v2/mcp` (Streamable HTTP) |
| **MCP (V1, легаси)** | `http://localhost:6500/api/v1/mcp` |
| **SSE (V1, легаси)** | `http://localhost:6500/api/v1/events` (в V2 события — через `GET /api/v2/mcp`) |
| **Тестовые стенды** | `Tests/McpTestStand/` (MCP API) · `Tests/OsDataTestStand/` (OsData) · `Tests/OsTesterTestStand/` (тестер) · `Tests/ClusteringTestStand/` (кластеризация) · `Tests/IndicatorMarketDepthTestStand/` (стаканные индикаторы) |

## Что читать под задачу

| Задача | Файлы |
|--------|-------|
| Архитектура роботов | `CONTEXT_ROBOTS_ARCHITECTURE.md` |
| Робот / скринер | `CONTEXT_ROBOTS_ARCHITECTURE.md` + `CONTEXT_ROBOTS.md` |
| Секторальные роботы (SectorsSet) | `CONTEXT_SECTORS_SET.md` |
| Индикатор | `CONTEXT_ROBOTS_ARCHITECTURE.md` + `CONTEXT_INDICATORS.md` |
| Стаканный / тиковый индикатор | `CONTEXT_ROBOTS_ARCHITECTURE.md` + `CONTEXT_INDICATORS_MARKET_DEPTH.md` |
| Описания стаканных/тиковых индикаторов | `CONTEXT_INDICATORS_MARKET_DEPTH_DESCRIPTIONS.md` |
| HFT-робот на стаканных/лентовых индикаторах | `CONTEXT_ROBOTS_MARKET_DEPTH.md` + `CONTEXT_ROBOTS_MARKET_DEPTH_DESCRIPTIONS.md` |
| Индекс / спред | `CONTEXT_ROBOTS_ARCHITECTURE.md` + `CONTEXT_INDEX_AND_SPREAD.md` |
| Пары / фьючерсы | `CONTEXT_ROBOTS_ARCHITECTURE.md` + `CONTEXT_PAIRS_AND_FUTURES.md` |
| Сетки / MM | `CONTEXT_ROBOTS_ARCHITECTURE.md` + `CONTEXT_GRIDS.md` |
| HFT / стакан | `CONTEXT_ROBOTS_ARCHITECTURE.md` + `CONTEXT_HIGH_FREQUENCY.md` |
| Стопы / риск | `CONTEXT_ROBOTS_ARCHITECTURE.md` + `CONTEXT_POSITIONS_AND_RISK.md` |
| Мониторы | `CONTEXT_ROBOTS_ARCHITECTURE.md` + `CONTEXT_MONITORS.md` |
| Code style | `CONTEXT_CODING_GUIDELINES.md` |
| Коннекторы | `CONTEXT_CONNECTORS.md` |
| MCP API (V2, рекомендуемая) | `CONTEXT_MCP_V2.md` |
| MCP API (V1, легаси) | `CONTEXT_MCP_V1.md` |
| Сценарии MCP (V2) | `CONTEXT_MCP_SCENARIO_V2.md` |
| Сценарии MCP (V1, легаси) | `CONTEXT_MCP_SCENARIO_V1.md` |
| Тестовый стенд MCP API | `Tests/CONTEXT_MCP_TESTSTAND.md` |
| Тестовый стенд OsData | `Tests/CONTEXT_OSDATA_TESTSTAND.md` |
| Тестовый стенд тестера | `Tests/CONTEXT_OSTESTER_TESTSTAND.md` |
| Тестовый стенд кластеризации | `Tests/CONTEXT_CLUSTERING_TESTSTAND.md` |
| Тестовый стенд стаканных индикаторов | `Tests/CONTEXT_INDICATOR_MARKET_DEPTH_TESTSTAND.md` |
| Защита / пароли / блокировка | `CONTEXT_SECURITY.md` |
| Дорожная карта MCP | `TempContext/CONTEXT_MCP_API_DEVELOPMENT.md` |
| Дивиденды в роботах | `Tests/CONTEXT_DIVIDENDS_UPDATER.md` |
| Фандинг (Wiki/Funding, MCP, автообновление) | `CONTEXT_MCP_V2.md` · `Tests/FundingUnits/README.md` |
| Синтетические облигации | `CONTEXT_SYNTHETIC_BOND.md` |
| Ребалансировщик | `CONTEXT_REBALANCER.md` |
| Аллокация капитала / кластеризация ботов (HRP) | `CONTEXT_CAPITAL_ALLOCATION.md` |
| Темы / цвета / оформление | `CONTEXT_THEMES.md` |
| Удалённые серверы (VPS/VDS) | `CONTEXT_VPS_VDS.md` |
| Экранирование в носителях сериализации | `CONTEXT_ESCAPING.md` |
| Промпты | `CONTEXT_PROMPTS_ROBOTS.md`, `CONTEXT_PROMPTS_INDICATORS.md` |

## Ключевые файлы

```
OsEngine/
  MainWindow.xaml.cs                    # Главное окно и MCP-хост
  MCP/McpMaster.cs                      # Маршрутизатор MCP
  MCP/Modules/OsDataApi.cs              # data_*
  OsData/OsDataMaster.cs                # Сеты данных
  OsData/OsDataSet.cs                   # Один сет
  OsTrader/Panels/Tab/BotPanel.cs       # Базовый робот
  OsTrader/Panels/Tab/BotTabSimple.cs   # Простой таб
  Market/                               # Коннекторы
  Entity/                               # Сущности
  Logging/                              # Логирование
```

## Сборка и запуск

```bash
# Сборка основного проекта (обычный случай)
dotnet build OsEngine/OsEngine.csproj

# Полная сборка решения — только если тронуты Tests/* или перед релизом
dotnet build OsEngine.sln

# Корректный запуск (из папки exe)
cd OsEngine/bin/Debug
./osEngineStarter.exe -data

# Тестовые стенды
cd Tests/McpTestStand/OsEngine.McpApi.TestStand/bin/Debug/net10.0
./OsEngine.McpApi.TestStand.exe

cd Tests/OsTesterTestStand/OsEngine.OsTester.TestStand/bin/Debug/net10.0
./OsEngine.OsTester.TestStand.exe

cd Tests/ClusteringTestStand/OsEngine.Clustering.TestStand/bin/Debug/net10.0
./OsEngine.Clustering.TestStand.exe

cd Tests/IndicatorMarketDepthTestStand/OsEngine.IndicatorMarketDepth.TestStand/bin/Debug/net10.0
./OsEngine.IndicatorMarketDepth.TestStand.exe --indicator OrderBookImbalance
```

**Важно:** перед `dotnet build` завершить `OsEngine.exe`, иначе файл заблокирован.

## Ссылки

[CONTEXT_ROBOTS_ARCHITECTURE.md](CONTEXT_ROBOTS_ARCHITECTURE.md) · [CONTEXT_ROBOTS.md](CONTEXT_ROBOTS.md) · [CONTEXT_SECTORS_SET.md](CONTEXT_SECTORS_SET.md) · [CONTEXT_INDICATORS.md](CONTEXT_INDICATORS.md) · [CONTEXT_INDICATORS_MARKET_DEPTH.md](CONTEXT_INDICATORS_MARKET_DEPTH.md) · [CONTEXT_INDICATORS_MARKET_DEPTH_DESCRIPTIONS.md](CONTEXT_INDICATORS_MARKET_DEPTH_DESCRIPTIONS.md) · [CONTEXT_ROBOTS_MARKET_DEPTH.md](CONTEXT_ROBOTS_MARKET_DEPTH.md) · [CONTEXT_ROBOTS_MARKET_DEPTH_DESCRIPTIONS.md](CONTEXT_ROBOTS_MARKET_DEPTH_DESCRIPTIONS.md) · [CONTEXT_DIVIDENDS_UPDATER.md](Tests/CONTEXT_DIVIDENDS_UPDATER.md) · [CONTEXT_SYNTHETIC_BOND.md](CONTEXT_SYNTHETIC_BOND.md) · [CONTEXT_REBALANCER.md](CONTEXT_REBALANCER.md) · [CONTEXT_RISK_PARITY.md](CONTEXT_RISK_PARITY.md) · [CONTEXT_THEMES.md](CONTEXT_THEMES.md) · [CONTEXT_VPS_VDS.md](CONTEXT_VPS_VDS.md) · [CONTEXT_CODING_GUIDELINES.md](CONTEXT_CODING_GUIDELINES.md) · [CONTEXT_CONNECTORS.md](CONTEXT_CONNECTORS.md) · [CONTEXT_MCP_V2.md](CONTEXT_MCP_V2.md) · [CONTEXT_MCP_V1.md](CONTEXT_MCP_V1.md) · [CONTEXT_MCP_SCENARIO_V2.md](CONTEXT_MCP_SCENARIO_V2.md) · [CONTEXT_MCP_SCENARIO_V1.md](CONTEXT_MCP_SCENARIO_V1.md) · [CONTEXT_MCP_TESTSTAND.md](Tests/CONTEXT_MCP_TESTSTAND.md) · [CONTEXT_OSDATA_TESTSTAND.md](Tests/CONTEXT_OSDATA_TESTSTAND.md) · [CONTEXT_OSTESTER_TESTSTAND.md](Tests/CONTEXT_OSTESTER_TESTSTAND.md) · [CONTEXT_CLUSTERING_TESTSTAND.md](Tests/CONTEXT_CLUSTERING_TESTSTAND.md) · [CONTEXT_INDICATOR_MARKET_DEPTH_TESTSTAND.md](Tests/CONTEXT_INDICATOR_MARKET_DEPTH_TESTSTAND.md) · [TempContext/CONTEXT_MCP_API_DEVELOPMENT.md](TempContext/CONTEXT_MCP_API_DEVELOPMENT.md)
