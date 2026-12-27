/*
 * Your rights to use code governed by this license https://github.com/AlexWan/OsEngine/blob/master/LICENSE
 * Ваши права на использование кода регулируются данной лицензией http://o-s-a.net/doc/license_simple_engine.pdf
 */

using System;
using System.Collections.Generic;
using OsEngine.Entity;
using OsEngine.Logging;
using OsEngine.Market.FundingLayer.Binance;
using OsEngine.Market.FundingLayer.Bybit;
using OsEngine.Market.FundingLayer.Moex;
using OsEngine.Market.FundingLayer.Shared;
using OsEngine.OsTrader.Panels;
using OsEngine.OsTrader.Panels.Tab;
using OsEngine.OsTrader.Panels.Tab.Internal;

namespace OsEngine.Market.FundingLayer
{
    /// <summary>
    /// Shared funding accrual: iterates open positions, applies settled funding events
    /// via a synthetic <security>_funding position (like _divs, with funding-adjusted close price
    /// so ProfitPortfolioAbs equals the accrual) and one AddProfit per event.
    /// Общий акруэл фандинга: обходит открытые позиции, применяет итоговые события через
    /// синтетическую позицию <security>_funding (как _divs, цена закрытия скорректирована на фандинг,
    /// поэтому ProfitPortfolioAbs равен начислению) и один AddProfit на событие.
    /// </summary>
    public class FundingAccrual
    {
        private const string SpecialRateType = "Special";

        private readonly StartProgram _startProgram;

        private readonly FundingSettings _settings;

        private readonly MoexFundingStore _moexStore;

        private readonly BybitFundingStore _bybitStore;

        private readonly BinanceFundingStore _binanceStore;

        private readonly FundingSecurityResolver _resolver = new FundingSecurityResolver();

        private readonly Func<string> _getActiveSetDirectory;

        private readonly HashSet<string> _processedKeys = new HashSet<string>();

        private readonly HashSet<string> _warned = new HashSet<string>();

        private readonly FundingOptimizerSummary _summary = new FundingOptimizerSummary();

        private readonly List<FundingAccrualRecord> _records = new List<FundingAccrualRecord>();

        private readonly object _recordsLocker = new object();

        private static readonly Dictionary<string, TimeZoneInfo> _timeZoneCache =
            new Dictionary<string, TimeZoneInfo>(StringComparer.OrdinalIgnoreCase);

        private static readonly object _timeZoneCacheLocker = new object();

        private long _sequence;

        public event Action<string, LogMessageType> LogMessageEvent;

        public event Action RecordsChangedEvent;

        #region Constructors and state

        public FundingAccrual(string fundingRoot, FundingSettings settings, StartProgram startProgram,
            Func<string> getActiveSetDirectory = null)
        {
            _settings = settings;
            _startProgram = startProgram;
            _getActiveSetDirectory = getActiveSetDirectory;
            _moexStore = new MoexFundingStore(fundingRoot);
            _bybitStore = new BybitFundingStore(fundingRoot);
            _binanceStore = new BinanceFundingStore(fundingRoot);
            _resolver.LogMessageEvent += SendLog;
        }

        /// <summary>
        /// Clears run state: processed keys, warnings, records and cached set metadata. Called on a new run.
        /// Очищает состояние прогона: обработанные ключи, предупреждения, записи и кэш метаданных сета. Вызывается при новом прогоне.
        /// </summary>
        public void Reset()
        {
            _processedKeys.Clear();
            _warned.Clear();
            _resolver.Reset();
            _summary.FundingMoex = 0;
            _summary.FundingBybit = 0;
            _summary.FundingBinance = 0;

            lock (_recordsLocker)
            {
                _records.Clear();
                _sequence = 0;
            }

            if (RecordsChangedEvent != null)
            {
                RecordsChangedEvent();
            }
        }

        /// <summary>
        /// Returns the informational funding breakdown for this run.
        /// Возвращает информационную разбивку фандинга этого прогона.
        /// </summary>
        public FundingOptimizerSummary GetSummary()
        {
            return _summary;
        }

