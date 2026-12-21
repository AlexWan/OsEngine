/*
 * Your rights to use code governed by this license https://github.com/AlexWan/OsEngine/blob/master/LICENSE
 * Ваши права на использование кода регулируются данной лицензией http://o-s-a.net/doc/license_simple_engine.pdf
 */

using System;
using System.Collections.Generic;
using System.Globalization;
using OsEngine.Entity;
using OsEngine.Indicators;
using OsEngine.Language;
using OsEngine.Logging;
using OsEngine.Market;
using OsEngine.Market.FundingLayer;
using OsEngine.Market.Servers;
using OsEngine.Market.Servers.Tester;
using OsEngine.Market.Servers.Optimizer;
using OsEngine.OsTrader.Panels;
using OsEngine.OsTrader.Panels.Attributes;
using OsEngine.OsTrader.Panels.Tab;
using OsEngine.Wiki;

/* Description
Trading robot for OsEngine.

Screener on SMA with a funding-history filter.

The robot trades Long and Short through a BotTabScreener. The funding filter reads the last N settled
funding events of the security (downloaded into Wiki/Funding) through WikiMaster and computes the average
normalized funding. The security is resolved by its name (SECID for MOEX, symbol for crypto), not by the
connector, so the filter works for any broker (MoexDataServer, TInvest, Finam, BCS).

Entry:
Long: the candle closed above the SMA and the average funding is negative enough (long receives funding).
Short: the candle closed below the SMA and the average funding is positive enough (short receives funding).

Exit:
Long: the candle closed below the SMA. Short: the candle closed above the SMA.

Indicator: SMA (length, Close price).

Funding filter: average settled funding rate in percent over the last N events
(MOEX: SwapRate / SettlePrice x 100; Bybit/Binance: FundingRate x 100).
*/

namespace OsEngine.Robots.FundingSet
{
    [Bot("FundingHistoryScreener")]
    public class FundingHistoryScreener : BotPanel, IFundingExchangeHint
    {
        private const string TimeZoneMoex = "Russian Standard Time";

        private const string TimeZoneCrypto = "UTC";

        private BotTabScreener _screenerTab;

        // Basic settings
        private StrategyParameterString _regime;
        private StrategyParameterBool _longIsOn;
        private StrategyParameterBool _shortIsOn;
        private StrategyParameterInt _smaLength;
        private StrategyParameterInt _maxPositions;

        // GetVolume settings
        private StrategyParameterString _volumeType;
        private StrategyParameterDecimal _volume;
        private StrategyParameterString _tradeAssetInPortfolio;

        // Funding filter settings
        private StrategyParameterString _fundingExchange;
        private StrategyParameterInt _historyLength;
        private StrategyParameterInt _minHistoryCount;
        private StrategyParameterDecimal _minAverageAbsFunding;
        private StrategyParameterInt _maxSettledAgeDays;

        private readonly FundingSecurityResolver _resolver = new FundingSecurityResolver();

        public string FundingExchangeMode
        {
            get { return _fundingExchange.ValueString; }
        }

