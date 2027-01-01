/*
 * Your rights to use code governed by this license https://github.com/AlexWan/OsEngine/blob/master/LICENSE
 * Ваши права на использование кода регулируются данной лицензией http://o-s-a.net/doc/license_simple_engine.pdf
*/

using OsEngine.Entity;
using OsEngine.Language;
using OsEngine.Logging;
using OsEngine.Market;
using OsEngine.Market.Servers;
using OsEngine.OsTrader.Panels.Tab;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;

namespace OsEngine.OsTrader.Grids
{
    public class TradeGrid
    {
        #region Service

        public TradeGrid(StartProgram startProgram, BotTabSimple tab, int number)
        {
            Tab = tab;
            Number = number;

            if (Tab.ManualPositionSupport != null)
            {
                Tab.ManualPositionSupport.DisableManualSupport();
            }

            Tab.NewTickEvent += Tab_NewTickEvent;
            Tab.PositionOpeningSuccesEvent += Tab_PositionOpeningSuccesEvent;
            Tab.PositionClosingSuccesEvent += Tab_PositionClosingSuccesEvent;
            Tab.PositionStopActivateEvent += Tab_PositionStopActivateEvent;
            Tab.Connector.TestStartEvent += Connector_TestStartEvent;

            Tab.PositionOpeningFailEvent += Tab_PositionOpeningFailEvent;
            Tab.PositionClosingFailEvent += Tab_PositionClosingFailEvent;

            Tab.MyTradeEvent += Tab_MyTradeEvent;

            StartProgram = startProgram;

            NonTradePeriods = new TradeGridNonTradePeriods(tab.TabName + "Grid" + number);
            NonTradePeriods.LogMessageEvent += SendNewLogMessage;

            StopBy = new TradeGridStopBy();
            StopBy.LogMessageEvent += SendNewLogMessage;

            StopAndProfit = new TradeGridStopAndProfit();
            StopAndProfit.LogMessageEvent += SendNewLogMessage;

            AutoStarter = new TradeGridAutoStarter();
            AutoStarter.LogMessageEvent += SendNewLogMessage;

            GridCreator = new TradeGridCreator();
            GridCreator.LogMessageEvent += SendNewLogMessage;
            GridCreator.LinesMutatedEvent += InvalidateGridState;

            ErrorsReaction = new TradeGridErrorsReaction(this);
            ErrorsReaction.LogMessageEvent += SendNewLogMessage;

            TrailingUp = new TrailingUp(this);
            TrailingUp.LogMessageEvent += SendNewLogMessage;

            if (StartProgram == StartProgram.IsOsTrader)
            {
                Thread worker = new Thread(ThreadWorkerPlace);
                worker.Name = "GridThread." + tab.TabName;
                worker.Start();

                RegimeLogicEntry = TradeGridLogicEntryRegime.OncePerSecond;
                AutoClearJournalIsOn = true;
            }
            else
            {
                RegimeLogicEntry = TradeGridLogicEntryRegime.OnTrade;
                AutoClearJournalIsOn = false;
            }
        }

        public StartProgram StartProgram;

        public int Number;

        public BotTabSimple Tab;

        public TradeGridNonTradePeriods NonTradePeriods;

        public TradeGridStopBy StopBy;

        public TradeGridStopAndProfit StopAndProfit;

        public TradeGridAutoStarter AutoStarter;

        public TradeGridCreator GridCreator;

        public TradeGridErrorsReaction ErrorsReaction;

        public TrailingUp TrailingUp;

        public string GetSaveString()
        {
            string result = "";

            // settings prime

            result += Number + "@";
            result += GridType + "@";
            result += Regime + "@";
            result += RegimeLogicEntry + "@";
            result += AutoClearJournalIsOn + "@";
            result += MaxClosePositionsInJournal + "@";
            result += MaxOpenOrdersInMarket + "@";
            result += MaxCloseOrdersInMarket + "@";
            result += _firstTradePrice + "@";
            result += _openPositionsBySession + "@";
            result += _firstTradeTime.ToString(CultureInfo.InvariantCulture) + "@";
            result += DelayInReal + "@";
            result += CheckMicroVolumes + "@";
            result += MaxDistanceToOrdersPercent + "@";
            result += OpenOrdersMakerOnly + "@";
            result += CloseForcedRegimeOrderType.ToString() + "@";
            result += MakerHysteresisTicks + "@";
            result += "@";

            result += "%";

            // non trade periods
            result += NonTradePeriods.GetSaveString();
            result += "%";

            // trade days
            result += "";
            result += "%";

            // stop grid by event
            result += StopBy.GetSaveString();
            result += "%";

            // grid lines creation and storage
            result += GridCreator.GetSaveString();
            result += "%";

            // stop and profit 
            result += StopAndProfit.GetSaveString();
            result += "%";

            // auto start
            result += AutoStarter.GetSaveString();
            result += "%";

            // errors reaction
            result += ErrorsReaction.GetSaveString();
            result += "%";

            // trailing up / down
            result += TrailingUp.GetSaveString();
            result += "%";

            return result;
        }

        public void LoadFromString(string value)
        {
            try
            {
                string[] array = value.Split('%');

                string[] values = array[0].Split('@');

                // settings prime

                Number = Convert.ToInt32(values[0]);
                Enum.TryParse(values[1], out GridType);
                Enum.TryParse(values[2], out _regime);
                Enum.TryParse(values[3], out RegimeLogicEntry);
                AutoClearJournalIsOn = Convert.ToBoolean(values[4]);
                MaxClosePositionsInJournal = Convert.ToInt32(values[5]);
                MaxOpenOrdersInMarket = Convert.ToInt32(values[6]);
                MaxCloseOrdersInMarket = Convert.ToInt32(values[7]);
                _firstTradePrice = values[8].ToDecimal();
                _openPositionsBySession = Convert.ToInt32(values[9]);
                _firstTradeTime = Convert.ToDateTime(values[10], CultureInfo.InvariantCulture);

                try
                {
                    DelayInReal = Convert.ToInt32(values[11]);
                    CheckMicroVolumes = Convert.ToBoolean(values[12]);
                }
                catch
                {
                    DelayInReal = 500;
                    CheckMicroVolumes = true;
                }

                try
                {
                    MaxDistanceToOrdersPercent = values[13].ToDecimal();
                }
                catch
                {
                    MaxDistanceToOrdersPercent = 1.5m;
                }

                try
                {
                    OpenOrdersMakerOnly = Convert.ToBoolean(values[14]);
                }
                catch
                {
                    OpenOrdersMakerOnly = true;
                }

                try
                {
                    Enum.TryParse(values[15], out CloseForcedRegimeOrderType);
                }
                catch
                {
                    CloseForcedRegimeOrderType = OrderPriceType.Market;
                }

                try
                {
                    MakerHysteresisTicks = Convert.ToInt32(values[16]);
                }
                catch
                {
                    MakerHysteresisTicks = 2;
                }

                // non trade periods
                NonTradePeriods.LoadFromString(array[1]);

                // trade days
                // removed

                // stop grid by event
                StopBy.LoadFromString(array[3]);

                // grid lines creation and storage
                GridCreator.LoadFromString(array[4]);

                // stop and profit 
                StopAndProfit.LoadFromString(array[5]);

                // auto start
                AutoStarter.LoadFromString(array[6]);

                // errors reaction
                ErrorsReaction.LoadFromString(array[7]);

                // trailing up / down
                TrailingUp.LoadFromString(array[8]);
            }
            catch (Exception e)
            {
                SendNewLogMessage(e.ToString(), LogMessageType.Error);
            }
        }

        public void Delete()
        {
            _isDeleted = true;

            if (Tab != null)
            {
                Tab.NewTickEvent -= Tab_NewTickEvent;
                Tab.PositionOpeningSuccesEvent -= Tab_PositionOpeningSuccesEvent;
                Tab.PositionClosingSuccesEvent -= Tab_PositionClosingSuccesEvent;
                Tab.PositionStopActivateEvent -= Tab_PositionStopActivateEvent;
                Tab.Connector.TestStartEvent -= Connector_TestStartEvent;
                Tab.PositionOpeningFailEvent -= Tab_PositionOpeningFailEvent;
                Tab.PositionClosingFailEvent -= Tab_PositionClosingFailEvent;
                Tab.MyTradeEvent -= Tab_MyTradeEvent;

                Tab = null;
            }

            if (NonTradePeriods != null)
            {
                NonTradePeriods.LogMessageEvent -= SendNewLogMessage;
                NonTradePeriods.Delete();
                NonTradePeriods = null;
            }

            if (StopBy != null)
            {
                StopBy.LogMessageEvent -= SendNewLogMessage;
                StopBy = null;
            }

            if (StopAndProfit != null)
            {
                StopAndProfit.LogMessageEvent -= SendNewLogMessage;
                StopAndProfit = null;
            }

            if (AutoStarter != null)
            {
                AutoStarter.LogMessageEvent -= SendNewLogMessage;
                AutoStarter = null;
            }

            if (GridCreator != null)
            {
                GridCreator.LogMessageEvent -= SendNewLogMessage;
                GridCreator.LinesMutatedEvent -= InvalidateGridState;
                GridCreator = null;
            }

            if (ErrorsReaction != null)
            {
                ErrorsReaction.LogMessageEvent -= SendNewLogMessage;
                ErrorsReaction.Delete();
                ErrorsReaction = null;
            }

            if (TrailingUp != null)
            {
                TrailingUp.LogMessageEvent -= SendNewLogMessage;
                TrailingUp.Delete();
                TrailingUp = null;
            }
        }

        /// <summary>
        /// Stop the worker loop and cut the tab feeds. Called before the UI segment of robot deletion
        /// </summary>
        public void MarkDeleting()
        {
            _isDeleted = true;

            Regime = TradeGridRegime.Off;

            if (Tab != null)
            {
                Tab.NewTickEvent -= Tab_NewTickEvent;
                Tab.PositionOpeningSuccesEvent -= Tab_PositionOpeningSuccesEvent;
                Tab.PositionClosingSuccesEvent -= Tab_PositionClosingSuccesEvent;
                Tab.PositionStopActivateEvent -= Tab_PositionStopActivateEvent;
                Tab.PositionOpeningFailEvent -= Tab_PositionOpeningFailEvent;
                Tab.PositionClosingFailEvent -= Tab_PositionClosingFailEvent;
                Tab.MyTradeEvent -= Tab_MyTradeEvent;
                Tab.OrderUpdateEvent -= Tab_OrderUpdateEvent;
            }
        }

        public void Save()
        {
            if (NeedToSaveEvent != null)
            {
                NeedToSaveEvent();
            }
        }

        public void RePaintGrid()
        {
            // A deleted grid must never marshal a repaint into a possibly blocked UI thread
            if (_isDeleted == false && RePaintSettingsEvent != null)
            {
                RePaintSettingsEvent();
            }
        }

        public void FullRePaintGrid()
        {
            if (_isDeleted == false && FullRePaintGridEvent != null)
            {
                FullRePaintGridEvent();
            }
        }

        private void Connector_TestStartEvent()
        {
            try
            {
                List<TradeGridLine> lines = GridCreator.Lines;

                if (lines == null)
                {
                    return;
                }

                for (int i = 0; i < lines.Count; i++)
                {
                    lines[i].Position = null;
                    lines[i].PositionNum = 0;
                }
            }
            catch (Exception e)
            {
                SendNewLogMessage(e.ToString(), LogMessageType.Error);
            }
        }