        /// <summary>
        /// Returns a thread-safe copy of all accrual records of this run.
        /// Возвращает потокобезопасную копию всех записей начислений этого прогона.
        /// </summary>
        public List<FundingAccrualRecord> GetRecordsSnapshot()
        {
            lock (_recordsLocker)
            {
                return new List<FundingAccrualRecord>(_records);
            }
        }

        #endregion

        #region Processing

        /// <summary>
        /// Processes funding for all open positions at the given time. addProfit applies the amount to the portfolio.
        /// Обрабатывает фандинг для всех открытых позиций на заданное время. addProfit применяет сумму к портфелю.
        /// </summary>
        public void Process(DateTime currentServerTime, List<BotPanel> bots, Action<decimal> addProfit)
        {
            if (bots == null)
            {
                return;
            }

            for (int i = 0; i < bots.Count; i++)
            {
                BotPanel bot = bots[i];

                if (bot == null)
                {
                    continue;
                }

                List<BotTabSimple> tabs = GetAllBotTabs(bot);

                for (int t = 0; tabs != null && t < tabs.Count; t++)
                {
                    BotTabSimple tab = tabs[t];

                    if (tab == null || tab.Security == null || tab.GetJournal() == null)
                    {
                        continue;
                    }

                    List<Position> positions = tab.PositionsOpenAll;

                    for (int p = 0; positions != null && p < positions.Count; p++)
                    {
                        Position position = positions[p];

                        if (position == null
                            || position.State != PositionStateType.Open
                            || string.IsNullOrWhiteSpace(position.SecurityName))
                        {
                            continue;
                        }

                        try
                        {
                            ProcessPosition(bot, tab, position, currentServerTime, addProfit);
                        }
                        catch (Exception error)
                        {
                            SendLog("FundingAccrual.ProcessPosition error for " + position.SecurityName + ": " + error, LogMessageType.Error);
                        }
                    }
                }
            }
        }

        private void ProcessPosition(BotPanel bot, BotTabSimple tab, Position position,
            DateTime currentServerTime, Action<decimal> addProfit)
        {
            string normalizedName = FundingSecurityResolver.NormalizeSecurityName(position.SecurityName);

            EnsureSetLoaded();

            IFundingExchangeHint hint = bot as IFundingExchangeHint;
            string hintMode = hint == null ? null : hint.FundingExchangeMode;

            ServerType serverType = tab.Connector == null ? ServerType.None : tab.Connector.ServerType;
            FundingExchange exchange = _resolver.ResolveExchange(tab.Security.NameClass, normalizedName, hintMode, serverType);

            if (exchange == FundingExchange.None)
            {
                WarnOnce("UnknownExchange", position.SecurityName + " (NameClass=" + tab.Security.NameClass + ")");
                return;
            }

            if (_settings.IsEnabled(exchange) == false)
            {
                return;
            }

            string timezoneId = _settings.GetTimeZoneId(exchange);

            switch (exchange)
            {
                case FundingExchange.Moex:
                    ProcessMoex(bot, tab, position, normalizedName, timezoneId, currentServerTime, addProfit);
                    break;

                case FundingExchange.Bybit:
                    ProcessBybit(bot, tab, position, normalizedName, timezoneId, currentServerTime, addProfit);
                    break;

                case FundingExchange.Binance:
                    ProcessBinance(bot, tab, position, normalizedName, timezoneId, currentServerTime, addProfit);
                    break;
            }
        }

