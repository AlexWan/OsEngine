/*
 * Your rights to use code governed by this license https://github.com/AlexWan/OsEngine/blob/master/LICENSE
 * Ваши права на использование кода регулируются данной лицензией http://o-s-a.net/doc/license_simple_engine.pdf
 */

using System;
using System.Collections.Generic;
using System.IO;
using System.Globalization;
using OsEngine.Entity;
using OsEngine.Language;
using OsEngine.Logging;
using OsEngine.Market;
using OsEngine.Market.FundingLayer;
using OsEngine.Market.Servers;
using OsEngine.OsTrader.Panels;
using OsEngine.OsTrader.Panels.Attributes;
using OsEngine.OsTrader.Panels.Tab;
using OsEngine.Wiki;

namespace OsEngine.Robots.FundingSet
{
    [Bot("FundingSpreadCapture")]
    public class FundingSpreadCapture : BotPanel
    {
        private BotTabSimple _futures;

        private BotTabSimple _spot;

        private StrategyParameterString _regime;

        private StrategyParameterString _volumeType;

        private StrategyParameterDecimal _volume;

        private StrategyParameterString _tradeAssetInPortfolio;

        private StrategyParameterDecimal _futuresPriceCoefficient;

        private StrategyParameterDecimal _hedgeRatio;

        private StrategyParameterDecimal _maxHedgeDeviationPercent;

        private StrategyParameterString _futuresMode;

        private StrategyParameterString _spotMode;

        private StrategyParameterDecimal _minAbsSpreadPercent;

        private StrategyParameterInt _entryWindowSeconds;

        private StrategyParameterInt _minSecondsBeforeFunding;

        private StrategyParameterInt _exitCandlesAfterFunding;

        private StrategyParameterInt _maxHoldingMinutes;

        private StrategyParameterBool _closeOnDataLoss;

        private StrategyParameterBool _closeOnShutdown;

        private StrategyParameterString _checkSecondLeg;

        private StrategyParameterInt _secondLegWaitSeconds;

        private StrategyParameterString _useCurrentFundingFilter;

        private StrategyParameterDecimal _minAbsCurrentFundingPercent;

        private StrategyParameterString _fundingExchange;

        private StrategyParameterInt _historyDownloadDays;

        private StrategyParameterButton _downloadFundingHistory;

        private StrategyParameterString _autoUpdate;

        private StrategyParameterInt _autoUpdateInterval;

        private readonly FundingSecurityResolver _resolver = new FundingSecurityResolver();

        private readonly object _tradeLocker = new object();

        private DateTimeOffset? _fundingTimeUtc;

        private bool _singleLegEntry;

        private bool _autoUpdateInitialized;

        private DateTime _lastAutoUpdateSyncUtc = DateTime.MinValue;

        #region Constructors

        public FundingSpreadCapture(string name, StartProgram startProgram) : base(name, startProgram)
        {
            TabCreate(BotTabType.Simple);
            _futures = TabsSimple[0];

            TabCreate(BotTabType.Simple);
            _spot = TabsSimple[1];

            _regime = CreateParameter("Regime", "Off", new[] { "Off", "On", "OnlyClose" }, "Base");
            _volumeType = CreateParameter("Volume type", "Contracts",
                new[] { "Contracts", "Contract currency", "Deposit percent" }, "Base");
            _volume = CreateParameter("Volume", 1m, 0.000001m, 1000000000m, 1m, "Base");
            _tradeAssetInPortfolio = CreateParameter("Trade asset in portfolio", "Prime", "Base");
            _futuresPriceCoefficient = CreateParameter("Futures price coefficient", 1m, 0.000001m, 1000000m, 0.0001m, "Base");
            _hedgeRatio = CreateParameter("Hedge ratio", 1m, 0.000001m, 1000000m, 0.01m, "Base");
            _maxHedgeDeviationPercent = CreateParameter("Max hedge deviation percent", 5m, 0m, 100m, 0.1m, "Base");
            _futuresMode = CreateParameter("Futures mode", "On", new[] { "Off", "On", "OnlyLong", "OnlyShort" }, "Base");
            _spotMode = CreateParameter("Spot mode", "On", new[] { "Off", "On", "OnlyLong", "OnlyShort" }, "Base");

            _minAbsSpreadPercent = CreateParameter("Min abs spread percent", 0.01m, 0m, 100m, 0.001m, "Entry");

            _entryWindowSeconds = CreateParameter("Entry window seconds", 60, 1, 3600, 1, "Entry");
            _minSecondsBeforeFunding = CreateParameter("Min seconds before funding", 1, 0, 3600, 1, "Entry");

            _checkSecondLeg = CreateParameter("Check second leg", "Off", new[] { "Off", "On" }, "Entry");
            _secondLegWaitSeconds = CreateParameter("Second leg wait seconds", 30, 1, 3600, 1, "Entry");

            _exitCandlesAfterFunding = CreateParameter("Exit candles after funding", 1, 1, 1000, 1, "Exit");
            _maxHoldingMinutes = CreateParameter("Max holding minutes", 60, 1, 10080, 1, "Exit");
            _closeOnDataLoss = CreateParameter("Close on data loss", true, "Exit");
            _closeOnShutdown = CreateParameter("Close on shutdown", false, "Exit");

            _useCurrentFundingFilter = CreateParameter("Use current funding filter", "Off",
                new[] { "Off", "On" }, "Funding");
            _minAbsCurrentFundingPercent = CreateParameter("Min abs current funding %", 0.01m, 0m, 100m, 0.001m,
                "Funding");

            _fundingExchange = CreateParameter("Funding exchange", "Auto",
                new[] { "Auto", "MOEX", "Bybit", "Binance" }, "Funding");
            _historyDownloadDays = CreateParameter("History download days", 90, 1, 3650, 1, "Funding");
            _downloadFundingHistory = CreateParameterButton("Download funding history", "Funding");
            _downloadFundingHistory.UserClickOnButtonEvent += _downloadFundingHistory_UserClickOnButtonEvent;
            _autoUpdate = CreateParameter("Auto update", "Off", new[] { "Off", "On" }, "Funding");
            _autoUpdateInterval = CreateParameter("Auto update interval min", 60, 1, 1440, 1, "Funding");

            _futures.CandleFinishedEvent += _futures_CandleFinishedEvent;
            _spot.CandleFinishedEvent += _spot_CandleFinishedEvent;
            ParametrsChangeByUser += FundingSpreadCapture_ParametrsChangeByUser;
            DeleteEvent += FundingSpreadCapture_DeleteEvent;

            Description = OsLocalization.ConvertToLocString(
                "Eng:Funding-period spread capture between futures and spot with independent tab directions._" +
                "Ru:Робот для работы со спредом между фьючерсом и спотом вокруг фандинга с независимыми направлениями вкладок._");
        }