        private void Tab_PositionClosingFailEvent(Position position)
        {
            try
            {
                if (Regime != TradeGridRegime.Off)
                {
                    bool isInArray = false;

                    for (int i = 0; i < GridCreator.Lines.Count; i++)
                    {
                        TradeGridLine line = GridCreator.Lines[i];

                        if (line.Position != null
                            && line.Position.Number == position.Number)
                        {
                            isInArray = true;
                            break;
                        }
                    }

                    if (isInArray)
                    {
                        ErrorsReaction.PositionClosingFailEvent(position);
                    }
                }
            }
            catch (Exception e)
            {
                SendNewLogMessage(e.ToString(), LogMessageType.Error);
            }
        }

        private void Tab_PositionOpeningFailEvent(Position position)
        {
            InvalidateGridState();

            try
            {
                if (Regime != TradeGridRegime.Off)
                {
                    bool isInArray = false;

                    for (int i = 0; i < GridCreator.Lines.Count; i++)
                    {
                        TradeGridLine line = GridCreator.Lines[i];

                        if (line.Position != null
                            && line.Position.Number == position.Number)
                        {
                            isInArray = true;
                            break;
                        }
                    }

                    if (isInArray)
                    {
                        ErrorsReaction.PositionOpeningFailEvent(position);
                    }
                }
            }
            catch (Exception e)
            {
                SendNewLogMessage(e.ToString(), LogMessageType.Error);
            }
        }

        public event Action NeedToSaveEvent;

        public event Action RePaintSettingsEvent;

        public event Action FullRePaintGridEvent;

        #endregion

        #region Settings Prime

        public TradeGridPrimeType GridType;

        public TradeGridRegime Regime
        {
            get
            {
                return _regime;
            }
            set
            {
                if (_regime == value)
                {
                    return;
                }

                _regime = value;

                // The delete path may run while the UI thread is blocked: repaint must never marshal into it
                if (_isDeleted == false)
                {
                    if (FullRePaintGridEvent != null)
                    {
                        FullRePaintGridEvent();
                    }

                    if (RePaintSettingsEvent != null)
                    {
                        RePaintSettingsEvent();
                    }
                }
            }
        }
        private TradeGridRegime _regime;

        public TradeGridLogicEntryRegime RegimeLogicEntry;

        public bool AutoClearJournalIsOn;

        public int MaxClosePositionsInJournal = 100;

        public int MaxOpenOrdersInMarket = 5;

        public int MaxCloseOrdersInMarket = 5;

        public int DelayInReal = 500;

        public bool CheckMicroVolumes = true;

        public decimal MaxDistanceToOrdersPercent = 0;

        public bool OpenOrdersMakerOnly = true;

        // Active orders within this band are held in need to stop cancel/re-place churn at the maker boundary.
        public int MakerHysteresisTicks = 2;

        public OrderPriceType CloseForcedRegimeOrderType = OrderPriceType.Market;

        #endregion

        #region Grid managment

        public void CreateNewGridSafe()
        {
            try
            {
                if (Regime != TradeGridRegime.Off &&
                    GridCreator.Lines != null
                    && GridCreator.Lines.Count > 0)
                {
                    // Сетка включена. Есть линии. Запрет
                    CustomMessageBoxUi ui = new CustomMessageBoxUi(OsLocalization.Trader.Label510);
                    ui.Show();
                    return;
                }
                if (HaveOpenPositionsByGrid == true)
                {
                    // По сетке есть открытые позиции. Запрет
                    CustomMessageBoxUi ui = new CustomMessageBoxUi(OsLocalization.Trader.Label511);
                    ui.Show();
                    return;
                }

                if (Tab.IsConnected == false
                    || Tab.IsReadyToTrade == false)
                {
                    // По сетке не подключены данные. Запрет
                    CustomMessageBoxUi ui = new CustomMessageBoxUi(OsLocalization.Trader.Label512);
                    ui.Show();
                    return;
                }

                if (GridCreator.LineCountStart <= 0)
                {
                    // Количество линий в сетке не установлено. Запрет
                    CustomMessageBoxUi ui = new CustomMessageBoxUi(OsLocalization.Trader.Label514);
                    ui.Show();
                    return;
                }

                if (GridCreator.LineStep <= 0)
                {
                    // Шаг сетки не указан. Запрет
                    CustomMessageBoxUi ui = new CustomMessageBoxUi(OsLocalization.Trader.Label515);
                    ui.Show();
                    return;
                }

                if (GridType == TradeGridPrimeType.MarketMaking
                    && GridCreator.ProfitStep <= 0)
                {
                    // Шаг сетки для профита не указан. Запрет
                    CustomMessageBoxUi ui = new CustomMessageBoxUi(OsLocalization.Trader.Label516);
                    ui.Show();
                    return;
                }

                if (GridCreator.StartVolume <= 0)
                {
                    // Стартовый объём не указан. Запрет
                    CustomMessageBoxUi ui = new CustomMessageBoxUi(OsLocalization.Trader.Label517);
                    ui.Show();
                    return;
                }

                if (GridCreator.StepMultiplicator <= 0)
                {
                    // Мультипликатор шага ноль. Запрет
                    CustomMessageBoxUi ui = new CustomMessageBoxUi(OsLocalization.Trader.Label518);
                    ui.Show();
                    return;
                }

                if (GridType == TradeGridPrimeType.MarketMaking
                    && GridCreator.ProfitMultiplicator <= 0)
                {
                    // Мультипликатор профита ноль. Запрет
                    CustomMessageBoxUi ui = new CustomMessageBoxUi(OsLocalization.Trader.Label519);
                    ui.Show();
                    return;
                }

                if (GridCreator.MartingaleMultiplicator <= 0)
                {
                    // Мультипликатор объёма ноль. Запрет
                    CustomMessageBoxUi ui = new CustomMessageBoxUi(OsLocalization.Trader.Label520);
                    ui.Show();
                    return;
                }

                if (GridCreator.Lines.Count > 0)
                {
                    AcceptDialogUi ui = new AcceptDialogUi(OsLocalization.Trader.Label522);

                    ui.ShowDialog();

                    if (ui.UserAcceptAction == false)
                    {
                        return;
                    }
                }

                GridCreator.CreateNewGrid(Tab, GridType);
                Save();
            }
            catch (Exception e)
            {
                SendNewLogMessage(e.ToString(), LogMessageType.Error);
            }
        }

        public void DeleteGrid()
        {
            try
            {
                if (HaveOpenPositionsByGrid == true
                    && StartProgram == StartProgram.IsOsTrader)
                {
                    CustomMessageBoxUi ui = new CustomMessageBoxUi(OsLocalization.Trader.Label524);
                    ui.Show();
                    return;
                }

                GridCreator.DeleteGrid();
                Save();
            }
            catch (Exception e)
            {
                SendNewLogMessage(e.ToString(), LogMessageType.Error);
            }
        }

        private bool _isDeleted;

        public void CreateNewLine()
        {
            try
            {
                GridCreator.CreateNewLine();

                Save();
            }
            catch (Exception e)
            {
                SendNewLogMessage(e.ToString(), LogMessageType.Error);
            }
        }

        public void RemoveSelected(List<int> numbers)
        {
            try
            {
                for (int i = numbers.Count - 1; i > -1; i--)
                {
                    int curNumber = numbers[i];

                    if (curNumber >= GridCreator.Lines.Count)
                    {
                        continue;
                    }

                    TradeGridLine line = GridCreator.Lines[curNumber];

                    if (line.Position != null
                        && line.Position.OpenActive
                        && CanCancel(line.Position.OpenOrders[^1]))
                    {
                        Tab.CloseOrder(line.Position.OpenOrders[^1]);
                    }
                }

                GridCreator.RemoveSelected(numbers);
                Save();
            }
            catch (Exception e)
            {
                SendNewLogMessage(e.ToString(), LogMessageType.Error);
            }
        }

        #endregion

        #region Trade logic. Entry in logic

        private void Tab_NewTickEvent(Trade trade)
        {
            if (_isDeleted == true)
            {
                return;
            }
            if (RegimeLogicEntry == TradeGridLogicEntryRegime.OnTrade)
            {
                Process();
            }
        }

        private void ThreadWorkerPlace()
        {
            while (true)
            {
                try
                {
                    Thread.Sleep(1000);

                    if (_isDeleted == true)
                    {
                        return;
                    }

                    if (RegimeLogicEntry == TradeGridLogicEntryRegime.OncePerSecond)
                    {
                        Process();
                    }

                    if (_needToSave)
                    {
                        _needToSave = false;
                        Save();
                    }
                }
                catch (Exception e)
                {
                    Thread.Sleep(1000);

                    try
                    {
                        SendNewLogMessage(e.ToString(), LogMessageType.Error);
                    }
                    catch
                    {
                        ServerMaster.SendNewLogMessage(e.ToString(), LogMessageType.Error);
                    }
                }
            }
        }

        private void Tab_PositionOpeningSuccesEvent(Position position)
        {
            InvalidateGridState();

            if (Regime != TradeGridRegime.Off)
            {

                bool isInArray = false;

                for (int i = 0; i < GridCreator.Lines.Count; i++)
                {
                    TradeGridLine line = GridCreator.Lines[i];

                    if (line.Position != null
                        && line.Position.Number == position.Number)
                    {
                        isInArray = true;
                        break;
                    }
                }

                if (isInArray)
                {
                    _openPositionsBySession++;
                    _needToSave = true;
                }
            }

            if (Regime == TradeGridRegime.On)
            {
                _firstPositionIsOpen = true;
            }
            else
            {
                _firstPositionIsOpen = false;
            }
        }

        private void Tab_PositionClosingSuccesEvent(Position position)
        {
            if (Regime == TradeGridRegime.On)
            {
                _firstPositionIsOpen = true;
            }
            else
            {
                _firstPositionIsOpen = false;
            }
        }

        private void Tab_MyTradeEvent(MyTrade trade)
        {
            if (IsGridOpeningTrade(trade))
            {
                InvalidateGridState();
            }
        }