        private void ProcessMoex(BotPanel bot, BotTabSimple tab, Position position, string normalizedName,
            string timezoneId, DateTime currentServerTime, Action<decimal> addProfit)
        {
            MoexFundingFile file = _moexStore.Load(normalizedName);

            if (file == null || file.Events.Count == 0)
            {
                WarnOnce("MoexDataServer", normalizedName);
                return;
            }

            decimal baseVolume = position.OpenVolume;

            TimeZoneInfo timeZone = GetTimeZone(timezoneId);
            DateTimeOffset positionOpenUtc = ConvertServerTimeToUtc(position.TimeOpen, timeZone);
            DateTimeOffset currentServerTimeUtc = ConvertServerTimeToUtc(currentServerTime, timeZone);
            int startIndex = FindFirstEventAtOrAfter(file.Events, e => e.EventTimeUtc, positionOpenUtc);
            int endIndex = FindFirstEventAfter(file.Events, e => e.EventTimeUtc, currentServerTimeUtc);

            for (int i = startIndex; i < endIndex; i++)
            {
                MoexFundingEvent fundingEvent = file.Events[i];
                DateTime eventLocal = ToLocal(fundingEvent.EventTimeUtc, timeZone);

                string key = "Moex|" + bot.NameStrategyUniq + "|" + tab.TabName + "|" + position.Number + "|" + fundingEvent.EventTimeUtc.ToString("o");

                if (_processedKeys.Contains(key))
                {
                    continue;
                }

                decimal price = ResolvePrice(tab, fundingEvent.SettlePrice);

                if (price == 0)
                {
                    WarnOnce("MoexDataServer", normalizedName);
                    continue;
                }

                decimal amount = MoexFundingCalculator.Calculate(baseVolume, fundingEvent.SwapRate, position.Direction);

                _processedKeys.Add(key);

                if (amount == 0)
                {
                    continue;
                }

                string currency = string.IsNullOrWhiteSpace(file.Currency) ? "RUB" : file.Currency;
                string signalOpen = BuildSignalOpen(amount, currency, fundingEvent.FundingRate, fundingEvent.SwapRate);
                decimal closePrice = price - fundingEvent.SwapRate;

                if (!CreateFundingPositionForEvent(bot, tab, position, price, closePrice, currentServerTime, signalOpen))
                {
                    continue;
                }

                addProfit(amount);
                _summary.FundingMoex += amount;

                AddRecord(new FundingAccrualRecord
                {
                    EventTime = eventLocal,
                    Exchange = FundingExchange.Moex,
                    SecurityName = normalizedName,
                    BotName = bot.NameStrategyUniq,
                    Direction = position.Direction,
                    Volume = baseVolume,
                    Price = price,
                    Rate = fundingEvent.FundingRate,
                    SwapRate = fundingEvent.SwapRate,
                    Amount = amount,
                    Currency = currency
                });
            }
        }

        private void ProcessBybit(BotPanel bot, BotTabSimple tab, Position position, string normalizedName,
            string timezoneId, DateTime currentServerTime, Action<decimal> addProfit)
        {
            BybitFundingFile file = _bybitStore.Load(normalizedName);

            if (file == null || file.Events.Count == 0)
            {
                WarnOnce("Bybit", normalizedName);
                return;
            }

            decimal baseVolume = position.OpenVolume;

            TimeZoneInfo timeZone = GetTimeZone(timezoneId);
            DateTimeOffset positionOpenUtc = ConvertServerTimeToUtc(position.TimeOpen, timeZone);
            DateTimeOffset currentServerTimeUtc = ConvertServerTimeToUtc(currentServerTime, timeZone);
            int startIndex = FindFirstEventAtOrAfter(file.Events, e => e.EventTimeUtc, positionOpenUtc);
            int endIndex = FindFirstEventAfter(file.Events, e => e.EventTimeUtc, currentServerTimeUtc);

            for (int i = startIndex; i < endIndex; i++)
            {
                BybitFundingEvent fundingEvent = file.Events[i];
                DateTime eventLocal = ToLocal(fundingEvent.EventTimeUtc, timeZone);

                string key = "Bybit|" + bot.NameStrategyUniq + "|" + tab.TabName + "|" + position.Number + "|" + fundingEvent.EventTimeUtc.ToString("o");

                if (_processedKeys.Contains(key))
                {
                    continue;
                }

                decimal price = ResolvePrice(tab, fundingEvent.MarkPrice);

                if (price == 0)
                {
                    WarnOnce("Bybit", normalizedName);
                    continue;
                }

                decimal amount = BybitFundingCalculator.Calculate(baseVolume, price, fundingEvent.FundingRate, position.Direction);

                _processedKeys.Add(key);

                if (amount == 0)
                {
                    continue;
                }

                string currency = string.IsNullOrWhiteSpace(file.Currency) ? "USDT" : file.Currency;
                string signalOpen = BuildSignalOpen(amount, currency, fundingEvent.FundingRate, 0m);
                decimal closePrice = price * (1m - fundingEvent.FundingRate);

                if (!CreateFundingPositionForEvent(bot, tab, position, price, closePrice, currentServerTime, signalOpen))
                {
                    continue;
                }

                addProfit(amount);
                _summary.FundingBybit += amount;

                AddRecord(new FundingAccrualRecord
                {
                    EventTime = eventLocal,
                    Exchange = FundingExchange.Bybit,
                    SecurityName = normalizedName,
                    BotName = bot.NameStrategyUniq,
                    Direction = position.Direction,
                    Volume = baseVolume,
                    Price = price,
                    Rate = fundingEvent.FundingRate,
                    Amount = amount,
                    Currency = currency
                });
            }
        }