        public FundingHistoryScreener(string name, StartProgram startProgram) : base(name, startProgram)
        {
            TabCreate(BotTabType.Screener);
            _screenerTab = TabsScreener[0];

            _screenerTab.CandleFinishedEvent += _screenerTab_CandleFinishedEvent;

            // Basic settings
            _regime = CreateParameter("Regime", "Off", new[] { "Off", "On", "OnlyClose" }, "Base");
            _longIsOn = CreateParameter("Long is on", true, "Base");
            _shortIsOn = CreateParameter("Short is on", true, "Base");
            _smaLength = CreateParameter("Sma length", 100, 5, 300, 1, "Base");
            _maxPositions = CreateParameter("Max positions", 3, 1, 50, 1, "Base");

            // GetVolume settings
            _volumeType = CreateParameter("Volume type", "Deposit percent", new[] { "Contracts", "Contract currency", "Deposit percent" }, "Base");
            _volume = CreateParameter("Volume", 10, 1.0m, 50, 4, "Base");
            _tradeAssetInPortfolio = CreateParameter("Asset in portfolio", "Prime", "Base");

            // Funding filter settings
            _fundingExchange = CreateParameter("Funding exchange", "Auto", new[] { "Auto", "MOEX", "Bybit", "Binance" }, "Funding");
            _historyLength = CreateParameter("History length", 30, 3, 500, 1, "Funding");
            _minHistoryCount = CreateParameter("Min history count", 10, 1, 500, 1, "Funding");
            _minAverageAbsFunding = CreateParameter("Min average abs funding", 0, 0, 1, 0.001m, "Funding");
            _maxSettledAgeDays = CreateParameter("Max settled age days", 30, 1, 500, 1, "Funding");

            // Create indicator Sma
            _screenerTab.CreateCandleIndicator(1, "Sma", new List<string>() { _smaLength.ValueInt.ToString(), "Close" }, "Prime");

            ParametrsChangeByUser += FundingHistoryScreener_ParametrsChangeByUser;

            string eng = "Screener on SMA with a funding-rate filter. Trades Long and Short. Entry when the candle closes on the SMA trend side and the average settled funding rate (%) of the last N events favours that direction (negative for long, positive for short). Exit on the opposite SMA cross. Works on MOEX, Bybit and Binance.";
            string ru = "Скринер на SMA с фильтром по ставке фандинга. Торгует Long и Short. Вход, когда свеча закрывается по тренду SMA и средняя ставка фандинга (%) последних N событий благоприятствует этому направлению (отрицательная для лонга, положительная для шорта). Выход по обратному пересечению SMA. Работает на MOEX, Bybit и Binance.";
            Description = OsLocalization.ConvertToLocString($"Eng:{eng}_Ru:{ru}_");
        }

        private void FundingHistoryScreener_ParametrsChangeByUser()
        {
            _screenerTab._indicators[0].Parameters = new List<string>() { _smaLength.ValueInt.ToString(), "Close" };

            _screenerTab.UpdateIndicatorsParameters();
        }

        private void _screenerTab_CandleFinishedEvent(List<Candle> candles, BotTabSimple tab)
        {
            try
            {
                if (_regime.ValueString == "Off")
                {
                    return;
                }

                if (candles.Count < _smaLength.ValueInt + 5)
                {
                    return;
                }

                Aindicator sma = (Aindicator)tab.Indicators[0];

                if (sma.DataSeries[0].Values.Count < _smaLength.ValueInt
                    || sma.DataSeries[0].Last == 0)
                {
                    return;
                }

                Candle lastCandle = candles[candles.Count - 1];

                decimal smaValue = sma.DataSeries[0].Last;
                decimal close = lastCandle.Close;

                List<Position> positions = tab.PositionsOpenAll;

                if (positions.Count == 0)
                {
                    // opening logic
                    if (_regime.ValueString == "OnlyClose")
                    {
                        return;
                    }

                    if (this.PositionsCount >= _maxPositions.ValueInt)
                    {
                        return;
                    }

                    FundingFilterResult filter = ComputeFundingFilter(tab);

                    if (close > smaValue && _longIsOn.ValueBool && filter.LongAllowed)
                    {
                        tab.BuyAtMarket(GetVolume(tab));
                    }
                    else if (close < smaValue && _shortIsOn.ValueBool && filter.ShortAllowed)
                    {
                        tab.SellAtMarket(GetVolume(tab));
                    }
                }
                else
                {
                    // close logic
                    Position pos = positions[0];

                    if (pos.State != PositionStateType.Open)
                    {
                        return;
                    }

                    if (pos.Direction == Side.Buy && close < smaValue)
                    {
                        tab.CloseAtMarket(pos, pos.OpenVolume);
                    }
                    else if (pos.Direction == Side.Sell && close > smaValue)
                    {
                        tab.CloseAtMarket(pos, pos.OpenVolume);
                    }
                }
            }
            catch (Exception error)
            {
                SendNewLogMessage("FundingHistoryScreener logic error for " + (tab.Security == null ? "" : tab.Security.Name) + ": " + error, LogMessageType.Error);
            }
        }