        #endregion

        #region Market event handlers

        private void FundingSpreadCapture_ParametrsChangeByUser()
        {
            try
            {
                _autoUpdateInitialized = true;
                _lastAutoUpdateSyncUtc = DateTime.UtcNow;
                ApplyAutoUpdate();
            }
            catch (Exception error)
            {
                SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        private void _futures_CandleFinishedEvent(List<Candle> candles)
        {
            try
            {
                ProcessMarketEvent();
            }
            catch (Exception error)
            {
                SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        private void _spot_CandleFinishedEvent(List<Candle> candles)
        {
            try
            {
                ProcessMarketEvent();
            }
            catch (Exception error)
            {
                SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        private void ProcessMarketEvent()
        {
            EnsureAutoUpdate();

            lock (_tradeLocker)
            {
                CheckSecondLeg();

                if (CheckExitConditions())
                {
                    return;
                }

                if (_regime.ValueString == "Off" || _regime.ValueString == "OnlyClose")
                {
                    return;
                }

                TryEnterPositions();
            }
        }

        #endregion

        #region Funding data

        private void EnsureAutoUpdate()
        {
            if (_autoUpdateInitialized
                && (_fundingExchange.ValueString != "Auto"
                    || _autoUpdate.ValueString == "Off"
                    || _lastAutoUpdateSyncUtc.AddMinutes(1) > DateTime.UtcNow))
            {
                return;
            }

            _autoUpdateInitialized = true;
            _lastAutoUpdateSyncUtc = DateTime.UtcNow;
            ApplyAutoUpdate();
        }

        private void ApplyAutoUpdate()
        {
            if (StartProgram == StartProgram.IsOsOptimizer)
            {
                return;
            }

            try
            {
                bool enabled = _autoUpdate.ValueString == "On";
                List<FundingExchange> exchanges = enabled
                    ? GetAutoUpdateExchanges()
                    : new List<FundingExchange>();
                FundingAutoUpdateMaster.SetRobotConfigs(NameStrategyUniq, exchanges,
                    enabled, _autoUpdateInterval.ValueInt);
            }
            catch (Exception error)
            {
                SendNewLogMessage("Funding robot auto-update config error: " + error, LogMessageType.Error);
            }
        }

        private List<FundingExchange> GetAutoUpdateExchanges()
        {
            List<FundingExchange> exchanges = new List<FundingExchange>();
            FundingExchange configured = ParseExchange(_fundingExchange.ValueString);

            if (configured != FundingExchange.None)
            {
                exchanges.Add(configured);
                return exchanges;
            }

            BotTabSimple[] tabs = { _futures, _spot };

            for (int i = 0; i < tabs.Length; i++)
            {
                BotTabSimple tab = tabs[i];

                if (tab == null || tab.Security == null)
                {
                    continue;
                }

                string securityName = FundingSecurityResolver.NormalizeSecurityName(tab.Security.Name);
                FundingExchange exchange = ResolveExchange(tab, securityName);

                if (exchange != FundingExchange.None && exchanges.Contains(exchange) == false)
                {
                    exchanges.Add(exchange);
                }
            }

            return exchanges;
        }

        private void RemoveAutoUpdate()
        {
            try
            {
                FundingAutoUpdateMaster.RemoveRobotConfig(NameStrategyUniq);
            }
            catch (Exception error)
            {
                SendNewLogMessage("Funding robot auto-update cleanup error: " + error, LogMessageType.Error);
            }
        }

        private static FundingExchange ParseExchange(string exchangeName)
        {
            if (exchangeName == "MOEX")
            {
                return FundingExchange.Moex;
            }

            if (exchangeName == "Bybit")
            {
                return FundingExchange.Bybit;
            }

            if (exchangeName == "Binance")
            {
                return FundingExchange.Binance;
            }

            if (exchangeName == "Auto")
            {
                return FundingExchange.None;
            }

            throw new ArgumentException("Unknown funding exchange: " + exchangeName);
        }

        private void _downloadFundingHistory_UserClickOnButtonEvent()
        {
            try
            {
                bool started = StartHistoryDownload();

                if (started)
                {
                    SendNewLogMessage("Funding history download started", LogMessageType.System);
                }
                else if (FundingUpdateMaster.IsRunning)
                {
                    SendNewLogMessage("Funding history download is already active", LogMessageType.System);
                }
                else if ((_futures == null || _futures.Security == null)
                    && (_spot == null || _spot.Security == null))
                {
                    SendNewLogMessage("Funding history download was not started: no securities are selected", LogMessageType.Error);
                }
                else
                {
                    SendNewLogMessage("Funding history download was not started: no supported securities were resolved. Check Funding exchange and the selected security classes.", LogMessageType.Error);
                }
            }
            catch (Exception error)
            {
                SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        private bool StartHistoryDownload()
        {
            if (StartProgram == StartProgram.IsOsOptimizer)
            {
                return false;
            }

            try
            {
                if (_historyDownloadDays.ValueInt < 1)
                {
                    return false;
                }

                DateTime to = DateTime.UtcNow;
                DateTime from = to.AddDays(-_historyDownloadDays.ValueInt);
                List<FundingUpdateRequest> requests = new List<FundingUpdateRequest>();
                HashSet<string> processed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                BotTabSimple[] tabs = { _futures, _spot };

                for (int i = 0; i < tabs.Length; i++)
                {
                    BotTabSimple tab = tabs[i];

                    if (tab == null || tab.Security == null)
                    {
                        continue;
                    }

                    string securityName = FundingSecurityResolver.NormalizeSecurityName(tab.Security.Name);
                    FundingExchange exchange = ResolveExchange(tab, securityName);

                    if (exchange == FundingExchange.None || string.IsNullOrEmpty(securityName))
                    {
                        continue;
                    }

                    string key = exchange + "|" + securityName;

                    if (processed.Add(key) == false)
                    {
                        continue;
                    }

                    requests.Add(new FundingUpdateRequest
                    {
                        Exchange = exchange,
                        SecurityName = securityName,
                        SecurityClass = tab.Security.NameClass,
                        Mode = FundingUpdateMode.Range,
                        From = from,
                        To = to,
                        IncludeCurrent = StartProgram == StartProgram.IsOsTrader
                    });
                }

                if (requests.Count == 0)
                {
                    return false;
                }

                return FundingUpdateMaster.Start(requests);
            }
            catch (Exception error)
            {
                SendNewLogMessage("Funding robot history download error: " + error, LogMessageType.Error);
                return false;
            }
        }

        #endregion

        #region Entry logic

        private void TryEnterPositions()
        {
            if (AreLastFinishedCandlesSynchronized(_futures.CandlesFinishedOnly, _spot.CandlesFinishedOnly) == false)
            {
                return;
            }

            decimal futuresReferencePrice = GetReferencePrice(_futures);
            decimal spotReferencePrice = GetReferencePrice(_spot);
            decimal? referenceSpread = CalculateSpreadPercent(futuresReferencePrice,
                spotReferencePrice, _futuresPriceCoefficient.ValueDecimal);

            if (referenceSpread == null)
            {
                return;
            }

            Side? futuresSide = ResolveEntrySide(_futuresMode.ValueString, referenceSpread.Value, true);
            Side? spotSide = ResolveEntrySide(_spotMode.ValueString, referenceSpread.Value, false);

            if (futuresSide == null && spotSide == null)
            {
                return;
            }

            if (ShouldSkipSpotLeg(futuresSide, spotSide))
            {
                spotSide = null;
            }

            if (futuresSide != null && HasOpenPositionOrActiveEntryOrder(_futures))
            {
                return;
            }

            if (spotSide != null && HasOpenPositionOrActiveEntryOrder(_spot))
            {
                return;
            }

            if (_futures.Security == null)
            {
                return;
            }

            string securityName = FundingSecurityResolver.NormalizeSecurityName(_futures.Security.Name);
            FundingExchange exchange = ResolveExchange(_futures, securityName);

            if (exchange == FundingExchange.None || string.IsNullOrEmpty(securityName))
            {
                return;
            }

            DateTimeOffset serverTimeUtc = GetServerTimeUtc(exchange);
            WikiFundingTimes times = WikiMaster.GetFundingTimes(securityName,
                FundingExchangeName(exchange), serverTimeUtc.UtcDateTime, StartProgram);

            if (times == null || times.NextFundingTimeUtc == null
                || IsEntryWindowOpen(times.NextFundingTimeUtc.Value, serverTimeUtc,
                    _entryWindowSeconds.ValueInt, _minSecondsBeforeFunding.ValueInt) == false)
            {
                return;
            }

            if (IsCurrentFundingFilterPassed(securityName, exchange, serverTimeUtc) == false)
            {
                return;
            }

            decimal futuresPrice = futuresSide == null
                ? futuresReferencePrice
                : GetExecutablePrice(_futures, futuresSide.Value, futuresReferencePrice);
            decimal spotPrice = spotSide == null
                ? spotReferencePrice
                : GetExecutablePrice(_spot, spotSide.Value, spotReferencePrice);
            decimal? spreadPercent = CalculateSpreadPercent(futuresPrice, spotPrice,
                _futuresPriceCoefficient.ValueDecimal);

            if (spreadPercent == null || Math.Abs(spreadPercent.Value) < _minAbsSpreadPercent.ValueDecimal)
            {
                return;
            }

            futuresSide = ResolveEntrySide(_futuresMode.ValueString, spreadPercent.Value, true);
            spotSide = ResolveEntrySide(_spotMode.ValueString, spreadPercent.Value, false);

            if (futuresSide == null && spotSide == null)
            {
                return;
            }

            if (ShouldSkipSpotLeg(futuresSide, spotSide))
            {
                spotSide = null;
            }

            if (futuresSide != null && HasOpenPositionOrActiveEntryOrder(_futures))
            {
                return;
            }

            if (spotSide != null && HasOpenPositionOrActiveEntryOrder(_spot))
            {
                return;
            }

            decimal futuresVolume = futuresSide == null
                ? 0m
                : NormalizeVolume(GetVolume(_futures), _futures.Security.VolumeStep, _futures.Security.DecimalsVolume);
            decimal spotVolume = 0m;

            if (spotSide != null)
            {
                decimal rawSpotVolume = futuresSide == null
                    ? GetVolume(_spot)
                    : futuresVolume * _hedgeRatio.ValueDecimal;
                spotVolume = NormalizeVolume(rawSpotVolume, _spot.Security.VolumeStep, _spot.Security.DecimalsVolume);
            }

            if ((futuresSide != null && futuresVolume <= 0)
                || (spotSide != null && spotVolume <= 0))
            {
                return;
            }

            if (futuresSide != null && spotSide != null && futuresSide.Value != spotSide.Value)
            {
                decimal futuresExposure = CalculateBaseExposure(futuresPrice, futuresVolume, _futures.Security.Lot);
                decimal spotExposure = CalculateBaseExposure(spotPrice, spotVolume, _spot.Security.Lot);
                decimal deviation = CalculateHedgeDeviationPercent(futuresExposure, spotExposure);

                if (deviation > _maxHedgeDeviationPercent.ValueDecimal)
                {
                    return;
                }
            }

            _singleLegEntry = futuresSide != null && spotSide == null
                && _futuresMode.ValueString != "Off"
                && _spotMode.ValueString != "Off";

            if (futuresSide != null)
            {
                TryOpenPosition(_futures, futuresSide.Value, futuresVolume);
            }

            if (spotSide != null)
            {
                TryOpenPosition(_spot, spotSide.Value, spotVolume);
            }

            _fundingTimeUtc = times.NextFundingTimeUtc;
        }

        private void CheckSecondLeg()
        {
            if (_checkSecondLeg.ValueString == "Off"
                || _singleLegEntry
                || _futuresMode.ValueString == "Off"
                || _spotMode.ValueString == "Off")
            {
                return;
            }

            Position futuresPosition = GetFirstPosition(_futures);
            Position spotPosition = GetFirstPosition(_spot);
            bool futuresOpened = futuresPosition != null && futuresPosition.State == PositionStateType.Open;
            bool spotOpened = spotPosition != null && spotPosition.State == PositionStateType.Open;

            if (futuresOpened == spotOpened)
            {
                return;
            }

            BotTabSimple openedTab = futuresOpened ? _futures : _spot;
            Position openedPosition = futuresOpened ? futuresPosition : spotPosition;
            BotTabSimple waitingTab = futuresOpened ? _spot : _futures;
            Position waitingPosition = futuresOpened ? spotPosition : futuresPosition;
            FundingExchange exchange = FundingExchange.None;

            if (_futures.Security != null)
            {
                string securityName = FundingSecurityResolver.NormalizeSecurityName(_futures.Security.Name);
                exchange = ResolveExchange(_futures, securityName);
            }

            DateTimeOffset serverTimeUtc = GetServerTimeUtc(exchange);
            DateTimeOffset firstOpenTimeUtc = ConvertServerTimeToUtc(openedPosition.TimeOpen, exchange);

            if (IsSecondLegWaitElapsed(firstOpenTimeUtc, serverTimeUtc, _secondLegWaitSeconds.ValueInt) == false)
            {
                return;
            }

            if (waitingPosition != null && waitingPosition.OpenActive)
            {
                waitingTab.CloseAllOrderToPosition(waitingPosition);
            }

            if (openedPosition.State == PositionStateType.Open && openedPosition.CloseActive == false)
            {
                openedTab.CloseAtMarket(openedPosition, openedPosition.OpenVolume);
            }
        }

        #endregion

        #region Exit logic

        private bool CheckExitConditions()
        {
            bool exitSent = CloseForDataLoss();

            if (exitSent == false)
            {
                exitSent = CloseForMaxHolding();
            }

            if (exitSent == false)
            {
                exitSent = CloseForFundingCandles();
            }

            if (HasOpenPositionOrActiveEntryOrder(_futures) == false
                && HasOpenPositionOrActiveEntryOrder(_spot) == false)
            {
                _fundingTimeUtc = null;
                _singleLegEntry = false;
            }

            return exitSent;
        }

        private bool CloseForDataLoss()
        {
            if (_closeOnDataLoss.ValueBool == false)
            {
                return false;
            }

            Position futuresPosition = GetFirstPosition(_futures);
            Position spotPosition = GetFirstPosition(_spot);
            bool dataLost = (futuresPosition != null && GetReferencePrice(_futures) <= 0)
                || (spotPosition != null && GetReferencePrice(_spot) <= 0);

            if (dataLost == false)
            {
                return false;
            }

            return CloseActualPositions();
        }

        private bool CloseForMaxHolding()
        {
            Position futuresPosition = GetFirstPosition(_futures);
            Position spotPosition = GetFirstPosition(_spot);

            if (futuresPosition == null && spotPosition == null)
            {
                return false;
            }

            FundingExchange exchange = FundingExchange.None;

            if (_futures.Security != null)
            {
                string securityName = FundingSecurityResolver.NormalizeSecurityName(_futures.Security.Name);
                exchange = ResolveExchange(_futures, securityName);
            }

            DateTimeOffset serverTimeUtc = GetServerTimeUtc(exchange);
            bool exitSent = false;

            if (futuresPosition != null && futuresPosition.State == PositionStateType.Open
                && IsMaxHoldingExceeded(ConvertServerTimeToUtc(futuresPosition.TimeOpen, exchange),
                    serverTimeUtc, _maxHoldingMinutes.ValueInt))
            {
                exitSent = ClosePosition(_futures, futuresPosition) || exitSent;
            }

            if (spotPosition != null && spotPosition.State == PositionStateType.Open
                && IsMaxHoldingExceeded(ConvertServerTimeToUtc(spotPosition.TimeOpen, exchange),
                    serverTimeUtc, _maxHoldingMinutes.ValueInt))
            {
                exitSent = ClosePosition(_spot, spotPosition) || exitSent;
            }

            return exitSent;
        }

        private bool CloseForFundingCandles()
        {
            EnsureFundingTimeUtc();

            if (_fundingTimeUtc == null)
            {
                return false;
            }

            FundingExchange exchange = FundingExchange.None;

            if (_futures.Security != null)
            {
                string securityName = FundingSecurityResolver.NormalizeSecurityName(_futures.Security.Name);
                exchange = ResolveExchange(_futures, securityName);
            }

            DateTimeOffset serverTimeUtc = GetServerTimeUtc(exchange);

            if (serverTimeUtc < _fundingTimeUtc.Value)
            {
                return false;
            }

            List<Candle> candles = _futures.CandlesFinishedOnly;

            if (candles == null || candles.Count == 0)
            {
                return false;
            }

            // Candles are stored in ascending order. Scan only from the end back to funding
            // instead of rebuilding the whole history list on every CandleFinishedEvent.
            // Свечи хранятся по возрастанию. Идём с конца до фандинга, а не пересобираем
            // весь список истории на каждом CandleFinishedEvent.
            int completedCount = 0;
            int requiredCount = _exitCandlesAfterFunding.ValueInt;

            for (int i = candles.Count - 1; i >= 0; i--)
            {
                DateTimeOffset candleStartUtc = ConvertServerTimeToUtc(candles[i].TimeStart, exchange);

                if (candleStartUtc < _fundingTimeUtc.Value)
                {
                    break;
                }

                if (candleStartUtc < serverTimeUtc)
                {
                    completedCount++;

                    if (completedCount >= requiredCount)
                    {
                        return CloseActualPositions();
                    }
                }
            }

            return false;
        }

        private void EnsureFundingTimeUtc()
        {
            if (_fundingTimeUtc != null || _futures.Security == null)
            {
                return;
            }

            Position openedPosition = GetEarliestPosition();

            if (openedPosition == null)
            {
                return;
            }

            string securityName = FundingSecurityResolver.NormalizeSecurityName(_futures.Security.Name);
            FundingExchange exchange = ResolveExchange(_futures, securityName);

            if (exchange == FundingExchange.None)
            {
                return;
            }

            DateTimeOffset serverTimeUtc = GetServerTimeUtc(exchange);
            DateTimeOffset positionOpenTimeUtc = ConvertServerTimeToUtc(openedPosition.TimeOpen, exchange);
            WikiFundingHistory history = WikiMaster.GetFundingHistory(securityName,
                FundingExchangeName(exchange), null, serverTimeUtc.UtcDateTime, 50);
            WikiFundingTimes times = WikiMaster.GetFundingTimes(securityName,
                FundingExchangeName(exchange), serverTimeUtc.UtcDateTime, StartProgram);
            List<DateTimeOffset> settledTimes = new List<DateTimeOffset>();

            if (history != null && history.events != null)
            {
                for (int i = 0; i < history.events.Count; i++)
                {
                    if (history.events[i] == null)
                    {
                        continue;
                    }

                    DateTimeOffset? settledTime = ParseFundingEventTime(history.events[i].event_time_utc);

                    if (settledTime != null)
                    {
                        settledTimes.Add(settledTime.Value);
                    }
                }
            }

            _fundingTimeUtc = ResolveFundingTimeUtc(settledTimes, positionOpenTimeUtc,
                times == null ? null : times.NextFundingTimeUtc);
        }

        private Position GetEarliestPosition()
        {
            Position futuresPosition = GetFirstPosition(_futures);
            Position spotPosition = GetFirstPosition(_spot);

            if (futuresPosition == null)
            {
                return spotPosition;
            }

            if (spotPosition == null)
            {
                return futuresPosition;
            }

            return futuresPosition.TimeOpen <= spotPosition.TimeOpen ? futuresPosition : spotPosition;
        }

        private static DateTimeOffset? ParseFundingEventTime(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return null;
            }

            DateTimeOffset result;

            if (DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture,
                DateTimeStyles.RoundtripKind, out result))
            {
                return result;
            }

            return null;
        }

        private bool CloseActualPositions()
        {
            bool exitSent = false;
            List<Position> futuresPositions = _futures.PositionsOpenAll;
            List<Position> spotPositions = _spot.PositionsOpenAll;

            if (futuresPositions != null)
            {
                for (int i = 0; i < futuresPositions.Count; i++)
                {
                    exitSent = ClosePosition(_futures, futuresPositions[i]) || exitSent;
                }
            }

            if (spotPositions != null)
            {
                for (int i = 0; i < spotPositions.Count; i++)
                {
                    exitSent = ClosePosition(_spot, spotPositions[i]) || exitSent;
                }
            }

            return exitSent;
        }

        private bool ClosePosition(BotTabSimple tab, Position position)
        {
            try
            {
                if (position == null || position.State != PositionStateType.Open || position.CloseActive)
                {
                    return false;
                }

                tab.CloseAtMarket(position, position.OpenVolume);
                return true;
            }
            catch (Exception error)
            {
                SendNewLogMessage("FundingSpreadCapture exit error: " + error, LogMessageType.Error);
                return false;
            }
        }

        private static Position GetFirstPosition(BotTabSimple tab)
        {
            List<Position> positions = tab.PositionsOpenAll;
            return positions == null || positions.Count == 0 ? null : positions[0];
        }

        private static bool HasOpenPositionOrActiveEntryOrder(BotTabSimple tab)
        {
            List<Position> positions = tab.PositionsOpenAll;
            return positions != null && positions.Count > 0;
        }

        private void TryOpenPosition(BotTabSimple tab, Side side, decimal volume)
        {
            try
            {
                if (side == Side.Buy)
                {
                    tab.BuyAtMarket(volume);
                }
                else
                {
                    tab.SellAtMarket(volume);
                }
            }
            catch (Exception error)
            {
                SendNewLogMessage("FundingSpreadCapture entry error: " + error, LogMessageType.Error);
            }
        }

        private static decimal GetReferencePrice(BotTabSimple tab)
        {
            decimal price = tab.PriceCenterMarketDepth;

            if (price > 0)
            {
                return price;
            }

            if (tab.PriceBestAsk > 0)
            {
                return tab.PriceBestAsk;
            }

            if (tab.PriceBestBid > 0)
            {
                return tab.PriceBestBid;
            }

            List<Candle> candles = tab.CandlesAll;

            if (candles != null && candles.Count > 0)
            {
                return candles[candles.Count - 1].Close;
            }

            return 0m;
        }

        private static decimal GetExecutablePrice(BotTabSimple tab, Side side, decimal fallbackPrice)
        {
            decimal price = side == Side.Buy ? tab.PriceBestAsk : tab.PriceBestBid;
            return price > 0 ? price : fallbackPrice;
        }

        private decimal GetVolume(BotTabSimple tab)
        {
            if (_volumeType.ValueString == "Contracts")
            {
                return _volume.ValueDecimal;
            }

            decimal price = tab.PriceBestAsk > 0 ? tab.PriceBestAsk : GetReferencePrice(tab);

            if (price <= 0 || tab.Security == null)
            {
                return 0m;
            }

            if (_volumeType.ValueString == "Contract currency")
            {
                decimal lot = tab.Security.Lot > 0 ? tab.Security.Lot : 1m;
                IServerPermission permission = ServerMaster.GetServerPermission(tab.Connector.ServerType);

                if (permission == null || permission.IsUseLotToCalculateProfit == false)
                {
                    lot = 1m;
                }

                return _volume.ValueDecimal / (price * lot);
            }

            if (_volumeType.ValueString == "Deposit percent")
            {
                Portfolio portfolio = tab.Portfolio;

                if (portfolio == null)
                {
                    return 0m;
                }

                decimal assetValue = 0m;

                if (_tradeAssetInPortfolio.ValueString == "Prime")
                {
                    assetValue = portfolio.ValueCurrent;
                }
                else
                {
                    List<PositionOnBoard> positions = portfolio.GetPositionOnBoard();
                    PositionOnBoard asset = positions?.Find(item => item.SecurityNameCode == _tradeAssetInPortfolio.ValueString);

                    if (asset != null)
                    {
                        assetValue = asset.ValueCurrent;
                    }
                }

                if (assetValue == 0)
                {
                    return 0m;
                }

                decimal moneyOnPosition = assetValue * (_volume.ValueDecimal / 100m);
                decimal lot = tab.Security.Lot > 0 ? tab.Security.Lot : 1m;
                decimal volume = moneyOnPosition / price / lot;

                if (tab.Security.UsePriceStepCostToCalculateVolume
                    && tab.Security.PriceStep != tab.Security.PriceStepCost
                    && tab.Security.PriceStep != 0)
                {
                    volume = moneyOnPosition / (price / tab.Security.PriceStep * tab.Security.PriceStepCost);
                }

                return volume;
            }

            return 0m;
        }

        #endregion

        #region Rule helpers

        private DateTimeOffset GetServerTimeUtc(FundingExchange exchange)
        {
            DateTime serverTime = _futures.TimeServerCurrent;

            if (serverTime == DateTime.MinValue)
            {
                serverTime = _spot.TimeServerCurrent;
            }

            if (serverTime == DateTime.MinValue)
            {
                return DateTimeOffset.UtcNow;
            }

            return ConvertServerTimeToUtc(serverTime, exchange);
        }

        private static readonly object _exchangeTimeZoneLocker = new object();

        private static TimeZoneInfo _moexTimeZone;

        private static TimeZoneInfo _utcTimeZone;

        private static TimeZoneInfo GetExchangeTimeZone(FundingExchange exchange)
        {
            if (exchange != FundingExchange.Moex)
            {
                if (_utcTimeZone == null)
                {
                    _utcTimeZone = TimeZoneInfo.Utc;
                }

                return _utcTimeZone;
            }

            if (_moexTimeZone != null)
            {
                return _moexTimeZone;
            }

            lock (_exchangeTimeZoneLocker)
            {
                if (_moexTimeZone == null)
                {
                    try
                    {
                        _moexTimeZone = TimeZoneInfo.FindSystemTimeZoneById("Russian Standard Time");
                    }
                    catch
                    {
                        _moexTimeZone = TimeZoneInfo.Utc;
                    }
                }
            }

            return _moexTimeZone;
        }

        private static DateTimeOffset ConvertServerTimeToUtc(DateTime serverTime, FundingExchange exchange)
        {
            try
            {
                TimeZoneInfo timeZone = GetExchangeTimeZone(exchange);
                DateTime utc = TimeZoneInfo.ConvertTimeToUtc(
                    DateTime.SpecifyKind(serverTime, DateTimeKind.Unspecified), timeZone);
                return new DateTimeOffset(utc);
            }
            catch
            {
                return new DateTimeOffset(DateTime.SpecifyKind(serverTime, DateTimeKind.Utc));
            }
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

            return string.Empty;
        }

        private bool IsCurrentFundingFilterPassed(string securityName, FundingExchange exchange,
            DateTimeOffset serverTimeUtc)
        {
            if (ShouldApplyCurrentFundingFilter(_useCurrentFundingFilter.ValueString, StartProgram) == false)
            {
                return true;
            }

            decimal? current = WikiMaster.GetCurrentFundingRatePercent(securityName,
                FundingExchangeName(exchange), StartProgram);

            if (IsCurrentFundingRateAllowed(current, _minAbsCurrentFundingPercent.ValueDecimal) == false)
            {
                return false;
            }

            DateTime? lastWriteUtc = GetCurrentFundingWriteTimeUtc(securityName, exchange);
            int intervalMinutes = FundingAutoUpdateMaster.GetActiveIntervalMinutes(exchange);
            return IsCurrentFundingTimestampFresh(lastWriteUtc, serverTimeUtc, intervalMinutes);
        }

        private static bool ShouldApplyCurrentFundingFilter(string mode, StartProgram startProgram)
        {
            return mode == "On" && startProgram == StartProgram.IsOsTrader;
        }

        private static bool IsCurrentFundingRateAllowed(decimal? currentFundingRatePercent,
            decimal minAbsCurrentFundingPercent)
        {
            return currentFundingRatePercent != null
                && Math.Abs(currentFundingRatePercent.Value) >= minAbsCurrentFundingPercent;
        }

        private static bool IsCurrentFundingTimestampFresh(DateTime? lastWriteUtc,
            DateTimeOffset serverTimeUtc, int autoUpdateIntervalMinutes)
        {
            if (lastWriteUtc == null)
            {
                return false;
            }

            double maxAgeMinutes = Math.Max(2, autoUpdateIntervalMinutes * 2);
            TimeSpan age = serverTimeUtc - lastWriteUtc.Value;
            return age >= TimeSpan.Zero && age.TotalMinutes <= maxAgeMinutes;
        }

        private static DateTime? GetCurrentFundingWriteTimeUtc(string securityName, FundingExchange exchange)
        {
            string root = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Wiki", "Funding");
            string path = null;

            if (exchange == FundingExchange.Moex)
            {
                path = new OsEngine.Market.FundingLayer.Moex.MoexFundingStore(root).GetFilePath(securityName);
            }
            else if (exchange == FundingExchange.Bybit)
            {
                path = new OsEngine.Market.FundingLayer.Bybit.BybitFundingStore(root).GetFilePath(securityName);
            }
            else if (exchange == FundingExchange.Binance)
            {
                path = new OsEngine.Market.FundingLayer.Binance.BinanceFundingStore(root).GetFilePath(securityName);
            }

            if (path == null || File.Exists(path) == false)
            {
                return null;
            }

            return File.GetLastWriteTimeUtc(path);
        }

        private static DateTimeOffset? ResolveFundingTimeUtc(IEnumerable<DateTimeOffset> settledTimes,
            DateTimeOffset positionOpenTimeUtc, DateTimeOffset? nextFundingTimeUtc)
        {
            DateTimeOffset? result = null;

            if (settledTimes != null)
            {
                foreach (DateTimeOffset settledTime in settledTimes)
                {
                    if (settledTime >= positionOpenTimeUtc
                        && (result == null || settledTime < result.Value))
                    {
                        result = settledTime;
                    }
                }
            }

            if (result != null)
            {
                return result;
            }

            if (nextFundingTimeUtc != null && nextFundingTimeUtc.Value > positionOpenTimeUtc)
            {
                return nextFundingTimeUtc;
            }

            return null;
        }

        private static int CountCompletedCandlesAfterFunding(IEnumerable<DateTimeOffset> candleStartsUtc,
            DateTimeOffset fundingTimeUtc, DateTimeOffset serverTimeUtc)
        {
            int count = 0;

            if (candleStartsUtc == null)
            {
                return count;
            }

            foreach (DateTimeOffset candleStartUtc in candleStartsUtc)
            {
                // Tester/Optimizer delivers a candle at its TimeStart and marks it finished immediately,
                // so the candle with TimeStart == serverTimeUtc is not completed yet. Live candles always
                // finish after their TimeStart, so this filter keeps live exit timing unchanged.
                // Tester/Optimizer отдаёт свечу в её TimeStart и сразу считает завершённой,
                // поэтому свеча с TimeStart == serverTimeUtc ещё не завершена. В реале свеча
                // закрывается позже своего TimeStart, так что тайминг выхода там не меняется.
                if (candleStartUtc >= fundingTimeUtc
                    && candleStartUtc < serverTimeUtc)
                {
                    count++;
                }
            }

            return count;
        }

        private static bool IsMaxHoldingExceeded(DateTimeOffset positionOpenTimeUtc,
            DateTimeOffset serverTimeUtc, int maxHoldingMinutes)
        {
            return (serverTimeUtc - positionOpenTimeUtc).TotalMinutes >= maxHoldingMinutes;
        }

        private static bool AreLastFinishedCandlesSynchronized(List<Candle> futuresCandles, List<Candle> spotCandles)
        {
            if (futuresCandles == null || spotCandles == null
                || futuresCandles.Count == 0 || spotCandles.Count == 0)
            {
                return false;
            }

            Candle futuresCandle = futuresCandles[futuresCandles.Count - 1];
            Candle spotCandle = spotCandles[spotCandles.Count - 1];

            return futuresCandle != null && spotCandle != null
                && futuresCandle.TimeStart == spotCandle.TimeStart;
        }

        private static decimal? CalculateSpreadPercent(decimal futuresPrice, decimal spotPrice,
            decimal futuresPriceCoefficient)
        {
            if (futuresPrice <= 0 || spotPrice <= 0 || futuresPriceCoefficient <= 0)
            {
                return null;
            }

            decimal normalizedFuturesPrice = futuresPrice * futuresPriceCoefficient;
            return (normalizedFuturesPrice - spotPrice) / spotPrice * 100m;
        }

        private static Side? ResolveEntrySide(string mode, decimal spreadPercent, bool isFutures)
        {
            if (mode == "Off")
            {
                return null;
            }

            if (mode == "OnlyLong")
            {
                return Side.Buy;
            }

            if (mode == "OnlyShort")
            {
                return Side.Sell;
            }

            if (mode != "On" || spreadPercent == 0)
            {
                return null;
            }

            if (spreadPercent > 0)
            {
                return isFutures ? Side.Sell : Side.Buy;
            }

            return isFutures ? Side.Buy : Side.Sell;
        }

        /// <summary>
        /// When both active tabs resolve to the same side, the futures (funding) leg is kept
        /// and the spot leg is skipped. Opposite sides form a hedge and both are opened.
        /// Если обе активные вкладки дают одну сторону, фьючерсная (фандинговая) нога остаётся,
        /// спотовая пропускается. Противоположные стороны открываются обе как хедж.
        /// </summary>
        private static bool ShouldSkipSpotLeg(Side? futuresSide, Side? spotSide)
        {
            return futuresSide != null
                && spotSide != null
                && futuresSide.Value == spotSide.Value;
        }

        private static bool IsEntryWindowOpen(DateTimeOffset nextFundingTimeUtc,
            DateTimeOffset serverTimeUtc, int entryWindowSeconds, int minSecondsBeforeFunding)
        {
            double secondsToFunding = (nextFundingTimeUtc - serverTimeUtc).TotalSeconds;
            return secondsToFunding <= entryWindowSeconds
                && secondsToFunding >= minSecondsBeforeFunding;
        }

        private static decimal CalculateBaseExposure(decimal price, decimal volume, decimal lot)
        {
            if (lot <= 0)
            {
                lot = 1m;
            }

            return Math.Abs(price * volume * lot);
        }

        private static decimal CalculateHedgeDeviationPercent(decimal futuresExposure, decimal spotExposure)
        {
            decimal maxExposure = Math.Max(futuresExposure, spotExposure);

            if (maxExposure <= 0)
            {
                return 100m;
            }

            return Math.Abs(futuresExposure - spotExposure) / maxExposure * 100m;
        }

        private static decimal NormalizeVolume(decimal volume, decimal volumeStep, int decimalsVolume)
        {
            if (volume <= 0)
            {
                return 0m;
            }

            if (volumeStep > 0)
            {
                volume = Math.Floor(volume / volumeStep) * volumeStep;
            }

            if (decimalsVolume >= 0)
            {
                volume = Math.Round(volume, decimalsVolume);
            }

            return volume > 0 ? volume : 0m;
        }

        private static bool IsSecondLegWaitElapsed(DateTimeOffset firstOpenTimeUtc,
            DateTimeOffset serverTimeUtc, int secondLegWaitSeconds)
        {
            if (firstOpenTimeUtc == DateTimeOffset.MinValue)
            {
                return false;
            }

            return (serverTimeUtc - firstOpenTimeUtc).TotalSeconds >= secondLegWaitSeconds;
        }

        private FundingExchange ResolveExchange(BotTabSimple tab, string securityName)
        {
            if (tab.Connector != null && tab.Connector.MyServer != null)
            {
                if (tab.Connector.MyServer is OsEngine.Market.Servers.Tester.TesterServer testerServer)
                {
                    _resolver.EnsureSetLoaded(testerServer.SourceDataType == OsEngine.Market.Servers.Tester.TesterSourceDataType.Set
                        ? testerServer.ActiveSet : null);
                }
                else if (tab.Connector.MyServer is OsEngine.Market.Servers.Optimizer.OptimizerServer optimizerServer)
                {
                    _resolver.EnsureSetLoaded(optimizerServer.SourceDataType == OsEngine.Market.Servers.Tester.TesterSourceDataType.Set
                        ? optimizerServer.ActiveSet : null);
                }
            }

            ServerType serverType = tab.Connector == null ? ServerType.None : tab.Connector.ServerType;
            return _resolver.ResolveExchange(tab.Security.NameClass, securityName, _fundingExchange.ValueString, serverType);
        }

        #endregion

        #region Cleanup

        private void FundingSpreadCapture_DeleteEvent()
        {
            try
            {
                if (_closeOnShutdown.ValueBool)
                {
                    CloseActualPositions();
                }

                RemoveAutoUpdate();

                if (_futures != null)
                {
                    _futures.CandleFinishedEvent -= _futures_CandleFinishedEvent;
                }

                if (_spot != null)
                {
                    _spot.CandleFinishedEvent -= _spot_CandleFinishedEvent;
                }

                if (_downloadFundingHistory != null)
                {
                    _downloadFundingHistory.UserClickOnButtonEvent -= _downloadFundingHistory_UserClickOnButtonEvent;
                }

                ParametrsChangeByUser -= FundingSpreadCapture_ParametrsChangeByUser;
                DeleteEvent -= FundingSpreadCapture_DeleteEvent;
            }
            catch (Exception error)
            {
                SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        #endregion
    }
}