        private void ProcessBinance(BotPanel bot, BotTabSimple tab, Position position, string normalizedName,
            string timezoneId, DateTime currentServerTime, Action<decimal> addProfit)
        {
            BinanceFundingFile file = _binanceStore.Load(normalizedName);

            if (file == null || file.Events.Count == 0)
            {
                WarnOnce("BinanceFutures", normalizedName);
                return;
            }

            decimal baseVolume = position.OpenVolume;

            TimeZoneInfo timeZone = GetTimeZone(timezoneId);
            DateTimeOffset positionOpenUtc = ConvertServerTimeToUtc(position.TimeOpen, timeZone);
            DateTimeOffset currentServerTimeUtc = ConvertServerTimeToUtc(currentServerTime, timeZone);
            int startIndex = FindFirstEventAtOrAfter(file.Events, e => e.EventTimeUtc, positionOpenUtc);
            int endIndex = FindFirstEventAfter(file.Events, e => e.EventTimeUtc, currentServerTimeUtc);

            for (int i = startIndex; i < endIndex; i++)
            {
                BinanceFundingEvent fundingEvent = file.Events[i];

                if (fundingEvent.RateType == SpecialRateType)
                {
                    continue; // Special не начисляется
                }

                DateTime eventLocal = ToLocal(fundingEvent.EventTimeUtc, timeZone);

                string key = "Binance|" + bot.NameStrategyUniq + "|" + tab.TabName + "|" + position.Number + "|" + fundingEvent.EventTimeUtc.ToString("o");

                if (_processedKeys.Contains(key))
                {
                    continue;
                }

                decimal price = ResolvePrice(tab, fundingEvent.MarkPrice);

                if (price == 0)
                {
                    WarnOnce("BinanceFutures", normalizedName);
                    continue;
                }

                decimal amount = BinanceFundingCalculator.Calculate(baseVolume, price, fundingEvent.FundingRate, position.Direction);

                _processedKeys.Add(key);

                if (amount == 0)
                {
                    continue;
                }

                string currency = string.IsNullOrWhiteSpace(file.Currency) ? "USDT" : file.Currency;
                string signalOpen = BuildSignalOpen(amount, currency, fundingEvent.FundingRate, 0m);
                decimal closePrice = price * (1m - fundingEvent.FundingRate);

                if (!CreateFundingPositionForEvent(bot, tab, position, price, closePrice, currentServerTime, signalOpen))
                {
                    continue;
                }

                addProfit(amount);
                _summary.FundingBinance += amount;

                AddRecord(new FundingAccrualRecord
                {
                    EventTime = eventLocal,
                    Exchange = FundingExchange.Binance,
                    SecurityName = normalizedName,
                    BotName = bot.NameStrategyUniq,
                    Direction = position.Direction,
                    Volume = baseVolume,
                    Price = price,
                    Rate = fundingEvent.FundingRate,
                    Amount = amount,
                    Currency = currency
                });
            }
        }