        /// <summary>
        /// Reads the last settled funding events of the security through WikiMaster and decides whether long/short is allowed.
        /// Average funding rate in percent: MOEX (SwapRate / SettlePrice x 100), crypto (FundingRate x 100).
        /// </summary>
        private FundingFilterResult ComputeFundingFilter(BotTabSimple tab)
        {
            FundingFilterResult result = new FundingFilterResult();

            string name = FundingSecurityResolver.NormalizeSecurityName(tab.Security == null ? null : tab.Security.Name);

            if (string.IsNullOrEmpty(name))
            {
                return result;
            }

            EnsureSetLoaded(tab);

            FundingExchange exchange = _resolver.ResolveExchange(
                tab.Security == null ? null : tab.Security.NameClass, name, _fundingExchange.ValueString);

            if (exchange == FundingExchange.None)
            {
                return result;
            }

            string exchangeName = FundingExchangeName(exchange);
            string timeZoneId = exchange == FundingExchange.Moex ? TimeZoneMoex : TimeZoneCrypto;
            DateTime asOfUtc = ConvertToUtc(tab.TimeServerCurrent, timeZoneId);

            int minHistoryCount = Math.Min(_minHistoryCount.ValueInt, _historyLength.ValueInt);

            WikiFundingAverage average = WikiMaster.GetFundingAverageRate(
                name, exchangeName, _historyLength.ValueInt, minHistoryCount, asOfUtc);

            if (average == null || average.has_value == false)
            {
                return result;
            }

            // stale data: the last settled event is too old
            if (_maxSettledAgeDays.ValueInt > 0
                && string.IsNullOrEmpty(average.last_event_time_utc) == false)
            {
                DateTimeOffset lastEventUtc = ParseEventTime(average.last_event_time_utc);

                if (lastEventUtc != DateTimeOffset.MinValue
                    && (asOfUtc - lastEventUtc.UtcDateTime).TotalDays > _maxSettledAgeDays.ValueInt)
                {
                    return result;
                }
            }

            decimal averagePercent = average.average_rate_percent;

            // sign is mandatory: zero average never allows an entry
            if (averagePercent < 0 && Math.Abs(averagePercent) >= _minAverageAbsFunding.ValueDecimal)
            {
                result.LongAllowed = true;
            }
            else if (averagePercent > 0 && Math.Abs(averagePercent) >= _minAverageAbsFunding.ValueDecimal)
            {
                result.ShortAllowed = true;
            }

            return result;
        }

        private static string FundingExchangeName(FundingExchange exchange)
        {
            if (exchange == FundingExchange.Moex)
            {
                return "MOEX";
            }

            if (exchange == FundingExchange.Bybit)
            {
                return "Bybit";
            }

            if (exchange == FundingExchange.Binance)
            {
                return "Binance";
            }

            return "Auto";
        }

        private static DateTimeOffset ParseEventTime(string value)
        {
            DateTimeOffset parsed;

            if (DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.None, out parsed))
            {
                return parsed;
            }

            return DateTimeOffset.MinValue;
        }

        private void EnsureSetLoaded(BotTabSimple tab)
        {
            if (tab == null || tab.Connector == null || tab.Connector.MyServer == null)
            {
                return;
            }

            try
            {
                IServer server = tab.Connector.MyServer;

                if (server is TesterServer testerServer)
                {
                    _resolver.EnsureSetLoaded(testerServer.SourceDataType == TesterSourceDataType.Set
                        ? testerServer.ActiveSet : null);
                }
                else if (server is OptimizerServer optimizerServer)
                {
                    _resolver.EnsureSetLoaded(optimizerServer.SourceDataType == TesterSourceDataType.Set
                        ? optimizerServer.ActiveSet : null);
                }
            }
            catch (Exception error)
            {
                SendNewLogMessage("FundingHistoryScreener.EnsureSetLoaded error: " + error, LogMessageType.Error);
            }
        }