        // Opening-side fills invalidate the average cache, closing-side trades must not.
        private bool IsGridOpeningTrade(MyTrade trade)
        {
            if (trade.Side != GridCreator.GridSide)
            {
                return false;
            }

            List<Position> positions = GetPositionByGrid();

            if (positions.Count == 0)
            {
                return true;
            }

            // Unattributable trades invalidate conservatively: over-invalidation is harmless, stale average is not.
            if (string.IsNullOrEmpty(trade.NumberOrderParent))
            {
                return true;
            }

            for (int i = 0; i < positions.Count; i++)
            {
                List<Order> openOrders = positions[i].OpenOrders;

                if (openOrders == null)
                {
                    continue;
                }

                for (int j = 0; j < openOrders.Count; j++)
                {
                    if (openOrders[j] != null
                        && openOrders[j].NumberMarket == trade.NumberOrderParent)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        // Inert handler: order state changes must not invalidate the average entry cache.
        private void Tab_OrderUpdateEvent(Order order)
        {
        }

        private bool _needToSave;

        #endregion

        #region Trade logic. Main logic tree

        private DateTime _vacationTime;

        private void Process()
        {
            if (Tab.IsConnected == false
                || Tab.IsReadyToTrade == false)
            {
                return;
            }

            if (Tab.CandlesAll == null
                || Tab.CandlesAll.Count == 0)
            {
                return;
            }

            if (GridCreator.Lines == null
                || GridCreator.Lines.Count == 0)
            {
                return;
            }

            if (Tab.EventsIsOn == false)
            {
                return;
            }

            if (MainWindow.ProccesIsWorked == false)
            {
                return;
            }

            if (StartProgram == StartProgram.IsOsTrader)
            {
                if (Tab.IsNonTradePeriodInConnector == true)
                {
                    return;
                }
            }

            if (StartProgram == StartProgram.IsOsTrader
               && ErrorsReaction.WaitOnStartConnectorIsOn == true)
            {
                IServer server = Tab.Connector.MyServer;

                if (server.GetType().BaseType.Name == "AServer")
                {
                    AServer aServer = (AServer)server;
                    if (ErrorsReaction.AwaitOnStartConnector(aServer) == true)
                    {
                        return;
                    }
                }
            }

            if (StartProgram == StartProgram.IsOsTrader)
            {// сбрасываем кол-во ошибок по утрам и на старте сессии

                if (ErrorsReaction.TryResetErrorsAtStartOfDay(Tab.TimeServerCurrent) == true)
                {
                    Save();
                }
            }

            TradeGridRegime baseRegime = Regime;

            // 1 Авто-старт сетки, если выключено
            if (baseRegime == TradeGridRegime.Off ||
                baseRegime == TradeGridRegime.OffAndCancelOrders)
            {
                _firstPositionIsOpen = false;

                if (StartProgram == StartProgram.IsOsTrader)
                {
                    if (_vacationTime > DateTime.Now)
                    {
                        return;
                    }
                }

                if (_openPositionsBySession != 0)
                {
                    _openPositionsBySession = 0;
                    _needToSave = true;
                }
                if (_firstTradePrice != 0)
                {
                    _firstTradePrice = 0;
                    _needToSave = true;
                }

                if (_firstTradeTime != DateTime.MinValue)
                {
                    _firstTradeTime = DateTime.MinValue;
                    _needToSave = true;
                }

                _firstStopIsActivate = false;

                if (ErrorsReaction.FailCancelOrdersCountFact != 0
                    || ErrorsReaction.FailOpenOrdersCountFact != 0)
                {
                    ErrorsReaction.FailCancelOrdersCountFact = 0;
                    ErrorsReaction.FailOpenOrdersCountFact = 0;
                    _needToSave = true;
                }

                if (GridType == TradeGridPrimeType.OpenPosition)
                {
                    TryDeleteDonePositions();
                }

                if (baseRegime == TradeGridRegime.OffAndCancelOrders)
                {
                    TryFindPositionsInJournalAfterReconnect();
                }

                // отзываем ордера с рынка

                if (HaveOrdersTryToCancelLastSecond())
                {
                    return;
                }

                if (baseRegime == TradeGridRegime.OffAndCancelOrders)
                {
                    int countRejectOrders = TryCancelClosingOrders();

                    if (countRejectOrders > 0)
                    {
                        _vacationTime = DateTime.Now.AddMilliseconds(DelayInReal * countRejectOrders);
                        return;
                    }

                    countRejectOrders = TryCancelOpeningOrders();

                    if (countRejectOrders > 0)
                    {
                        _vacationTime = DateTime.Now.AddMilliseconds(DelayInReal * countRejectOrders);
                        return;
                    }
                }

                // проверяем работу авто-стартера, если он включен

                if (AutoStarter.AutoStartRegime == TradeGridAutoStartRegime.Off
                    && AutoStarter.StartGridByTimeOfDayIsOn == false)
                {
                    return;
                }

                DateTime serverTime = Tab.TimeServerCurrent;

                TradeGridRegime nonTradePeriodsRegime = NonTradePeriods.GetNonTradePeriodsRegime(serverTime);

                if (nonTradePeriodsRegime != TradeGridRegime.On)
                { // авто-старт не может быть включен, если сейчас не торговый период
                    return;
                }

                if (AutoStarter.HaveEventToStart(this))
                {
                    if (AutoStarter.RebuildGridRegime == GridAutoStartShiftFirstPriceRegime.On_FullRebuild)
                    {// пересобираем сетку полностью
                        decimal newPriceStart = AutoStarter.GetNewGridPriceStart(this);

                        if (newPriceStart != 0)
                        {
                            GridCreator.FirstPrice = newPriceStart;
                            GridCreator.CreateNewGrid(Tab, GridType);
                            Save();
                            FullRePaintGrid();
                        }
                    }
                    else if (AutoStarter.RebuildGridRegime == GridAutoStartShiftFirstPriceRegime.On_ShiftOnNewPrice)
                    {// просто сдвигаем сетку на новую цену

                        decimal newPriceStart = AutoStarter.GetNewGridPriceStart(this);

                        if (newPriceStart != 0)
                        {
                            AutoStarter.ShiftGridOnNewPrice(newPriceStart, this);
                            Save();
                            FullRePaintGrid();
                        }
                    }

                    baseRegime = TradeGridRegime.On;
                    Regime = TradeGridRegime.On;
                    Save();
                    RePaintGrid();
                }
                else
                {
                    return;
                }
            }

            // 2 проверяем ошибки и реагируем на них

            if (StartProgram == StartProgram.IsOsTrader)
            {
                ErrorsReaction.TryProcessCloseOrdersRecovery(DateTime.Now);

                TradeGridRegime reaction = ErrorsReaction.GetReactionOnErrors(this);

                if (reaction != TradeGridRegime.On)
                {
                    ErrorsReaction.FailCancelOrdersCountFact = 0;
                    ErrorsReaction.FailOpenOrdersCountFact = 0;
                    baseRegime = reaction;
                    Regime = reaction;

                    if(AutoStarter.AutoStartRegime != TradeGridAutoStartRegime.Off
                        || AutoStarter.StartGridByTimeOfDayIsOn == true)
                    {// Отключаем авто-стартер, если выключаемся по ошибкам
                        if (AutoStarter.AutoStartRegime != TradeGridAutoStartRegime.Off)
                        {
                            AutoStarter.AutoStartRegime = TradeGridAutoStartRegime.Off;
                        }

                        if (AutoStarter.StartGridByTimeOfDayIsOn == true)
                        {
                            AutoStarter.StartGridByTimeOfDayIsOn = false;
                        }

                        string message = "AutoStarter is OFF";
                        SendNewLogMessage(message, LogMessageType.Error);
                    }

                    Save();
                    RePaintGrid();
                }
            }

            // 3 проверяем ожидание в бою. Только что были отозваны или выставлены N кол-во ордеров

            if (StartProgram == StartProgram.IsOsTrader)
            {
                if (_vacationTime > DateTime.Now)
                {
                    return;
                }
            }

            // 4 проверяем наличие ордеров без номеров в маркете. Для медленных подключений

            if (StartProgram == StartProgram.IsOsTrader)
            {
                if (HaveOrdersWithNoMarketOrders())
                {
                    return;
                }

                if (HaveOrdersTryToCancelLastSecond())
                {
                    return;
                }
            }

            // 5 попытка смены режима если блокировано по времени или по дням

            if (baseRegime != TradeGridRegime.Off)
            {
                DateTime serverTime = Tab.TimeServerCurrent;

                if (serverTime == DateTime.MinValue)
                {
                    if (_serverTimeMissingLogged == false)
                    {
                        _serverTimeMissingLogged = true;

                        string message = "Server time is not received yet. \n";
                        message += "Grid trading is suspended until first data from the server.";

                        SendNewLogMessage(message, LogMessageType.Error);
                    }
                }
                else
                {
                    _serverTimeMissingLogged = false;
                }

                TradeGridRegime nonTradePeriodsRegime = NonTradePeriods.GetNonTradePeriodsRegime(serverTime);

                if (nonTradePeriodsRegime != TradeGridRegime.On)
                {
                    baseRegime = nonTradePeriodsRegime;

                    if (baseRegime == TradeGridRegime.CloseForced)
                    {
                        Regime = baseRegime;
                        Save();
                        RePaintGrid();
                    }
                }
            }

            // 6 попытка смены режима по остановке торгов

            if (baseRegime == TradeGridRegime.On)
            {
                TradeGridRegime stopByRegime = StopBy.GetRegime(this, Tab);

                if (stopByRegime != TradeGridRegime.On)
                {
                    baseRegime = stopByRegime;
                    Regime = stopByRegime;
                    Save();
                    RePaintGrid();
                }
            }

            // 7 попытка сместить сетку

            if (baseRegime == TradeGridRegime.On)
            {
                if (TrailingUp.TryTrailingGrid())
                {
                    _needToSave = true;
                    RePaintGrid();
                    FullRePaintGrid();
                }

                // sole consumer of AnchorRefreshedNeeded: the transient refresh signal is transferred
                // into _needToSave here and reset, no Save from the checks thread

                if (TrailingUp.AnchorRefreshedNeeded)
                {
                    TrailingUp.AnchorRefreshedNeeded = false;
                    _needToSave = true;
                }
            }

            // 8 вход в различную логику различных сеток

            if (baseRegime == TradeGridRegime.On
                || baseRegime == TradeGridRegime.CloseOnly
                || baseRegime == TradeGridRegime.CloseForced)
            {
                if (GridType == TradeGridPrimeType.MarketMaking)
                {
                    GridTypeMarketMakingLogic(baseRegime);
                }
                else if (GridType == TradeGridPrimeType.OpenPosition)
                {
                    GridTypeOpenPositionLogic(baseRegime);
                }
            }
            else if (baseRegime == TradeGridRegime.OffAndCancelOrders)
            {
                TryFindPositionsInJournalAfterReconnect();

                int countRejectOrders = TryCancelClosingOrders();

                if (countRejectOrders > 0)
                {
                    _vacationTime = DateTime.Now.AddMilliseconds(DelayInReal * countRejectOrders);
                    return;
                }

                countRejectOrders = TryCancelOpeningOrders();

                if (countRejectOrders > 0)
                {
                    _vacationTime = DateTime.Now.AddMilliseconds(DelayInReal * countRejectOrders);
                    return;
                }
            }
        }

        #endregion

        #region Open Position end logic

        private void GridTypeOpenPositionLogic(TradeGridRegime baseRegime)
        {
            if (_firstStopIsActivate == true)
            {
                // Market hours keep the pause identical in the tester and live trading; the wall clock depends on machine load.
                DateTime serverTimeNow = Tab.TimeServerCurrent;

                // A missing server clock never advances the pause, so it is treated as expired and trading stops.
                bool pauseIsOver = serverTimeNow == DateTime.MinValue
                    || _firstStopActivateTime.AddSeconds(5) < serverTimeNow;

                if (pauseIsOver)
                {
                    string message = "First stop by grid is activate. \n";
                    message += "Stop trading" + "\n";
                    message += "New regime: CloseForced";

                    SendNewLogMessage(message, LogMessageType.Signal);

                    Regime = TradeGridRegime.CloseForced;
                    Save();
                    RePaintGrid();
                    _firstStopIsActivate = false;
                    _vacationTime = DateTime.Now.AddSeconds(5);
                }
                else
                {
                    return;
                }
            }

            // 1 сверям позиции в журнале и в сетке

            TryFindPositionsInJournalAfterReconnect();
            TryDeleteOpeningFailPositions();

            // 2 удаляем ордера стоящие не на своём месте

            int countRejectOrders = TryRemoveWrongOrders();

            if (countRejectOrders > 0)
            {
                _vacationTime = DateTime.Now.AddMilliseconds(DelayInReal * countRejectOrders);
                return;
            }

            // 3 торговая логика 

            if (baseRegime == TradeGridRegime.On)
            {
                if (_firstStopIsActivate == false)
                {
                    // 1 пытаемся почистить журнал от лишних сделок
                    TryFreeJournal();

                    // 2 проверяем выставлены ли ордера на открытие
                    TrySetOpenOrders();

                    // 3 проверяем выставлены ли закрытия
                    TrySetStopAndProfit();

                    // 4 проверяем лимитки за закрытие по профиту
                    if (StopAndProfit.ProfitRegime == OnOffRegime.On)
                    {
                        TrySetLimitProfit();

                        if (StopAndProfit.StopTradingAfterProfit == true)
                        {
                            CheckStopTradingAfterProfit();
                        }
                        else
                        {
                            TryDeleteDonePositions();
                        }
                    }
                }
            }
            else
            {
                countRejectOrders = TryCancelOpeningOrders();

                if (countRejectOrders > 0)
                {
                    _vacationTime = DateTime.Now.AddMilliseconds(DelayInReal * countRejectOrders);
                    return;
                }

                if (_openPositionsBySession != 0)
                {
                    _openPositionsBySession = 0;
                    _needToSave = true;
                }
                if (_firstTradePrice != 0)
                {
                    _firstTradePrice = 0;
                    _needToSave = true;
                }
                if (_firstTradeTime != DateTime.MinValue)
                {
                    _firstTradeTime = DateTime.MinValue;
                    _needToSave = true;
                }

                if (baseRegime == TradeGridRegime.CloseOnly)
                {
                    // закрываем позиции штатно
                    TrySetStopAndProfit();
                }
                else if (baseRegime == TradeGridRegime.CloseForced)
                {
                    countRejectOrders = TryCancelClosingOrders();

                    if (countRejectOrders > 0)
                    {
                        _vacationTime = DateTime.Now.AddMilliseconds(DelayInReal * countRejectOrders);
                        return;
                    }

                    // закрываем позиции насильно
                    TryForcedCloseGrid();
                }
            }
        }

        private void TrySetStopAndProfit()
        {
            if (StopAndProfit.ProfitRegime == OnOffRegime.Off
                && StopAndProfit.StopRegime == OnOffRegime.Off
                && StopAndProfit.TrailStopRegime == OnOffRegime.Off)
            {
                return;
            }

            StopAndProfit.Process(this);
        }

        private void TryDeleteOpeningFailPositions()
        {
            List<TradeGridLine> lines = GridCreator.Lines;

            if (lines == null)
            {
                return;
            }

            for (int i = 0; i < lines.Count; i++)
            {
                TradeGridLine line = lines[i];

                if (line.Position != null)
                {
                    // Открывающий ордер был отозван
                    if (line.Position.State == PositionStateType.OpeningFail
                        && line.Position.OpenActive == false)
                    {
                        line.Position = null;
                        line.PositionNum = -1;

                        // Opening volume dropped here, so the cached middle price is no longer valid.
                        InvalidateGridState();
                    }
                }
            }
        }

        private bool _firstStopIsActivate = false;

        private DateTime _firstStopActivateTime;

        private bool _firstPositionIsOpen = false;

        private bool _serverTimeMissingLogged = false;

        private void Tab_PositionStopActivateEvent(Position obj)
        {
            if (_firstStopIsActivate == false)
            {
                _firstStopIsActivate = true;
                _firstStopActivateTime = Tab.TimeServerCurrent;
            }
        }

        private void TrySetLimitProfit()
        {
            // 1 проверяем отзыв не правильных лимиток

            int countRejectOrders = TryCancelWrongCloseProfitOrders();

            if (countRejectOrders > 0)
            {
                _vacationTime = DateTime.Now.AddMilliseconds(DelayInReal * countRejectOrders);
                return;
            }

            // 2 выставляем лимитки 

            TrySetClosingProfitOrders(Tab.PriceBestAsk);

        }

        private int TryCancelWrongCloseProfitOrders()
        {
            List<TradeGridLine> lines = GetLinesWithClosingOrdersFact();

            int cancelledOrders = 0;

            for (int i = 0; i < lines.Count; i++)
            {
                TradeGridLine line = lines[i];

                if (line.Position == null
                    || line.Position.CloseActive == false)
                {
                    continue;
                }

                Order order = lines[i].Position.CloseOrders[^1];

                // wrong-close cycle bypassed the #2274 gate: with the п.1 frozen stamp (:1347 +5s)
                // it re-sent into the AServer mute every cycle and starved TrySetClosingProfitOrders
                // via the vacation return at :1316 (bug-0178, #105, REWORK path A)
                if (CanCancel(order)
                    && !ShouldSkipCancellingOrder(order)
                    && order.LastCancelTryLocalTime.AddSeconds(5) < DateTime.Now)
                {
                    if (order.Price != line.Position.ProfitOrderPrice
                        || order.Volume - order.VolumeExecute != line.Position.OpenVolume)
                    {
                        Tab.CloseOrder(order);
                        cancelledOrders++;
                    }
                }
            }

            return cancelledOrders;
        }

        private void TrySetClosingProfitOrders(decimal lastPrice)
        {
            List<TradeGridLine> linesOpenPoses = GetLinesWithOpenPosition();

            for (int i = 0; i < linesOpenPoses.Count; i++)
            {
                Position pos = linesOpenPoses[i].Position;
                TradeGridLine line = linesOpenPoses[i];

                if (pos.CloseActive == true)
                {
                    continue;
                }

                if (pos.ProfitOrderPrice == 0)
                {
                    continue;
                }

                decimal volume = pos.OpenVolume;

                if (CheckMicroVolumes == true
                    && Tab.CanTradeThisVolume(volume) == false)
                {
                    continue;
                }

                if (Tab.Security.PriceLimitHigh != 0
                 && Tab.Security.PriceLimitLow != 0)
                {
                    if (pos.ProfitOrderPrice > Tab.Security.PriceLimitHigh
                        || pos.ProfitOrderPrice < Tab.Security.PriceLimitLow)
                    {
                        continue;
                    }
                }

                if (Tab.StartProgram == StartProgram.IsOsTrader
                    && MaxDistanceToOrdersPercent != 0
                    && lastPrice != 0)
                {
                    decimal maxPriceUp = lastPrice + lastPrice * (MaxDistanceToOrdersPercent / 100);
                    decimal minPriceDown = lastPrice - lastPrice * (MaxDistanceToOrdersPercent / 100);

                    if (pos.ProfitOrderPrice > maxPriceUp
                     || pos.ProfitOrderPrice < minPriceDown)
                    {
                        continue;
                    }
                }

                Tab.CloseAtLimitUnsafe(pos, pos.ProfitOrderPrice, volume);
            }
        }

        private void CheckStopTradingAfterProfit()
        {
            List<TradeGridLine> linesOpenPoses = GetLinesWithOpenPosition();

            // И если линий с открытыми позами нет - переключаемся в CloseForced

            if (linesOpenPoses == null
                || linesOpenPoses.Count == 0)
            {
                if (_firstPositionIsOpen == true)
                {
                    Regime = TradeGridRegime.CloseForced;

                    string message = "Grid is stop by Profit. \n";
                    message += "Stop trading" + "\n";
                    message += "New regime: CloseForced";

                    SendNewLogMessage(message, LogMessageType.Signal);
                }
            }
        }

        #endregion

        #region MarketMaking end logic

        private void GridTypeMarketMakingLogic(TradeGridRegime baseRegime)
        {
            // 1 сверям позиции в журнале и в сетке

            TryFindPositionsInJournalAfterReconnect();
            TryDeleteDonePositions();

            // 2 удаляем ордера стоящие не на своём месте

            int countRejectOrders = TryRemoveWrongOrders();

            if (countRejectOrders > 0)
            {
                _vacationTime = DateTime.Now.AddMilliseconds(DelayInReal * countRejectOrders);
                return;
            }

            // 8 торговая логика 

            if (baseRegime == TradeGridRegime.On)
            {
                // 1 пытаемся почистить журнал от лишних сделок
                TryFreeJournal();

                // 2 проверяем выставлены ли ордера на открытие
                TrySetOpenOrders();

                // 3 проверяем выставлены ли закрытия
                TrySetClosingOrders(Tab.PriceBestAsk);
            }
            else
            {
                countRejectOrders = TryCancelOpeningOrders();

                if (countRejectOrders > 0)
                {
                    _vacationTime = DateTime.Now.AddMilliseconds(DelayInReal * countRejectOrders);
                    return;
                }

                if (_openPositionsBySession != 0)
                {
                    _openPositionsBySession = 0;
                    _needToSave = true;
                }
                if (_firstTradePrice != 0)
                {
                    _firstTradePrice = 0;
                    _needToSave = true;
                }
                if (_firstTradeTime != DateTime.MinValue)
                {
                    _firstTradeTime = DateTime.MinValue;
                    _needToSave = true;
                }

                if (baseRegime == TradeGridRegime.CloseOnly)
                {
                    // закрываем позиции штатно
                    TrySetClosingOrders(Tab.PriceBestAsk);
                }
                else if (baseRegime == TradeGridRegime.CloseForced)
                {
                    countRejectOrders = TryCancelClosingOrders();

                    if (countRejectOrders > 0)
                    {
                        _vacationTime = DateTime.Now.AddMilliseconds(DelayInReal * countRejectOrders);
                        return;
                    }

                    // закрываем позиции насильно 
                    TryForcedCloseGrid();
                }
            }
        }

        private int TryRemoveWrongOrders()
        {
            List<Candle> candles = Tab.CandlesAll;

            if (candles == null || candles.Count == 0)
            {
                return 0;
            }

            decimal lastPrice = candles[candles.Count - 1].Close;

            List<TradeGridLine> linesAll = GridCreator.Lines;

            // 1 убираем ордера на открытие и закрытие с неправильной ценой.

            List<Order> ordersToCancelBadPrice = GetOrdersBadPriceToGrid();

            if (ordersToCancelBadPrice != null
                && ordersToCancelBadPrice.Count > 0)
            {
                for (int i = 0; i < ordersToCancelBadPrice.Count; i++)
                {
                    //Tab.SetNewLogMessage("Отзыв ордера по не правильной цене", LogMessageType.System);
                    if (!CanCancel(ordersToCancelBadPrice[i]))
                    {
                        continue;
                    }

                    Tab.CloseOrder(ordersToCancelBadPrice[i]);
                }

                return ordersToCancelBadPrice.Count;
            }

            // 2 убираем ордера лишние на открытие. Когда в сетке больше ордеров чем указал пользователь

            List<Order> ordersToCancelBadLines = GetOrdersBadLinesMaxCount();

            if (ordersToCancelBadLines != null
                && ordersToCancelBadLines.Count > 0)
            {
                for (int i = 0; i < ordersToCancelBadLines.Count; i++)
                {
                    //Tab.SetNewLogMessage("Отзыв ордера по количеству", LogMessageType.System);
                    if (!CanCancel(ordersToCancelBadLines[i]))
                    {
                        continue;
                    }

                    Tab.CloseOrder(ordersToCancelBadLines[i]);
                }

                return ordersToCancelBadLines.Count;
            }

            // 3 убираем ордера на открытие, если имеет место дыра в сетке

            List<Order> ordersToCancelOpenOrders = GetOpenOrdersGridHole();

            if (ordersToCancelOpenOrders != null
                && ordersToCancelOpenOrders.Count > 0)
            {
                for (int i = 0; i < ordersToCancelOpenOrders.Count; i++)
                {
                    //Tab.SetNewLogMessage("Отзыв ордера по дыре в сетке", LogMessageType.System);
                    if (!CanCancel(ordersToCancelOpenOrders[i]))
                    {
                        continue;
                    }

                    Tab.CloseOrder(ordersToCancelOpenOrders[i]);
                }

                return ordersToCancelOpenOrders.Count;
            }

            // 4 убираем ордера лишние на закрытие.
            // Когда в сетке больше ордеров чем указал пользователь
            // И когда объём на закрытие не совпадает с тем что в ордере закрывающем

            if (GridType == TradeGridPrimeType.MarketMaking)
            {
                List<Order> ordersToCancelCloseOrders = GetCloseOrdersGridHole();

                if (ordersToCancelCloseOrders != null
                    && ordersToCancelCloseOrders.Count > 0)
                {
                    for (int i = 0; i < ordersToCancelCloseOrders.Count; i++)
                    {
                        if (!CanCancel(ordersToCancelCloseOrders[i]))
                        {
                            continue;
                        }

                        Tab.CloseOrder(ordersToCancelCloseOrders[i]);
                    }

                    return ordersToCancelCloseOrders.Count;
                }
            }

            return 0;
        }

        private List<Order> GetOrdersBadPriceToGrid()
        {
            // 1 смотрим совпадение цен у ордера на открытие с ценой открытия линии 
            // 2 смотрим совпадиние цен у ордера на закрытие с ценой закрытия линии

            List<Order> ordersToCancel = new List<Order>();

            List<TradeGridLine> linesWithOrdersToOpenFact = GetLinesWithOpenOrdersFact();

            for (int i = 0; linesWithOrdersToOpenFact != null && i < linesWithOrdersToOpenFact.Count; i++)
            {
                Position position = linesWithOrdersToOpenFact[i].Position;
                TradeGridLine currentLine = linesWithOrdersToOpenFact[i];

                if (position.OpenActive)
                {
                    Order openOrder = position.OpenOrders[^1];

                    if (openOrder.Price != currentLine.PriceEnter)
                    {
                        ordersToCancel.Add(openOrder);
                    }
                }
            }

            List<TradeGridLine> linesWithOrdersToCloseFact = GetLinesWithClosingOrdersFact();

            for (int i = 0; linesWithOrdersToCloseFact != null && i < linesWithOrdersToCloseFact.Count; i++)
            {
                Position position = linesWithOrdersToCloseFact[i].Position;
                TradeGridLine currentLine = linesWithOrdersToCloseFact[i];

                if (position.CloseActive
                    && currentLine.CanReplaceExitOrder == true)
                {
                    Order closeOrder = position.CloseOrders[^1];

                    if (GridType == TradeGridPrimeType.MarketMaking)
                    {
                        if (closeOrder.Price != currentLine.PriceExit
                         && closeOrder.TypeOrder != OrderPriceType.Market)
                        {
                            ordersToCancel.Add(closeOrder);
                        }
                    }
                    else if (GridType == TradeGridPrimeType.OpenPosition)
                    {
                        if (closeOrder.Price != position.ProfitOrderPrice
                        && closeOrder.TypeOrder != OrderPriceType.Market)
                        {
                            ordersToCancel.Add(closeOrder);
                        }
                    }
                }
            }

            return ordersToCancel;
        }

        private List<Order> GetOrdersBadLinesMaxCount()
        {
            List<TradeGridLine> linesWithOrdersToOpenFact = GetLinesWithOpenOrdersFact();

            List<Order> ordersToCancel = new List<Order>();

            // 1 Открытие. Смотрим чтобы не было ордеров больше чем указал пользователь

            for (int i = MaxOpenOrdersInMarket; i < linesWithOrdersToOpenFact.Count; i++)
            {
                Position curPosition = linesWithOrdersToOpenFact[i].Position;
                ordersToCancel.Add(curPosition.OpenOrders[^1]);
            }

            return ordersToCancel;
        }

        private List<Order> GetOpenOrdersGridHole()
        {
            List<Candle> candles = Tab.CandlesAll;

            if (candles == null || candles.Count == 0)
            {
                return null;
            }

            decimal lastPrice = candles[candles.Count - 1].Close;

            List<TradeGridLine> linesAll = GridCreator.Lines;

            // 1 берём текущие линии с позициями

            List<TradeGridLine> linesWithOrdersToOpenNeed = GetLinesWithOpenOrdersNeed(lastPrice);

            List<TradeGridLine> linesWithOrdersToOpenFact = GetLinesWithOpenOrdersFact();

            if (linesWithOrdersToOpenFact == null ||
                linesWithOrdersToOpenFact.Count == 0)
            {
                return null;
            }

            if (linesWithOrdersToOpenNeed == null ||
                linesWithOrdersToOpenNeed.Count == 0)
            {
                return null;
            }

            List<Order> ordersToCancel = new List<Order>();

            // 2 смотрим, Стоит ли первый ордер на своём месте

            TradeGridLine firstLineFirstNeed = linesWithOrdersToOpenNeed[0];
            TradeGridLine firstLineFirstFact = linesWithOrdersToOpenFact[0];

            TradeGridLine firstLineLastNeed = linesWithOrdersToOpenNeed[^1];
            TradeGridLine firstLineLastFact = linesWithOrdersToOpenFact[^1];

            if (firstLineFirstFact.PriceEnter == firstLineFirstNeed.PriceEnter
                && firstLineLastFact.PriceEnter == firstLineLastNeed.PriceEnter)
            {// всё в порядке
                return null;
            }

            if (linesWithOrdersToOpenFact.Count >= linesWithOrdersToOpenNeed.Count)
            {
                ordersToCancel.Add(linesWithOrdersToOpenFact[^1].Position.OpenOrders[^1]);
            }

            return ordersToCancel;
        }

        private List<Order> GetCloseOrdersGridHole()
        {
            List<TradeGridLine> linesOpenPoses = GetLinesWithOpenPosition();

            List<Order> ordersToCancel = new List<Order>();

            // 1 отправляем на отзыв ордера которые за пределами желаемого пользователем кол-ва

            for (int i = 0; i < linesOpenPoses.Count - MaxCloseOrdersInMarket; i++)
            {
                Position pos = linesOpenPoses[i].Position;
                TradeGridLine line = linesOpenPoses[i];

                if (pos.CloseActive == true)
                {
                    ordersToCancel.Add(pos.CloseOrders[^1]);
                }
            }

            // 2 отправляем на отзыв ордера которые с не верным объёмом

            for (int i = 0; i < linesOpenPoses.Count; i++)
            {
                Position pos = linesOpenPoses[i].Position;
                TradeGridLine line = linesOpenPoses[i];

                if (pos.CloseActive == false)
                {
                    continue;
                }

                Order orderToClose = pos.CloseOrders[^1];

                if (orderToClose.Volume - orderToClose.VolumeExecute != pos.OpenVolume)
                {
                    bool isInArray = false;

                    for (int j = 0; j < ordersToCancel.Count; j++)
                    {
                        if (ordersToCancel[j].NumberUser == orderToClose.NumberUser)
                        {
                            isInArray = true;
                            break;
                        }
                    }
                    if (isInArray == false)
                    {
                        ordersToCancel.Add(orderToClose);
                    }
                }
            }

            return ordersToCancel;
        }

        private int TryCancelOpeningOrders()
        {
            List<TradeGridLine> lines = GetLinesWithOpenOrdersFact();

            int cancelledOrders = 0;

            for (int i = 0; i < lines.Count; i++)
            {
                TradeGridLine line = lines[i];

                if (line.Position == null
                    || line.Position.OpenActive == false)
                {
                    continue;
                }

                Order order = lines[i].Position.OpenOrders[^1];

                if (CanCancel(order)
                    && !ShouldSkipCancellingOrder(order))
                {
                    Tab.CloseOrder(order);
                    cancelledOrders++;
                }
            }

            return cancelledOrders;
        }

        private void TrySetClosingOrders(decimal lastPrice)
        {
            CheckWrongCloseOrders();

            List<TradeGridLine> linesOpenPoses = GetLinesWithOpenPosition();

            int startIndex = linesOpenPoses.Count - MaxCloseOrdersInMarket;

            if (startIndex < 0)
            {
                startIndex = 0;
            }

            for (int i = startIndex; i < linesOpenPoses.Count; i++)
            {
                Position pos = linesOpenPoses[i].Position;
                TradeGridLine line = linesOpenPoses[i];

                if (pos.CloseActive == true)
                {
                    continue;
                }

                decimal volume = pos.OpenVolume;

                if (CheckMicroVolumes == true
                    && Tab.CanTradeThisVolume(volume) == false)
                {
                    continue;
                }

                if (Tab.Security.PriceLimitHigh != 0
                 && Tab.Security.PriceLimitLow != 0)
                {
                    if (line.PriceExit > Tab.Security.PriceLimitHigh
                        || line.PriceExit < Tab.Security.PriceLimitLow)
                    {
                        continue;
                    }
                }

                if (Tab.StartProgram == StartProgram.IsOsTrader
                    && MaxDistanceToOrdersPercent != 0
                    && lastPrice != 0)
                {
                    decimal maxPriceUp = lastPrice + lastPrice * (MaxDistanceToOrdersPercent / 100);
                    decimal minPriceDown = lastPrice - lastPrice * (MaxDistanceToOrdersPercent / 100);

                    if (line.PriceExit > maxPriceUp
                     || line.PriceExit < minPriceDown)
                    {
                        continue;
                    }
                }

                Tab.CloseAtLimitUnsafe(pos, line.PriceExit, volume);
            }
        }

        private void CheckWrongCloseOrders()
        {
            if (Tab.StartProgram != StartProgram.IsOsTrader)
            {
                return;
            }

            List<TradeGridLine> linesAll = GridCreator.Lines;

            for (int i = 0; i < linesAll.Count; i++)
            {
                TradeGridLine curLine = linesAll[i];
                Position pos = curLine.Position;

                if (pos == null)
                {
                    continue;
                }

                decimal volumePosOpen = pos.OpenVolume;

                if (pos.CloseActive == true)
                {
                    Order orderToClose = pos.CloseOrders[^1];
                    decimal volumeCloseOrder = orderToClose.Volume;
                    decimal volumeExecuteCloseOrder = orderToClose.VolumeExecute;

                    if (volumePosOpen != (volumeCloseOrder - volumeExecuteCloseOrder)
                        && CanCancel(orderToClose))
                    {
                        Tab.CloseOrder(orderToClose);
                    }
                }
            }
        }

        private int TryCancelClosingOrders()
        {
            List<TradeGridLine> lines = GetLinesWithOpenPosition();

            int cancelledOrders = 0;

            for (int i = 0; i < lines.Count; i++)
            {
                TradeGridLine line = lines[i];

                if (line.Position == null
                    || line.Position.CloseActive == false)
                {
                    continue;
                }

                Order order = lines[i].Position.CloseOrders[^1];

                if (CanCancel(order)
                   && order.TypeOrder != OrderPriceType.Market
                   && !ShouldSkipCancellingOrder(order))
                {
                    Tab.CloseOrder(order);
                    cancelledOrders++;
                }
            }

            return cancelledOrders;
        }

        // отзыв возможен только с биржевым номером: AServer.CancelOrder безномера отклоняет с ERROR-логом каждый тик — спам;
        // безномера приходят и как "" (null -> "" после round-trip журнала сетки), поэтому IsNullOrEmpty, а не != null
        private static bool CanCancel(Order o) => !string.IsNullOrEmpty(o.NumberMarket);

        // bug-0176 (#99): после реконнекта подтверждение снятия может быть потеряно и ордер
        // остаётся Active c IsSendToCancel. TryCancelClosing/OpeningOrders дёргали Tab.CloseOrder
        // каждый цикл Process — шторм отмен (живьём tr278: до 90 вызовов на ордер, с 5-го
        // молчаливый MUTED на стороне AServer), CloseForced не завершался.
        // LastCancelTryLocalTime выставляет AServer.CancelOrder только на реальной отправке
        // (bug-0178 #105); подавленные счётчиком NumberOfCalls вызовы его не двигают. За окном
        // 60 с — залипшая ветка: постоянный skip + один Error, периодических ре-отправок нет
        private const int StuckCancelTimeoutSeconds = 60;

        // NumberUser «залипших в отмене» ордеров, за которыми Error уже выдан (см. ShouldSkipCancellingOrder).
        // Флаг поордерный: при single-slot-переменной чередование залипших ордеров (A→B→C→A)
        // перебивает слот каждый цикл и Error деградирует в спам (живьём tr296: 207 строк на каждый NU).
        // shortcut: запись живёт до конца жизни сетки — эпизод не заканчивается (IsSendToCancel нигде
        // не сбрасывается, отдельный follow-up), рост = число залипших ордеров
        private HashSet<int> _stuckCancelLoggedOrderNumbers;

        // closing-ордер позиции ещё в работе: его отмена в полёте (то же окно, что в ShouldSkipCancellingOrder)
        private bool IsCloseOrderInProgress(Position position)
        {
            if (position.CloseOrders == null || position.CloseOrders.Count == 0)
            {
                return false;
            }

            Order order = position.CloseOrders[^1];

            if (order == null)
            {
                return false;
            }

            if (order.IsSendToCancel)
            {
                return DateTime.Now - order.LastCancelTryLocalTime < TimeSpan.FromSeconds(StuckCancelTimeoutSeconds);
            }

            return false;
        }

        private bool ShouldSkipCancellingOrder(Order order)
        {
            if (order.IsSendToCancel == false)
            {
                return false;
            }

            // отмена в полёте: ждём событие состояния, не дёргаем
            if (DateTime.Now - order.LastCancelTryLocalTime < TimeSpan.FromSeconds(StuckCancelTimeoutSeconds))
            {
                return true;
            }

            // залип: не дёргаем и дальше, но молчать нельзя — ордер может жить на бирже.
            // Error ровно один раз на ордер за жизнь сетки
            if (_stuckCancelLoggedOrderNumbers == null)
            {
                _stuckCancelLoggedOrderNumbers = new HashSet<int>();
            }

            if (!_stuckCancelLoggedOrderNumbers.Contains(order.NumberUser))
            {
                _stuckCancelLoggedOrderNumbers.Add(order.NumberUser);
                SendNewLogMessage("Order is stuck in cancelling since " + StuckCancelTimeoutSeconds
                    + " seconds. Cancel is not re-sent. NumberUser: " + order.NumberUser
                    + ". Check order state on the exchange", LogMessageType.Error);
            }

            return true;
        }

        // bug-0493: гейты «нет рыночных данных» в TrySetOpenOrders молча останавливали сетку на неограниченное время.
        // Только наблюдаемость: гейты по-прежнему делают return, варнинг после непрерывной блокировки
        // BlockWarnAfterSeconds и не чаще раза в BlockWarnRepeatMinutes.
        private DateTime _openOrdersBlockedSince = DateTime.MinValue;

        private string _openOrdersBlockedGate = null;

        private DateTime _openOrdersBlockWarnTime = DateTime.MinValue;

        private const int BlockWarnAfterSeconds = 30;

        private const int BlockWarnRepeatMinutes = 10;

        private void WarnAboutOpenOrdersBlock(string gateReason)
        {
            if (_openOrdersBlockedGate != gateReason)
            {
                _openOrdersBlockedGate = gateReason;
                _openOrdersBlockedSince = DateTime.Now;
                _openOrdersBlockWarnTime = DateTime.MinValue;
                return;
            }

            if ((DateTime.Now - _openOrdersBlockedSince).TotalSeconds < BlockWarnAfterSeconds)
            {
                return;
            }

            if (_openOrdersBlockWarnTime != DateTime.MinValue
                && (DateTime.Now - _openOrdersBlockWarnTime).TotalMinutes < BlockWarnRepeatMinutes)
            {
                return;
            }

            _openOrdersBlockWarnTime = DateTime.Now;

            decimal warnBid = 0;
            decimal warnAsk = 0;
            decimal warnLastPrice = 0;
            int warnCandlesCount = 0;

            // живой список свечей trim-ит поток сервера (AServer.cs RemoveRange), Tab может быть в teardown:
            // читаем в локальные снапшоты под защитой — гонка не должна срывать return гейта (хвост тика после хелпера).
            // текст тогда выйдет с нулями, но факт блока и причина обязаны дойти до лога.
            try
            {
                warnBid = Tab.PriceBestBid;
                warnAsk = Tab.PriceBestAsk;
                List<Candle> warnCandles = Tab.CandlesAll;
                warnCandlesCount = warnCandles == null ? 0 : warnCandles.Count;

                if (warnCandlesCount > 0)
                {
                    warnLastPrice = warnCandles[warnCandlesCount - 1].Close;
                }
            }
            catch (Exception)
            {
                warnBid = 0;
                warnAsk = 0;
                warnLastPrice = 0;
            }

            string message = "Grid open orders gate blocked for "
                + (int)(DateTime.Now - _openOrdersBlockedSince).TotalSeconds + "s. Gate: " + gateReason
                + ". Bid: " + warnBid + ", Ask: " + warnAsk
                + ", LastPrice: " + warnLastPrice + ", Candles: " + warnCandlesCount
                + ". Orders are not placed until market data arrives.";

            try
            {
                SendNewLogMessage(message, LogMessageType.Warning);
            }
            catch (Exception)
            {
                // осознанно молчим: бросок подписчика лога не причина срывать хвост тика (TrySetStopAndProfit/TrySetLimitProfit).
                // штамп warnTime выше уже выставлен: потеря варнинга = подавление на BlockWarnRepeatMinutes, не краш и не Error.
            }
        }

        private void TrySetOpenOrders()
        {
            List<Candle> candles = Tab.CandlesAll;

            if (candles == null || candles.Count == 0)
            {
                WarnAboutOpenOrdersBlock("candles");
                return;
            }

            decimal lastPrice = candles[candles.Count - 1].Close;

            if (lastPrice == 0)
            {
                WarnAboutOpenOrdersBlock("lastPrice");
                return;
            }

            if (Tab.PriceBestAsk == 0
                || Tab.PriceBestBid == 0)
            {
                WarnAboutOpenOrdersBlock("bid_ask");
                return;
            }

            _openOrdersBlockedSince = DateTime.MinValue;
            _openOrdersBlockedGate = null;

            List<TradeGridLine> linesAll = GridCreator.Lines;

            // 1 берём текущие линии с позициями

            List<TradeGridLine> linesWithOrdersToOpenNeed = GetLinesWithOpenOrdersNeed(lastPrice);

            List<TradeGridLine> linesWithOrdersToOpenFact = GetLinesWithOpenOrdersFact();

            // 2 ничего не делаем если уже кол-во ордеров максимально

            if (linesWithOrdersToOpenFact.Count >= MaxOpenOrdersInMarket)
            {
                return;
            }

            // 3 открываемся по новой схеме

            for (int i = 0; i < linesWithOrdersToOpenNeed.Count; i++)
            {
                TradeGridLine curLineNeed = linesWithOrdersToOpenNeed[i];

                if (curLineNeed.Position != null)
                {
                    continue;
                }

                // открываемся. Позиции по линии нет

                decimal volume = GridCreator.GetVolume(curLineNeed, Tab);

                Position newPosition = null;

                if (curLineNeed.Side == Side.Buy)
                {
                    decimal price = curLineNeed.PriceEnter;

                    if (OpenOrdersMakerOnly == false
                        && Tab.Security.PriceLimitHigh != 0
                        && price >= Tab.Security.PriceLimitHigh)
                    {
                        price = Tab.Security.PriceLimitHigh - (Tab.Security.PriceStep * 10);
                    }

                    newPosition = Tab.BuyAtLimit(volume, price);
                }
                else if (curLineNeed.Side == Side.Sell)
                {
                    decimal price = curLineNeed.PriceEnter;

                    if (OpenOrdersMakerOnly == false
                        && Tab.Security.PriceLimitLow != 0
                        && price <= Tab.Security.PriceLimitLow)
                    {
                        price = Tab.Security.PriceLimitLow + (Tab.Security.PriceStep * 10);
                    }

                    newPosition = Tab.SellAtLimit(volume, price);
                }

                if (newPosition != null)
                {
                    curLineNeed.Position = newPosition;
                    curLineNeed.PositionNum = newPosition.Number;

                    if (_firstTradePrice == 0)
                    {
                        _firstTradePrice = curLineNeed.PriceEnter;
                    }

                    if (_firstTradeTime == DateTime.MinValue)
                    {
                        _firstTradeTime = Tab.TimeServerCurrent;
                    }

                    _needToSave = true;
                }

                linesWithOrdersToOpenFact = GetLinesWithOpenOrdersFact();

                if (linesWithOrdersToOpenFact.Count >= MaxOpenOrdersInMarket)
                {
                    return;
                }
            }
        }

        private DateTime _lastCheckJournalTime = DateTime.MinValue;

        private void TryFreeJournal()
        {
            if (AutoClearJournalIsOn == false)
            {
                return;
            }

            if (_lastCheckJournalTime.AddSeconds(10) > DateTime.Now)
            {
                return;
            }

            _lastCheckJournalTime = DateTime.Now;

            Position[] positions = Tab.PositionsAll.ToArray();

            // 1 удаляем позиции с OpeningFail без всяких условий

            for (int i = 0; i < positions.Length; i++)
            {
                Position pos = positions[i];

                if (pos == null)
                {
                    continue;
                }

                if (pos.State == PositionStateType.OpeningFail
                    && pos.OpenVolume == 0
                    && pos.OpenActive == false
                    && pos.CloseActive == false)
                {
                    TryDeletePositionsFromJournal(pos);
                }
            }

            // 2 удаляем позиции со статусом Done, если пользователь это включил        

            int curDonePosInJournal = 0;

            for (int i = positions.Length - 1; i >= 0; i--)
            {
                Position pos = positions[i];

                if (pos == null)
                {
                    continue;
                }

                if (pos.State != PositionStateType.Done)
                {
                    continue;
                }

                if (pos.OpenVolume != 0)
                {
                    continue;
                }

                if (pos.OpenActive == true
                    || pos.CloseActive == true)
                {
                    continue;
                }

                curDonePosInJournal++;

                if (curDonePosInJournal > MaxClosePositionsInJournal)
                {
                    TryDeletePositionsFromJournal(pos);
                }
            }
        }

        private void TryDeletePositionsFromJournal(Position position)
        {
            List<TradeGridLine> lines = GridCreator.Lines;

            bool isInGridNow = false;

            for (int i = 0; lines != null && i < lines.Count; i++)
            {
                if (lines[i].PositionNum == position.Number)
                {
                    isInGridNow = true;
                    break;
                }
            }

            if (isInGridNow == false)
            {
                Tab._journal.DeletePosition(position);
            }
        }

        private void TryDeleteDonePositions()
        {
            List<TradeGridLine> lines = GridCreator.Lines;

            if (lines == null)
            {
                return;
            }

            for (int i = 0; i < lines.Count; i++)
            {
                TradeGridLine line = lines[i];

                if (line.Position != null)
                {
                    // Done detach is closing traffic: the average and exit targets stay until the next opening fill.
                    if (line.Position.State == PositionStateType.Done)
                    {
                        line.Position = null;
                        line.PositionNum = -1;
                    }

                    else if (line.Position.State == PositionStateType.OpeningFail
                        && line.Position.OpenActive == false)
                    {
                        line.Position = null;
                        line.PositionNum = -1;
                        InvalidateGridState();
                    }

                    else if (line.Position.State == PositionStateType.Deleted)
                    {
                        line.Position = null;
                        line.PositionNum = -1;
                        InvalidateGridState();
                    }
                }
            }
        }

        private void TryFindPositionsInJournalAfterReconnect()
        {
            List<TradeGridLine> lines = GridCreator.Lines;

            List<Position> positions = Tab.PositionsAll;

            bool changed = false;

            for (int i = 0; i < lines.Count; i++)
            {
                TradeGridLine line = lines[i];

                // проблема 1. Номер позиции есть - самой позиции нет. 
                // произошёл перезапуск терминала. Ищем позу в журнале
                if (line.PositionNum != -1
                    && line.Position == null)
                {
                    bool isInArray = false;

                    for (int j = 0; j < positions.Count; j++)
                    {
                        if (positions[j].Number == line.PositionNum)
                        {
                            isInArray = true;
                            line.Position = positions[j];
                            changed = true;
                            break;
                        }
                    }

                    if (isInArray == false)
                    {
                        line.Position = null;
                        line.PositionNum = -1;
                        changed = true;
                    }
                }
            }

            if (changed)
            {
                InvalidateGridState();
            }
        }

        #endregion

        #region Forced Close regime logic

        private void TryForcedCloseGrid()
        {
            List<TradeGridLine> lines = GetLinesWithOpenPosition();

            bool havePositions = false;

            // bug-0176 (#99): строки, пропущенные из-за залипших (после реконнекта) Active closing-ордеров
            int stuckCloseActiveLines = 0;

            // строки, чей closing-ордер ещё в работе (отмена отправлена < StuckCancelTimeoutSeconds назад), — не залипшие.
            // Без этого CloseForced на следующем проходе после отправки отмены (до её подтверждения биржей)
            // уходил в Off с открытыми позициями и без заявок
            int pendingCloseActiveLines = 0;

            for (int i = 0; i < lines.Count; i++)
            {
                TradeGridLine line = lines[i];

                if (line.Position == null)
                {
                    continue;
                }

                if (line.Position.CloseActive == true)
                {
                    if (IsCloseOrderInProgress(line.Position))
                    {
                        pendingCloseActiveLines++;
                    }
                    else
                    {
                        stuckCloseActiveLines++;
                    }

                    continue;
                }

                Position pos = line.Position;

                if (pos.State != PositionStateType.Done
                    || pos.OpenVolume >= 0)
                {
                    if (CheckMicroVolumes == true
                    && Tab.CanTradeThisVolume(pos.OpenVolume) == false)
                    {
                        string message = "Micro volume detected. Position deleted \n";
                        message += "Position volume: " + pos.OpenVolume + "\n";
                        message += "Security name: " + pos.SecurityName;
                        SendNewLogMessage(message, LogMessageType.Error);

                        line.Position = null;
                        line.PositionNum = -1;
                        InvalidateGridState();
                        continue;
                    }

                    if(Tab.StartProgram != StartProgram.IsOsTrader
                        || this.CloseForcedRegimeOrderType == OrderPriceType.Market)
                    {
                        Tab.CloseAtMarket(pos, pos.OpenVolume);
                    }
                    else
                    {
                        decimal price = 0;

                        if(pos.Direction == Side.Buy)
                        {
                            price = Tab.PriceBestBid - Tab.Security.PriceStep * 40;
                        }
                        else if(pos.Direction == Side.Sell)
                        {
                            price = Tab.PriceBestAsk + Tab.Security.PriceStep * 40;
                        }

                        Tab.CloseAtLimit(pos, price, pos.OpenVolume);
                    }

                    havePositions = true;
                }
            }

            if (Regime == TradeGridRegime.CloseForced
                && havePositions == false
                && pendingCloseActiveLines > 0)
            {
                // ждём подтверждения отмены: на следующем проходе позиция либо освободится и уйдёт
                // по рынку, либо закроется исполнением, либо через 60 с заявка станет залипшей (Off, как раньше)
                return;
            }

            if (Regime == TradeGridRegime.CloseForced
                && havePositions == false)
            {
                if (stuckCloseActiveLines > 0)
                {
                    // bug-0176 (#99): писать «No positions» при живых позициях с фантомными
                    // closing-ордерами — врать. Говорим правду и уходим в Off.
                    // Тип Warning — по контракту п.4 и одобренному диффу a7502b85a (рецензия (в))
                    string stuckMessage = "CloseForced ended with stuck orders \n";
                    stuckMessage += "Levels with unclosable active orders: " + stuckCloseActiveLines + "\n";
                    stuckMessage += "New regime: Off";
                    SendNewLogMessage(stuckMessage, LogMessageType.Warning);
                }
                else
                {
                    string message = "Close Forced regime ended. No positions \n";
                    message += "New regime: Off";
                    SendNewLogMessage(message, LogMessageType.Signal);
                }

                Regime = TradeGridRegime.Off;
                RePaintGrid();
                _needToSave = true;
            }
        }

        #endregion

        #region Public interface

        public decimal FirstPriceReal
        {
            get
            {
                return _firstTradePrice;
            }
        }
        private decimal _firstTradePrice;

        public int OpenPositionsCount
        {
            get
            {

                return _openPositionsBySession;
            }
        }
        private int _openPositionsBySession;

        public decimal OpenVolumeByLines
        {
            get
            {
                // 1 берём позиции по сетке

                List<TradeGridLine> linesWithPositions = GetLinesWithOpenPosition();

                if (linesWithPositions == null
                    || linesWithPositions.Count == 0)
                {
                    return 0;
                }

                decimal result = 0;

                for (int i = 0; i < linesWithPositions.Count; i++)
                {
                    if (linesWithPositions[i].Position == null)
                    {
                        continue;
                    }

                    result += linesWithPositions[i].Position.OpenVolume;
                }

                return result;
            }
        }

        public decimal AllVolumeInLines
        {
            get
            {
                List<TradeGridLine> lines = GridCreator.Lines;

                if (lines == null
                    || lines.Count == 0)
                {
                    return 0;
                }

                decimal result = 0;

                for (int i = 0; i < lines.Count; i++)
                {
                    result += lines[i].Volume;
                }

                return result;
            }
        }

        public DateTime FirstTradeTime
        {
            get
            {
                return _firstTradeTime;
            }
        }
        private DateTime _firstTradeTime;

        public bool HaveOrdersWithNoMarketOrders()
        {
            // 1 берём все уровни с позициями
            List<TradeGridLine> linesAll = GridCreator.Lines;

            for (int i = 0; linesAll != null && i < linesAll.Count; i++)
            {
                if (linesAll[i].Position != null)
                {
                    Position position = linesAll[i].Position;

                    if (position.OpenActive)
                    {
                        if (string.IsNullOrEmpty(position.OpenOrders[^1].NumberMarket))
                        {
                            Order orphan = position.OpenOrders[^1];

                            if (_noMarketOrderSince == null)
                            {
                                _noMarketOrderSince = new Dictionary<int, DateTime>();
                            }

                            if (!_noMarketOrderSince.ContainsKey(orphan.NumberUser))
                            {
                                _noMarketOrderSince[orphan.NumberUser] = DateTime.Now;
                            }
                            else if (_noMarketOrderSince[orphan.NumberUser].AddMinutes(5) < DateTime.Now)
                            {// 5ть минут висит неконечный ордер без номера биржи. Утерян (обычно обрыв связи).
                                // Снимаем сироту из активных, иначе он блокирует Process насовсем;
                                // события коннектора после реконнекта перепишут реальный журнал по NumberMarket
                                position.OpenOrders.RemoveAt(position.OpenOrders.Count - 1);
                                _noMarketOrderSince.Remove(orphan.NumberUser);
                                SendNewLogMessage("Remove orphan open order. Five minutes rule", LogMessageType.Error);
                                return true;
                            }

                            return true;
                        }
                    }

                    if (position.CloseActive)
                    {
                        if (string.IsNullOrEmpty(position.CloseOrders[^1].NumberMarket))
                        {
                            Order orphan = position.CloseOrders[^1];

                            if (_noMarketOrderSince == null)
                            {
                                _noMarketOrderSince = new Dictionary<int, DateTime>();
                            }

                            if (!_noMarketOrderSince.ContainsKey(orphan.NumberUser))
                            {
                                _noMarketOrderSince[orphan.NumberUser] = DateTime.Now;
                            }
                            else if (_noMarketOrderSince[orphan.NumberUser].AddMinutes(5) < DateTime.Now)
                            {// 5ть минут висит неконечный ордер без номера биржи. Утерян (обычно обрыв связи)
                                position.CloseOrders.RemoveAt(position.CloseOrders.Count - 1);
                                _noMarketOrderSince.Remove(orphan.NumberUser);
                                SendNewLogMessage("Remove orphan close order. Five minutes rule", LogMessageType.Error);
                                return true;
                            }

                            return true;
                        }
                    }
                }
            }

            // сирот нет — таймеры больше не нужны
            if (_noMarketOrderSince != null && _noMarketOrderSince.Count > 0)
            {
                _noMarketOrderSince.Clear();
            }

            return false;
        }

        // bug-0176 (#99): было одно общее поле-таймер на все ордера и чистка только State==None;
        // сирота в Wait/Active после реконнекта не чистился никогда и вечно блокировал Process.
        // Таймер теперь per-order по NumberUser, чистка для любого неконечного состояния
        // (OpenActive/CloseActive = Active/Pending/None/Partial)
        private Dictionary<int, DateTime> _noMarketOrderSince;

        public bool HaveOrdersTryToCancelLastSecond()
        {
            // возвращает true - если есть ордер который уже отослан на отзыв но всё ещё в статусе Active. За последние 3 секунды.
            // если true - значит последние операции ещё не завершены по снятию ордеров

            List<TradeGridLine> linesAll = GridCreator.Lines;

            for (int i = 0; linesAll != null && i < linesAll.Count; i++)
            {
                if (linesAll[i].Position != null)
                {
                    Position position = linesAll[i].Position;

                    if (position.OpenActive)
                    {
                        if (position.OpenOrders[^1].State == OrderStateType.Active
                            && position.OpenOrders[^1].IsSendToCancel == true)
                        {
                            if (position.OpenOrders[^1].LastCancelTryLocalTime.AddSeconds(3) > DateTime.Now)
                            {
                                return true;
                            }
                        }
                    }

                    if (position.CloseActive)
                    {
                        if (position.CloseOrders[^1].State == OrderStateType.Active
                            && position.CloseOrders[^1].IsSendToCancel == true)
                        {
                            if (position.CloseOrders[^1].LastCancelTryLocalTime.AddSeconds(3) > DateTime.Now)
                            {
                                return true;
                            }
                        }
                    }
                }
            }

            return false;
        }

        public bool HaveCloseOrders
        {
            get
            {
                // 1 если уже есть позиции с ордерами на закрытие. Ничего не делаем

                List<TradeGridLine> linesWithOpenPositions = GetLinesWithOpenPosition();

                for (int i = 0; i < linesWithOpenPositions.Count; i++)
                {
                    Position pos = linesWithOpenPositions[i].Position;

                    if (pos == null)
                    {
                        continue;
                    }

                    if (pos.CloseActive == true)
                    {
                        return true;
                    }
                }

                return false;
            }
        }

        public bool HaveOpenPositionsByGrid
        {
            get
            {
                List<TradeGridLine> linesWithPositions = GetLinesWithOpenPosition();

                if (linesWithPositions != null &&
                    linesWithPositions.Count != 0)
                {
                    return true;
                }

                return false;
            }
        }

        public bool HaveOrdersInMarketInGrid
        {
            get
            {
                List<TradeGridLine> linesWithOpenOrders = GetLinesWithOpenOrdersFact();
                List<TradeGridLine> linesWithCloseOrders = GetLinesWithClosingOrdersFact();

                if (linesWithOpenOrders != null
                    && linesWithOpenOrders.Count > 0)
                {
                    return true;
                }
                if (linesWithCloseOrders != null
                  && linesWithCloseOrders.Count > 0)
                {
                    return true;
                }

                return false;
            }
        }

        private readonly object _middleEntryLock = new object();

        private decimal _middleEntryPriceCache;

        private bool _middleEntryPriceDirty = true;

        // Opening fills, opening failures, line mutations and re-sync invalidate the cache.
        public void InvalidateGridState()
        {
            lock (_middleEntryLock)
            {
                _middleEntryPriceDirty = true;
            }
        }

        public decimal MiddleEntryPrice
        {
            get
            {
                lock (_middleEntryLock)
                {
                    if (_middleEntryPriceDirty == false)
                    {
                        return _middleEntryPriceCache;
                    }

                    _middleEntryPriceCache = CalculateMiddleEntryPrice();
                    _middleEntryPriceDirty = false;

                    return _middleEntryPriceCache;
                }
            }
        }

        private decimal CalculateMiddleEntryPrice()
        {
            // 1 берём позиции по сетке

            List<Position> positions = GetPositionByGrid();

            if (positions == null
                || positions.Count == 0)
            {
                return 0;
            }

            // 2 берём из позиций все MyTrade по открывающим ордерам

            List<MyTrade> tradesOpenPos = new List<MyTrade>();

            for (int i = 0; i < positions.Count; i++)
            {
                Position currentPos = positions[i];

                if (currentPos == null)
                {
                    continue;
                }

                List<Order> orders = currentPos.OpenOrders;

                if (orders == null)
                {
                    continue;
                }

                for (int j = 0; j < orders.Count; j++)
                {
                    Order currentOrder = orders[j];

                    if (currentOrder == null)
                    {
                        continue;
                    }

                    List<MyTrade> myTrades = currentOrder.MyTrades;

                    if (myTrades == null
                        || myTrades.Count == 0)
                    {
                        continue;
                    }

                    tradesOpenPos.AddRange(myTrades);
                }
            }

            if (tradesOpenPos.Count == 0)
            {
                return 0;
            }

            // 3 считаем среднюю цену входа

            decimal summ = 0;
            decimal volume = 0;

            for (int i = 0; i < tradesOpenPos.Count; i++)
            {
                MyTrade trade = tradesOpenPos[i];

                if (trade == null)
                {
                    continue;
                }

                volume += trade.Volume;
                summ += trade.Volume * trade.Price;
            }

            return summ / volume;
        }

        public decimal MaxGridPrice
        {
            get
            {
                try
                {
                    return TrailingUp.MaxGridPrice;
                }
                catch (Exception e)
                {
                    SendNewLogMessage(e.ToString(), LogMessageType.Error);
                    return 0;
                }
            }
        }

        public decimal MinGridPrice
        {
            get
            {
                try
                {
                    return TrailingUp.MinGridPrice;
                }
                catch (Exception e)
                {
                    SendNewLogMessage(e.ToString(), LogMessageType.Error);
                    return 0;
                }
            }
        }

        public List<TradeGridLine> GetLinesWithOpenPosition()
        {
            List<TradeGridLine> linesAll = GridCreator.Lines;

            List<TradeGridLine> linesWithPositionFact = new List<TradeGridLine>();

            for (int i = 0; linesAll != null && i < linesAll.Count; i++)
            {
                if (linesAll[i].Position != null
                    && linesAll[i].Position.OpenVolume != 0)
                {
                    linesWithPositionFact.Add(linesAll[i]);
                }
            }
            return linesWithPositionFact;
        }

        public List<Position> GetPositionByGrid()
        {
            List<TradeGridLine> linesAll = GridCreator.Lines;

            List<Position> positions = new List<Position>();

            if (linesAll == null ||
                linesAll.Count == 0)
            {
                return positions;
            }

            for (int i = 0; linesAll != null && i < linesAll.Count; i++)
            {
                Position position = linesAll[i].Position;

                if (position != null)
                {
                    positions.Add(position);
                }
            }
            return positions;
        }

        public List<TradeGridLine> GetLinesWithOpenOrdersNeed(decimal lastPrice)
        {
            List<TradeGridLine> linesAll = GridCreator.Lines;

            List<TradeGridLine> linesWithOrdersToOpenNeed = new List<TradeGridLine>();

            decimal maxPriceUp = 0;
            decimal minPriceDown = 0;

            if (Tab.StartProgram == StartProgram.IsOsTrader
                && MaxDistanceToOrdersPercent != 0)
            {
                maxPriceUp = lastPrice + lastPrice * (MaxDistanceToOrdersPercent / 100);
                minPriceDown = lastPrice - lastPrice * (MaxDistanceToOrdersPercent / 100);
            }

            if (GridCreator.GridSide == Side.Buy)
            {
                for (int i = 0; i < linesAll.Count; i++)
                {
                    TradeGridLine curLine = linesAll[i];

                    Position position = curLine.Position;

                    if (position != null
                        && position.OpenVolume > 0
                        && position.OpenActive == false)
                    {
                        continue;
                    }

                    if (Tab.Security.PriceLimitHigh != 0
                        && Tab.Security.PriceLimitLow != 0)
                    {
                        if (OpenOrdersMakerOnly == true
                            &&
                            (curLine.PriceEnter > Tab.Security.PriceLimitHigh
                            || curLine.PriceEnter < Tab.Security.PriceLimitLow))
                        {
                            continue;
                        }

                        if (OpenOrdersMakerOnly == false
                            && curLine.Side == Side.Buy
                            && curLine.PriceEnter < Tab.Security.PriceLimitLow)
                        {
                            continue;
                        }
                        if (OpenOrdersMakerOnly == false
                            && curLine.Side == Side.Sell
                            && curLine.PriceEnter > Tab.Security.PriceLimitHigh)
                        {
                            continue;
                        }
                    }

                    if (maxPriceUp != 0
                        && minPriceDown != 0)
                    {
                        if (curLine.PriceEnter > maxPriceUp
                         || curLine.PriceEnter < minPriceDown)
                        {
                            continue;
                        }
                    }

                    if (OpenOrdersMakerOnly
                        && curLine.PriceEnter > lastPrice
                        && !IsWithinMakerHysteresis(curLine, lastPrice))
                    {
                        continue;
                    }

                    linesWithOrdersToOpenNeed.Add(curLine);

                    if (linesWithOrdersToOpenNeed.Count >= MaxOpenOrdersInMarket)
                    {
                        break;
                    }
                }
            }
            else if (GridCreator.GridSide == Side.Sell)
            {
                for (int i = 0; i < linesAll.Count; i++)
                {
                    TradeGridLine curLine = linesAll[i];

                    Position position = curLine.Position;

                    if (position != null
                        && position.OpenVolume > 0
                        && position.OpenActive == false)
                    {
                        continue;
                    }

                    if (Tab.Security.PriceLimitHigh != 0
                        && Tab.Security.PriceLimitLow != 0)
                    {
                        if (curLine.PriceEnter > Tab.Security.PriceLimitHigh
                            || curLine.PriceEnter < Tab.Security.PriceLimitLow)
                        {
                            continue;
                        }
                    }

                    if (maxPriceUp != 0
                        && minPriceDown != 0)
                    {
                        if (curLine.PriceEnter > maxPriceUp
                         || curLine.PriceEnter < minPriceDown)
                        {
                            continue;
                        }
                    }

                    if (OpenOrdersMakerOnly
                        && curLine.PriceEnter < lastPrice
                        && !IsWithinMakerHysteresis(curLine, lastPrice))
                    {
                        continue;
                    }

                    linesWithOrdersToOpenNeed.Add(curLine);

                    if (linesWithOrdersToOpenNeed.Count >= MaxOpenOrdersInMarket)
                    {
                        break;
                    }
                }
            }
            return linesWithOrdersToOpenNeed;
        }

        private bool IsWithinMakerHysteresis(TradeGridLine curLine, decimal lastPrice)
        {
            if (MakerHysteresisTicks <= 0
                || curLine.Position == null
                || curLine.Position.OpenActive == false)
            {
                return false;
            }
            return Math.Abs(curLine.PriceEnter - lastPrice) <= MakerHysteresisTicks * Tab.Security.PriceStep;
        }

        public List<TradeGridLine> GetLinesWithOpenOrdersFact()
        {
            List<TradeGridLine> linesAll = GridCreator.Lines;

            List<TradeGridLine> linesWithOpenOrder = new List<TradeGridLine>();

            for (int i = 0; linesAll != null && i < linesAll.Count; i++)
            {
                if (linesAll[i].Position != null
                    && linesAll[i].Position.OpenActive)
                {
                    linesWithOpenOrder.Add(linesAll[i]);
                }
            }
            return linesWithOpenOrder;
        }

        public List<TradeGridLine> GetLinesWithClosingOrdersFact()
        {
            List<TradeGridLine> linesAll = GridCreator.Lines;

            List<TradeGridLine> linesWithCloseOrder = new List<TradeGridLine>();

            for (int i = 0; linesAll != null && i < linesAll.Count; i++)
            {
                if (linesAll[i].Position != null
                    && linesAll[i].Position.CloseActive)
                {
                    linesWithCloseOrder.Add(linesAll[i]);
                }
            }
            return linesWithCloseOrder;
        }

        #endregion

        #region Log

        public void SendNewLogMessage(string message, LogMessageType type)
        {
            if (type == LogMessageType.Error)
            {
                message = "Grid error. Bot: " + this.Tab.NameStrategy + "\n"
                + "Security name: " + this.Tab.Connector.SecurityName + "\n"
                + message;
            }

            if (LogMessageEvent != null)
            {
                LogMessageEvent(message, type);
            }
            else if (type == LogMessageType.Error)
            {
                ServerMaster.SendNewLogMessage(message, type);
            }
        }

        public event Action<string, LogMessageType> LogMessageEvent;

        #endregion
    }

    public enum TradeGridPrimeType
    {
        MarketMaking,
        OpenPosition
    }

    public enum TradeGridRegime
    {
        Off,
        OffAndCancelOrders,
        On,
        CloseOnly,
        CloseForced
    }

    public enum TradeGridLogicEntryRegime
    {
        OnTrade,
        OncePerSecond
    }

    public enum OnOffRegime
    {
        On,
        Off
    }

    public enum TradeGridValueType
    {
        Absolute,
        Percent,
    }

    public enum TradeGridVolumeType
    {
        Contracts,
        ContractCurrency,
        DepositPercent
    }
}