        #endregion

        #region Synthetic position and records

        /// <summary>
        /// Price priority: event settle/mark price, else PriceBestAsk, else close of the last candle.
        /// Приоритет цены: расчётная/mark цена события, иначе PriceBestAsk, затем Close последней свечи.
        /// </summary>
        private decimal ResolvePrice(BotTabSimple tab, decimal? eventPrice)
        {
            if (eventPrice != null && eventPrice.Value != 0)
            {
                return eventPrice.Value;
            }

            if (tab.PriceBestAsk != 0)
            {
                return tab.PriceBestAsk;
            }

            List<Candle> candles = tab.CandlesAll;

            if (candles != null && candles.Count > 0)
            {
                return candles[candles.Count - 1].Close;
            }

            return 0;
        }

        /// <summary>
        /// Visual price for the synthetic funding position: current tab market price like dividends,
        /// fallback to the event price. The price delta (event close - event open) is preserved,
        /// so the synthetic ProfitPortfolioAbs and the accrued amount stay unchanged.
        /// Цена синтетической позиции фандинга для отображения: текущая цена вкладки как у дивидендов,
        /// иначе цена события. Дельта цены (закрытие − открытие события) сохраняется,
        /// поэтому ProfitPortfolioAbs синтетики и сумма начисления не меняются.
        /// </summary>
        private bool CreateFundingPositionForEvent(BotPanel bot, BotTabSimple tab, Position position,
            decimal eventPrice, decimal eventClosePrice, DateTime currentServerTime, string signalOpen)
        {
            decimal visualPrice = tab.PriceBestAsk;

            if (visualPrice == 0)
            {
                List<Candle> candles = tab.CandlesAll;

                if (candles != null && candles.Count > 0)
                {
                    visualPrice = candles[candles.Count - 1].Close;
                }
            }

            if (visualPrice <= 0)
            {
                visualPrice = eventPrice;
            }

            decimal visualClosePrice = visualPrice + (eventClosePrice - eventPrice);

            if (visualClosePrice <= 0)
            {
                visualPrice = eventPrice;
                visualClosePrice = eventClosePrice;
            }

            return CreateFundingPosition(bot, tab, position, visualPrice, visualClosePrice, currentServerTime, signalOpen);
        }

        private string BuildSignalOpen(decimal amount, string currency, decimal? rate, decimal swapRate)
        {
            string rateText = rate != null
                ? "rate " + (rate.Value * 100).ToStringWithNoEndZero() + "%"
                : "swap " + swapRate.ToStringWithNoEndZero();

            return "Funding " + FormatSignedAmount(amount) + " " + currency + " (" + rateText + ")";
        }

        private string FormatSignedAmount(decimal amount)
        {
            return (amount > 0 ? "+" : "") + amount.ToStringWithNoEndZero();
        }