        private DateTime ConvertToUtc(DateTime local, string timeZoneId)
        {
            try
            {
                TimeZoneInfo timeZone = TimeZoneInfo.FindSystemTimeZoneById(timeZoneId);
                return TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(local, DateTimeKind.Unspecified), timeZone);
            }
            catch
            {
                return local;
            }
        }

        private decimal GetVolume(BotTabSimple tab)
        {
            decimal volume = 0;

            if (_volumeType.ValueString == "Contracts")
            {
                volume = _volume.ValueDecimal;
            }
            else if (_volumeType.ValueString == "Contract currency")
            {
                decimal contractPrice = tab.PriceBestAsk;
                volume = _volume.ValueDecimal / contractPrice;

                if (StartProgram == StartProgram.IsOsTrader)
                {
                    IServerPermission serverPermission = ServerMaster.GetServerPermission(tab.Connector.ServerType);

                    if (serverPermission != null
                        && serverPermission.IsUseLotToCalculateProfit
                        && tab.Security.Lot != 0
                        && tab.Security.Lot > 1)
                    {
                        volume = _volume.ValueDecimal / (contractPrice * tab.Security.Lot);
                    }

                    volume = Math.Round(volume, tab.Security.DecimalsVolume);
                }
                else
                {
                    volume = Math.Round(volume, 6);
                }
            }
            else if (_volumeType.ValueString == "Deposit percent")
            {
                Portfolio myPortfolio = tab.Portfolio;

                if (myPortfolio == null)
                {
                    return 0;
                }

                decimal portfolioPrimeAsset = 0;

                if (_tradeAssetInPortfolio.ValueString == "Prime")
                {
                    portfolioPrimeAsset = myPortfolio.ValueCurrent;
                }
                else
                {
                    List<PositionOnBoard> positionOnBoard = myPortfolio.GetPositionOnBoard();

                    if (positionOnBoard == null)
                    {
                        return 0;
                    }

                    for (int i = 0; i < positionOnBoard.Count; i++)
                    {
                        if (positionOnBoard[i].SecurityNameCode == _tradeAssetInPortfolio.ValueString)
                        {
                            portfolioPrimeAsset = positionOnBoard[i].ValueCurrent;
                            break;
                        }
                    }
                }

                if (portfolioPrimeAsset == 0)
                {
                    SendNewLogMessage("Can`t found portfolio " + _tradeAssetInPortfolio.ValueString, LogMessageType.Error);
                    return 0;
                }

                decimal moneyOnPosition = portfolioPrimeAsset * (_volume.ValueDecimal / 100);

                decimal qty = moneyOnPosition / tab.PriceBestAsk / tab.Security.Lot;

                if (tab.StartProgram == StartProgram.IsOsTrader)
                {
                    if (tab.Security.UsePriceStepCostToCalculateVolume == true
                        && tab.Security.PriceStep != tab.Security.PriceStepCost
                        && tab.PriceBestAsk != 0
                        && tab.Security.PriceStep != 0
                        && tab.Security.PriceStepCost != 0)
                    {
                        qty = moneyOnPosition / (tab.PriceBestAsk / tab.Security.PriceStep * tab.Security.PriceStepCost);
                    }

                    qty = Math.Round(qty, tab.Security.DecimalsVolume);
                }
                else
                {
                    qty = Math.Round(qty, 7);
                }

                return qty;
            }

            return volume;
        }

        private class FundingFilterResult
        {
            public bool LongAllowed;

            public bool ShortAllowed;
        }
    }
}