        /// <summary>
        /// Creates the synthetic <security>_funding position like dividends create _divs.
        /// Close price includes the per-unit funding so ProfitPortfolioAbs equals the accrual and flows
        /// into OptimizerReport.TotalProfit and journal statistics. BotTabSimple skips AddProfit on close,
        /// so the portfolio receives the money once via addProfit.
        /// Создаёт синтетическую позицию <security>_funding, как дивиденды создают _divs.
        /// Цена закрытия включает фандинг на единицу, поэтому ProfitPortfolioAbs равен начислению и попадает
        /// в OptimizerReport.TotalProfit и статистику журнала. BotTabSimple не вызывает AddProfit при закрытии,
        /// поэтому портфель получает деньги один раз через addProfit.
        /// </summary>
        private bool CreateFundingPosition(BotPanel bot, BotTabSimple tab, Position position,
            decimal openPrice, decimal closePrice, DateTime currentServerTime, string signalOpen)
        {
            if (openPrice <= 0 || closePrice <= 0)
            {
                SendLog("FundingAccrual: non-positive synthetic price for " + position.SecurityName
                    + " (open=" + openPrice + ", close=" + closePrice + "). Skipped.", LogMessageType.Error);
                return false;
            }

            string syntheticSecurityName = position.SecurityName + "_funding";

            Security syntheticSecurity = new Security();
            syntheticSecurity.Name = syntheticSecurityName;
            syntheticSecurity.NameClass = tab.Security.NameClass;
            syntheticSecurity.Lot = 1m;
            syntheticSecurity.PriceStep = 1m;
            syntheticSecurity.PriceStepCost = 1m;
            syntheticSecurity.MarginBuy = tab.Security.MarginBuy;
            syntheticSecurity.MarginSell = tab.Security.MarginSell;

            Portfolio portfolio = tab.Portfolio;
            Journal.Journal journal = tab.GetJournal();

            if (journal == null)
            {
                return false;
            }

            PositionCreator dealCreator = new PositionCreator();
            OrderTypeTime orderTypeTime = tab.ManualPositionSupport.OrderTypeTime;
            bool makerOnly = tab.ManualPositionSupport.LimitsMakerOnly;
            TimeSpan timeLife = tab.ManualPositionSupport.SecondToOpen;

            Position newDeal = dealCreator.CreatePosition(
                bot.NameStrategyUniq, position.Direction, openPrice, position.OpenVolume,
                OrderPriceType.Limit, timeLife,
                syntheticSecurity, portfolio, _startProgram,
                orderTypeTime, makerOnly);

            newDeal.NameBotClass = bot.GetNameStrategyType();
            newDeal.SecurityName = syntheticSecurityName;
            newDeal.SignalTypeOpen = signalOpen;

            journal.SetNewDeal(newDeal);

            tab.OrderFakeExecute(newDeal.OpenOrders[0], currentServerTime);

            Position fundingPosition = tab.PositionsLast;

            if (fundingPosition == null)
            {
                return false;
            }

            Order closeOrder = dealCreator.CreateCloseOrderForDeal(
                syntheticSecurity, fundingPosition, closePrice,
                OrderPriceType.Limit, timeLife,
                _startProgram, orderTypeTime,
                portfolio.ServerUniqueName, makerOnly);

            if (closeOrder == null)
            {
                return false;
            }

            closeOrder.PortfolioNumber = portfolio.Number;
            fundingPosition.AddNewCloseOrder(closeOrder);

            tab.OrderFakeExecute(closeOrder, currentServerTime);
            return true;
        }

        private void AddRecord(FundingAccrualRecord record)
        {
            lock (_recordsLocker)
            {
                _sequence++;
                record.Sequence = _sequence;
                _records.Add(record);
            }

            if (RecordsChangedEvent != null)
            {
                RecordsChangedEvent();
            }
        }

        #endregion

        #region Helpers

        private void EnsureSetLoaded()
        {
            if (_getActiveSetDirectory == null)
            {
                return;
            }

            try
            {
                _resolver.EnsureSetLoaded(_getActiveSetDirectory());
            }
            catch (Exception error)
            {
                SendLog("FundingAccrual.EnsureSetLoaded error: " + error, LogMessageType.Error);
            }
        }

        private List<BotTabSimple> GetAllBotTabs(BotPanel bot)
        {
            List<BotTabSimple> result = new List<BotTabSimple>();

            try
            {
                if (bot.TabsSimple != null)
                {
                    result.AddRange(bot.TabsSimple);
                }

                if (bot.TabsScreener != null)
                {
                    for (int i = 0; i < bot.TabsScreener.Count; i++)
                    {
                        BotTabScreener screener = bot.TabsScreener[i];

                        if (screener != null && screener.Tabs != null)
                        {
                            result.AddRange(screener.Tabs);
                        }
                    }
                }

                if (bot.TabsPair != null)
                {
                    for (int i = 0; i < bot.TabsPair.Count; i++)
                    {
                        BotTabPair pairTab = bot.TabsPair[i];

                        if (pairTab == null || pairTab.Pairs == null)
                        {
                            continue;
                        }

                        for (int i2 = 0; i2 < pairTab.Pairs.Count; i2++)
                        {
                            PairToTrade pair = pairTab.Pairs[i2];

                            if (pair != null && pair.Tab1 != null)
                            {
                                result.Add(pair.Tab1);
                            }

                            if (pair != null && pair.Tab2 != null)
                            {
                                result.Add(pair.Tab2);
                            }
                        }
                    }
                }
            }
            catch (Exception error)
            {
                SendLog("FundingAccrual.GetAllBotTabs error: " + error, LogMessageType.Error);
            }

            return result;
        }

        private static TimeZoneInfo GetTimeZone(string timezoneId)
        {
            if (string.IsNullOrWhiteSpace(timezoneId))
            {
                return TimeZoneInfo.Utc;
            }

            lock (_timeZoneCacheLocker)
            {
                TimeZoneInfo cached;

                if (_timeZoneCache.TryGetValue(timezoneId, out cached))
                {
                    return cached;
                }
            }

            TimeZoneInfo timeZone;

            try
            {
                timeZone = TimeZoneInfo.FindSystemTimeZoneById(timezoneId);
            }
            catch (Exception)
            {
                timeZone = TimeZoneInfo.Utc;
            }

            lock (_timeZoneCacheLocker)
            {
                _timeZoneCache[timezoneId] = timeZone;
            }

            return timeZone;
        }

        private static DateTime ToLocal(DateTimeOffset utc, TimeZoneInfo timeZone)
        {
            return TimeZoneInfo.ConvertTime(utc, timeZone).DateTime;
        }

        private static DateTimeOffset ConvertServerTimeToUtc(DateTime serverTime, TimeZoneInfo timeZone)
        {
            try
            {
                DateTime local = DateTime.SpecifyKind(serverTime, DateTimeKind.Unspecified);
                return new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(local, timeZone));
            }
            catch (Exception)
            {
                return new DateTimeOffset(DateTime.SpecifyKind(serverTime, DateTimeKind.Utc));
            }
        }

        private static int FindFirstEventAtOrAfter<T>(List<T> events,
            Func<T, DateTimeOffset> getEventTimeUtc, DateTimeOffset targetUtc)
        {
            int left = 0;
            int right = events.Count;

            while (left < right)
            {
                int mid = left + (right - left) / 2;

                if (getEventTimeUtc(events[mid]) < targetUtc)
                {
                    left = mid + 1;
                }
                else
                {
                    right = mid;
                }
            }

            return left;
        }

        private static int FindFirstEventAfter<T>(List<T> events,
            Func<T, DateTimeOffset> getEventTimeUtc, DateTimeOffset targetUtc)
        {
            int left = 0;
            int right = events.Count;

            while (left < right)
            {
                int mid = left + (right - left) / 2;

                if (getEventTimeUtc(events[mid]) <= targetUtc)
                {
                    left = mid + 1;
                }
                else
                {
                    right = mid;
                }
            }

            return left;
        }

        private void WarnOnce(string scope, string securityName)
        {
            string key = scope + "|" + securityName;

            if (_warned.Contains(key))
            {
                return;
            }

            _warned.Add(key);

            if (scope == "UnknownExchange")
            {
                SendLog("Funding exchange is unknown for " + securityName + ". Select Funding exchange in robot settings. Skipped.", LogMessageType.System);
            }
            else
            {
                SendLog("Funding data missing for " + scope + " / " + securityName + ". Skipped.", LogMessageType.System);
            }
        }

        private void SendLog(string message, LogMessageType type)
        {
            if (LogMessageEvent != null)
            {
                LogMessageEvent(message, type);
            }
        }

        #endregion
    }
}
