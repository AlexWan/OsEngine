/*
 * Your rights to use code governed by this license http://o-s-a.net/doc/license_simple_engine.pdf
 * Ваши права на использование кода регулируются данной лицензией http://o-s-a.net/doc/license_simple_engine.pdf
*/

using OsEngine.Alerts;
using OsEngine.Entity;
using OsEngine.Language;
using OsEngine.Logging;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Windows.Forms.Integration;

namespace OsEngine.Journal.Internal
{
    public class PositionController
    {
        #region Static part with the work of the saving position flow

        public static List<PositionController> ControllersToCheck = new List<PositionController>();

        public static void Activate()
        {
            if (_worker != null)
            {
                return;
            }
            Task worker = new Task(WatcherHome);
            Task existing = Interlocked.CompareExchange(ref _worker, worker, null);
            if (existing == null)
            {
                _currentCulture = OsLocalization.CurCulture;
                worker.Start();
            }
        }

        private static Task _worker;

        private static CultureInfo _currentCulture;

        public static async void WatcherHome()
        {

            while (true)
            {
                try
                {
                    for (int i = 0; i < ControllersToCheck.Count; i++)
                    {
                        PositionController controller = ControllersToCheck[i];

                        if (controller == null)
                        {
                            continue;
                        }

                        controller.TryCleanStaleNoneOrders();
                        controller.SavePositions();
                        controller.TryPaintPositions();
                        controller.TrySaveStopLimits();
                    }

                    if (!MainWindow.ProccesIsWorked)
                    {
                        return;
                    }
                }
                catch
                {
                    // ignore
                }
                await Task.Delay(3000);
            }
        }

        #endregion

        #region Service

        public PositionController(string name, StartProgram startProgram)
        {
            _name = name;
            _startProgram = startProgram;

            Activate();

            if (_startProgram != StartProgram.IsOsOptimizer)
            {
                ControllersToCheck.Add(this);
                Load();
            }

            if (_deals != null &&
                _deals.Count > 0)
            {
                _openPositions = _deals.FindAll(
                    position => position.State != PositionStateType.Done
                                && position.State != PositionStateType.OpeningFail);
            }
        }

        private StartProgram _startProgram;

        private string _name;

        private void Load()
        {
            if (_startProgram == StartProgram.IsOsOptimizer)
            {
                return;
            }

            if (!File.Exists(@"Engine\" + _name + @"DealController.txt"))
            {
                return;
            }
            try
            {
                // 1 count the number of transactions in the file
                //1 считаем кол-во сделок в файле

                List<string> deals = new List<string>();

                using (StreamReader reader = new StreamReader(@"Engine\" + _name + @"DealController.txt"))
                {
                    try
                    {
                        Enum.TryParse(reader.ReadLine(), out _commissionType);
                        _commissionValue = reader.ReadLine().ToDecimal();
                    }
                    catch
                    {
                        // ignore
                    }

                    while (!reader.EndOfStream)
                    {
                        deals.Add(reader.ReadLine());
                    }
                }

                if (deals.Count == 0)
                {
                    return;
                }

                if (_startProgram == StartProgram.IsTester)
                {
                    return;
                }

                List<Position> positions = new List<Position>();

                int i = 0;
                foreach (string deal in deals)
                {
                    try
                    {
                        string[] dealFields = deal.Split('#');

                        // damaged record: too few fields, parsing by indexes is impossible
                        if (dealFields.Length < 25)
                        {
                            SendNewLogMessage(
                                "Skip damaged position record. Fields count: " + dealFields.Length,
                                LogMessageType.System);
                            continue;
                        }

                        positions.Add(new Position());
                        positions[i].SetDealFromString(deal);
                        UpdateOpenPositionArray(positions[i], false);
                    }
                    catch (Exception error)
                    {
                        SendNewLogMessage("ERROR on loading position " + error.ToString(), LogMessageType.Error);
                        positions.Remove(positions[i]);
                        i--;
                    }

                    i++;
                }

                _deals = positions;

                if (_deals != null && _deals.Count != 0)
                {
                    for (int i2 = 0; i2 < _deals.Count; i2++)
                    {
                        ProcessPosition(_deals[i2]);
                    }
                }
            }
            catch (Exception error)
            {
                SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        public void Delete()
        {
            try
            {
                // First two steps run before the early exit below: the 3s watcher must not
                // write the journal of a deleted controller on its next cycle, in Tester too
                _needToSave = false;

                // mirror of registration (:88-90): unregister from the static watcher
                if (_startProgram != StartProgram.IsOsOptimizer)
                {
                    for (int i = 0; i < ControllersToCheck.Count; i++)
                    {
                        if (ControllersToCheck[i] == null)
                        {
                            continue;
                        }
                        if (ControllersToCheck[i]._name == _name)
                        {
                            ControllersToCheck.RemoveAt(i);
                            break;
                        }
                    }
                }

                if (_startProgram == StartProgram.IsOsOptimizer
                    || _startProgram == StartProgram.IsTester)
                {
                    return;
                }

                string dealControllerPath = @"Engine\" + _name + @"DealController.txt";

                if (File.Exists(dealControllerPath))
                {
                    try
                    {
                        File.Delete(dealControllerPath);
                    }
                    catch (Exception error)
                    {
                        SendNewLogMessage(error.ToString(), LogMessageType.System);
                    }
                }

                string dealControllerStopLimitsPath = @"Engine\" + _name + @"DealControllerStopLimits.txt";

                if (File.Exists(dealControllerStopLimitsPath))
                {
                    try
                    {
                        File.Delete(dealControllerStopLimitsPath);
                    }
                    catch (Exception error)
                    {
                        SendNewLogMessage(error.ToString(), LogMessageType.System);
                    }
                }

                if (_gridOpenDeal != null)
                {
                    _gridOpenDeal.Click -= _gridOpenDeal_Click;
                    _gridOpenDeal.CellClick -= _gridOpenDeal_CellClick;
                    _gridOpenDeal.DataError -= _gridOpenDeal_DataError;
                    _gridOpenDeal = null;
                }
                if (_gridCloseDeal != null)
                {
                    _gridCloseDeal.Click -= _gridCloseDeal_Click;
                    _gridCloseDeal.CellClick += _gridCloseDeal_CellClick;
                    _gridCloseDeal.DataError -= _gridOpenDeal_DataError;
                    _gridCloseDeal = null;
                }
            }
            catch (Exception error)
            {
                SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        public void Clear()
        {
            try
            {
                List<Position> deals = _deals;

                _deals = new List<Position>();

                for (int i = 0; deals != null && i < deals.Count; i++)
                {
                    ProcessPosition(deals[i]);
                }

                _openPositions = new List<Position>();
                _openLongChanged = true;
                _openShortChanged = true;
                _closePositionChanged = true;
                _closeShortChanged = true;
                _closeLongChanged = true;
                _positionsToPaint = new List<Position>();
                ClearPositionsGrid();
                _needToSave = true;
            }
            catch (Exception error)
            {
                SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        public CommissionType CommissionType
        {
            get { return _commissionType; }
            set
            {
                if (value == _commissionType)
                {
                    return;
                }
                _commissionType = value;

                for (int i = 0; AllPositions != null && i < AllPositions.Count; i++)
                {
                    AllPositions[i].CommissionType = _commissionType;
                }

                _needToSave = true;
            }
        }
        private CommissionType _commissionType;

        public decimal CommissionValue
        {
            get { return _commissionValue; }
            set
            {
                if (value == _commissionValue)
                {
                    return;
                }
                _commissionValue = value;


                for (int i = 0; AllPositions != null && i < AllPositions.Count; i++)
                {
                    AllPositions[i].CommissionValue = _commissionValue;
                }

                _needToSave = true;
            }

        }
        private decimal _commissionValue;

        private bool _needToSave;

        private void SavePositions()
        {
            if (!_needToSave)
            {
                return;
            }

            if (_startProgram == StartProgram.IsOsOptimizer)
            {
                return;
            }

            _needToSave = false;

            try
            {
                string saveString = GetSaveString();

                using (StreamWriter writer = new StreamWriter(@"Engine\" + _name + @"DealController.txt", false))
                {
                    writer.Write(saveString);
                }
            }
            catch (Exception error)
            {
                if (error.ToString().Contains("cannot access"))
                {
                    return;
                }
                SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        private string GetSaveString()
        {
            StringBuilder result = new StringBuilder();

            result.Append(_commissionType + "\r\n");
            result.Append(_commissionValue + "\r\n");

            if (_startProgram == StartProgram.IsOsTrader)
            {
                List<Position> deals = _deals;

                for (int i = 0; deals != null && i < deals.Count; i++)
                {
                    Position pos = deals[i];

                    if (pos == null)
                    {
                        continue;
                    }

                    result.Append(deals[i].GetStringForSave() + "\r\n");
                }
            }

            return result.ToString();
        }

        public void Save()
        {
            _needToSave = true;
        }

        public void NeedToUpdateStatePositions()
        {
            for (int i = 0; i < _deals.Count; i++)
            {
                if (_deals[i] == null)
                {
                    _deals.RemoveAt(i);
                    i--;
                    continue;
                }

                UpdateOpenPositionArray(_deals[i]);
            }

            _openLongChanged = true;
            _openShortChanged = true;
            _closePositionChanged = true;
            _closeShortChanged = true;
            _closeLongChanged = true;
        }

        #endregion

        #region Working with a position

        private List<Position> _deals;

        private readonly object _dealsLocker = new object();

        public void SetNewPosition(Position newPosition)
        {
            if (newPosition == null)
            {
                return;
            }

            // saving
            // сохраняем

            newPosition.CommissionType = CommissionType;
            newPosition.CommissionValue = CommissionValue;

            lock (_dealsLocker)
            {
                if (_deals == null)
                {
                    _deals = new List<Position>();
                }

                if (_startProgram == StartProgram.IsOsTrader
                    && _deals.Find(pos => pos != null && pos.Number == newPosition.Number) != null)
                {
                    return;
                }

                _deals.Add(newPosition);

                for (int i = 0; i < _deals.Count; i++)
                {
                    if (_deals[i] == null)
                    {
                        _deals.RemoveAt(i);
                        i--;
                    }
                }

                _openPositions.Add(newPosition);
            }

            ProcessPosition(newPosition);
            _lastPositionChange = true;

            if (newPosition.Direction == Side.Buy)
            {
                _openLongChanged = true;
            }
            else
            {
                _openShortChanged = true;
            }

            _needToSave = true;
        }

        public void DeletePosition(Position position)
        {
            if (_deals == null || _deals.Count == 0)
            {
                return;
            }

            if (position == null)
            {
                return;
            }

            // убираем в общем хранилище

            lock (_dealsLocker)
            {
                for (int i = 0; i < _deals.Count; i++)
                {
                    if (_deals[i].Number == position.Number)
                    {
                        _deals.RemoveAt(i);
                        break;
                    }
                }

                // убираем в хранилищах открытых позиций

                for (int i = 0; i < _openPositions.Count; i++)
                {
                    if (_openPositions[i].Number == position.Number)
                    {
                        _openPositions.RemoveAt(i);
                        break;
                    }
                }

                for (int i = 0; _openLongPosition != null && i < _openLongPosition.Count; i++)
                {
                    if (_openLongPosition[i].Number == position.Number)
                    {
                        _openLongPosition.RemoveAt(i);
                        break;
                    }
                }

                for (int i = 0; _openShortPositions != null && i < _openShortPositions.Count; i++)
                {
                    if (_openShortPositions[i].Number == position.Number)
                    {
                        _openShortPositions.RemoveAt(i);
                        break;
                    }
                }

                // убираем из хранилищь закрытых позиций

                for (int i = 0; _closePositions != null && i < _closePositions.Count; i++)
                {
                    if (_closePositions[i].Number == position.Number)
                    {
                        _closePositions.RemoveAt(i);
                        break;
                    }
                }

                for (int i = 0; _closeLongPositions != null && i < _closeLongPositions.Count; i++)
                {
                    if (_closeLongPositions[i].Number == position.Number)
                    {
                        _closeLongPositions.RemoveAt(i);
                        break;
                    }
                }

                for (int i = 0; _closeShortPositions != null && i < _closeShortPositions.Count; i++)
                {
                    if (_closeShortPositions[i].Number == position.Number)
                    {
                        _closeShortPositions.RemoveAt(i);
                        break;
                    }
                }
            }

            _openLongChanged = true;
            _openShortChanged = true;
            _closePositionChanged = true;
            _closeShortChanged = true;
            _closeLongChanged = true;

            ProcessPosition(position);

            _needToSave = true;
        }

        public void SetUpdateOrderInPositions(Order updateOrder, bool canUpdateOrderNumber)
        {
            if (_deals == null)
            {
                return;
            }

            lock (_dealsLocker)
            {
                if (string.IsNullOrEmpty(updateOrder.ParentOrderNumberMarket) == false)
                {
                    SetChildOrderInPositions(updateOrder);
                    _needToSave = true;
                    return;
                }

                for (int i = _deals.Count - 1; i > -1; i--)
                {
                    Position curPosition = null;

                    try
                    {
                        curPosition = _deals[i];
                    }
                    catch (Exception error)
                    {
                        // NeedToUpdateStatePositions and UI paths mutate _deals without the lock,
                        // the list can shrink between the Count check and the indexer
                        SendNewLogMessage("Update order scan skipped at index " + i + ", journal " + _name + ". " + error.ToString(), LogMessageType.Error);
                        continue;
                    }

                    if (curPosition == null)
                    {
                        continue;
                    }

                    if (curPosition.SecurityName != updateOrder.SecurityNameCode)
                    {
                        continue;
                    }

                    bool isCloseOrder = false;

                    if (curPosition.CloseOrders != null && curPosition.CloseOrders.Count > 0)
                    {
                        for (int indexCloseOrders = 0; indexCloseOrders < curPosition.CloseOrders.Count; indexCloseOrders++)
                        {
                            if (canUpdateOrderNumber == false)
                            {
                                if (curPosition.CloseOrders[indexCloseOrders].NumberUser == updateOrder.NumberUser
                                && string.IsNullOrEmpty(curPosition.CloseOrders[indexCloseOrders].NumberMarket))
                                {
                                    isCloseOrder = true;
                                    break;
                                }
                                else if (curPosition.CloseOrders[indexCloseOrders].NumberUser == updateOrder.NumberUser
                                    && curPosition.CloseOrders[indexCloseOrders].NumberMarket == updateOrder.NumberMarket)
                                {
                                    isCloseOrder = true;
                                    break;
                                }
                            }
                            else
                            {
                                if (curPosition.CloseOrders[indexCloseOrders].NumberUser == updateOrder.NumberUser)
                                {
                                    isCloseOrder = true;
                                    break;
                                }
                            }
                        }
                    }

                    bool isOpenOrder = false;

                    if (isCloseOrder == false ||
                        curPosition.OpenOrders != null && curPosition.OpenOrders.Count > 0)
                    {
                        for (int indexOpenOrd = 0; curPosition.OpenOrders != null && indexOpenOrd < curPosition.OpenOrders.Count; indexOpenOrd++)
                        {
                            if (curPosition.OpenOrders[indexOpenOrd] == null)
                            {
                                continue;
                            }

                            if (canUpdateOrderNumber == false)
                            {
                                if (curPosition.OpenOrders[indexOpenOrd].NumberUser == updateOrder.NumberUser
                                && string.IsNullOrEmpty(curPosition.OpenOrders[indexOpenOrd].NumberMarket))
                                {
                                    isOpenOrder = true;
                                    break;
                                }
                                if (curPosition.OpenOrders[indexOpenOrd].NumberUser == updateOrder.NumberUser
                                    && curPosition.OpenOrders[indexOpenOrd].NumberMarket == updateOrder.NumberMarket)
                                {
                                    isOpenOrder = true;
                                    break;
                                }
                            }
                            else
                            {
                                if (curPosition.OpenOrders[indexOpenOrd].NumberUser == updateOrder.NumberUser)
                                {
                                    isOpenOrder = true;
                                    break;
                                }

                            }
                        }
                    }

                    if (isOpenOrder || isCloseOrder)
                    {
                        PositionStateType positionState = curPosition.State;
                        decimal lastPosVolume = curPosition.OpenVolume;

                        curPosition.SetOrder(updateOrder);

                        if (positionState != curPosition.State ||
                            lastPosVolume != curPosition.OpenVolume
                            || (curPosition.OpenOrders.Count > 1 && curPosition.OpenVolume == 0) // на случай если надо восстановить позицию после файл статуса
                            )
                        {
                            _openLongChanged = true;
                            _openShortChanged = true;
                            _closePositionChanged = true;
                            _closeShortChanged = true;
                            _closeLongChanged = true;

                            UpdateOpenPositionArray(curPosition);
                        }

                        if (positionState != curPosition.State && PositionStateChangeEvent != null)
                        {
                            PositionStateChangeEvent(curPosition);
                        }

                        if (lastPosVolume != curPosition.OpenVolume && PositionNetVolumeChangeEvent != null)
                        {
                            PositionNetVolumeChangeEvent(curPosition);
                        }

                        if (i < _deals.Count)
                        {
                            ProcessPosition(curPosition);
                        }

                        break;
                    }
                }
            }
            _needToSave = true;
        }

        private void SetChildOrderInPositions(Order updateOrder)
        {
            // вызывать только под lock (_dealsLocker).
            // updateOrder - дочерний ордер активированного стоп-ордера

            for (int i = _deals.Count - 1; i > -1; i--)
            {
                Position curPosition = _deals[i];

                if (curPosition == null)
                {
                    continue;
                }

                // 1 ищем материнский ордер в позиции

                Order parentOrder = null;
                bool parentIsOpenOrder = false;

                for (int j = 0; curPosition.OpenOrders != null && j < curPosition.OpenOrders.Count; j++)
                {
                    if (curPosition.OpenOrders[j] != null
                        && curPosition.OpenOrders[j].NumberMarket == updateOrder.ParentOrderNumberMarket)
                    {
                        parentOrder = curPosition.OpenOrders[j];
                        parentIsOpenOrder = true;
                        break;
                    }
                }

                if (parentOrder == null)
                {
                    for (int j = 0; curPosition.CloseOrders != null && j < curPosition.CloseOrders.Count; j++)
                    {
                        if (curPosition.CloseOrders[j] != null
                            && curPosition.CloseOrders[j].NumberMarket == updateOrder.ParentOrderNumberMarket)
                        {
                            parentOrder = curPosition.CloseOrders[j];
                            break;
                        }
                    }
                }

                if (parentOrder == null)
                {
                    continue;
                }

                // 2 ищем уже привязанного дочернего по ParentOrderNumberMarket:
                // его NumberUser после рестарта приложения может быть новым

                Order childInPosition = null;

                for (int j = 0; curPosition.OpenOrders != null && j < curPosition.OpenOrders.Count; j++)
                {
                    if (curPosition.OpenOrders[j] != null
                        && curPosition.OpenOrders[j].ParentOrderNumberMarket == updateOrder.ParentOrderNumberMarket)
                    {
                        childInPosition = curPosition.OpenOrders[j];
                        break;
                    }
                }

                if (childInPosition == null)
                {
                    for (int j = 0; curPosition.CloseOrders != null && j < curPosition.CloseOrders.Count; j++)
                    {
                        if (curPosition.CloseOrders[j] != null
                            && curPosition.CloseOrders[j].ParentOrderNumberMarket == updateOrder.ParentOrderNumberMarket)
                        {
                            childInPosition = curPosition.CloseOrders[j];
                            break;
                        }
                    }
                }

                PositionStateType positionState = curPosition.State;
                decimal lastPosVolume = curPosition.OpenVolume;

                if (childInPosition != null)
                {   // дочерний уже в позиции. Обновляем
                    childInPosition.NumberUser = updateOrder.NumberUser; // синхронизация номера для SetOrder
                    curPosition.SetOrder(updateOrder);
                }
                else if (parentIsOpenOrder)
                {
                    curPosition.AddNewOpenOrder(updateOrder);
                }
                else
                {
                    curPosition.AddNewCloseOrder(updateOrder);
                }

                if (positionState != curPosition.State ||
                    lastPosVolume != curPosition.OpenVolume)
                {
                    _openLongChanged = true;
                    _openShortChanged = true;
                    _closePositionChanged = true;
                    _closeShortChanged = true;
                    _closeLongChanged = true;

                    UpdateOpenPositionArray(curPosition);
                }

                if (positionState != curPosition.State && PositionStateChangeEvent != null)
                {
                    PositionStateChangeEvent(curPosition);
                }

                if (lastPosVolume != curPosition.OpenVolume && PositionNetVolumeChangeEvent != null)
                {
                    PositionNetVolumeChangeEvent(curPosition);
                }

                ProcessPosition(curPosition);

                return;
            }
        }

        public bool SetNewTrade(MyTrade trade)
        {
            if (_deals == null)
            {
                return false;
            }

            bool isMyTrade = false;

            lock (_dealsLocker)
            {
                for (int i = _deals.Count - 1; i > -1; i--)
                {
                    Position position = _deals[i];

                    if (position == null)
                    {
                        continue;
                    }

                    bool isCloseOrder = false;

                    if (position.CloseOrders != null)
                    {
                        for (int indexCloseOrd = 0; indexCloseOrd < position.CloseOrders.Count; indexCloseOrd++)
                        {
                            Order closeOrder = position.CloseOrders[indexCloseOrd];

                            if (closeOrder == null)
                            {
                                continue;
                            }

                            if (closeOrder.NumberMarket == trade.NumberOrderParent)
                            {
                                isCloseOrder = true;
                                break;
                            }
                        }
                    }
                    bool isOpenOrder = false;

                    if (isCloseOrder == false &&
                        position.OpenOrders != null
                        && position.OpenOrders.Count > 0)
                    {
                        for (int indOpenOrd = 0; indOpenOrd < position.OpenOrders.Count; indOpenOrd++)
                        {
                            Order openOrder = position.OpenOrders[indOpenOrd];

                            if (openOrder == null)
                            {
                                continue;
                            }

                            if (openOrder.NumberMarket == trade.NumberOrderParent)
                            {
                                isOpenOrder = true;
                                break;
                            }
                        }
                    }

                    if (isOpenOrder || isCloseOrder)
                    {
                        isMyTrade = true;

                        PositionStateType positionState = position.State;

                        decimal lastPosVolume = position.OpenVolume;

                        position.SetTrade(trade);

                        if (positionState != position.State ||
                            lastPosVolume != position.OpenVolume)
                        {
                            UpdateOpenPositionArray(position);
                            _openLongChanged = true;
                            _openShortChanged = true;
                            _closePositionChanged = true;
                            _closeShortChanged = true;
                            _closeLongChanged = true;
                        }

                        if (positionState != position.State && PositionStateChangeEvent != null)
                        {
                            PositionStateChangeEvent(position);
                        }

                        if (lastPosVolume != position.OpenVolume && PositionNetVolumeChangeEvent != null)
                        {
                            PositionNetVolumeChangeEvent(position);
                        }

                        ProcessPosition(position);
                        break;
                    }
                }
            }

            if (isMyTrade)
            {
                _needToSave = true;
                return true;
            }

            return false;
        }

        public void SetBidAsk(decimal bid, decimal ask)
        {
            if (_deals == null)
            {
                return;
            }

            List<Position> positions = OpenPositions;

            if (positions == null ||
                positions.Count == 0)
            {
                return;
            }

            for (int i = positions.Count - 1; i > -1; i--)
            {
                Position pos = positions[i];

                if (pos == null)
                {
                    continue;
                }

                if (pos.State == PositionStateType.Open
                    || pos.State == PositionStateType.Closing
                    || pos.State == PositionStateType.ClosingFail)
                {
                    decimal profitOld = pos.ProfitOperationAbs;

                    pos.SetBidAsk(bid, ask);

                    if (profitOld != pos.ProfitOperationAbs)
                    {
                        ProcessPosition(pos);
                    }
                }
            }
        }

        private List<Position> _emptyList = new List<Position>();

        #endregion

        #region StopLimits

        public void SetStopLimits(List<PositionOpenerToStopLimit> stopLimits)
        {
            _actualStopLimits = stopLimits;
            _needToSaveStopLimit = true;
        }

        private List<PositionOpenerToStopLimit> _actualStopLimits;

        private bool _needToSaveStopLimit;

        // Load failure of an existing journal: empty in-memory list then must not truncate the file
        private bool _stopLimitsLoadFailed;

        private void TrySaveStopLimits()
        {
            if (_startProgram == StartProgram.IsOsOptimizer
                || _startProgram == StartProgram.IsTester)
            {
                return;
            }

            if (_needToSaveStopLimit == false)
            {
                return;
            }

            _needToSaveStopLimit = false;

            // Journal failed to load - overwriting it would destroy the only copy of the data (bug-0455)
            if (_stopLimitsLoadFailed)
            {
                return;
            }

            try
            {
                if (_actualStopLimits == null
                   || _actualStopLimits.Count == 0)
                { // очищаем файл от записей
                    using (StreamWriter writer = new StreamWriter(@"Engine\" + _name + @"DealControllerStopLimits.txt", false))
                    {

                    }
                    return;
                }

                string positionsString = "";

                for (int i = 0; i < _actualStopLimits.Count; i++)
                {
                    if (_actualStopLimits[i].LifeTimeType == PositionOpenerToStopLifeTimeType.NoLifeTime)
                    {
                        positionsString += _actualStopLimits[i].GetSaveString() + "\n";
                    }
                }

                using (StreamWriter writer = new StreamWriter(@"Engine\" + _name + @"DealControllerStopLimits.txt", false))
                {
                    writer.Write(positionsString);
                }
            }
            catch (Exception error)
            {
                SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }

        }

        public List<PositionOpenerToStopLimit> LoadStopLimits()
        {
            _stopLimitsLoadFailed = false;

            try
            {
                if (_startProgram != StartProgram.IsOsTrader)
                {
                    return null;
                }

                if (File.Exists(@"Engine\" + _name + @"DealControllerStopLimits.txt") == false)
                {
                    return null;
                }

                // 1 count the number of transactions in the file
                //1 считаем кол-во сделок в файле

                List<string> orders = new List<string>();



                using (StreamReader reader = new StreamReader(@"Engine\" + _name + @"DealControllerStopLimits.txt"))
                {
                    while (!reader.EndOfStream)
                    {
                        orders.Add(reader.ReadLine());
                    }
                }

                List<PositionOpenerToStopLimit> stopLimits = new List<PositionOpenerToStopLimit>();

                for (int i = 0; i < orders.Count; i++)
                {
                    string str = orders[i];

                    if (String.IsNullOrEmpty(str))
                    {
                        continue;
                    }

                    try
                    {
                        PositionOpenerToStopLimit stop = new PositionOpenerToStopLimit();
                        stop.LoadFromString(str);
                        stopLimits.Add(stop);
                    }
                    catch (Exception error)
                    { // One damaged record must not cost the whole journal: BotTabSimple keeps the
                      // empty result and the next TrySaveStopLimits overwrites the file with an empty list
                        string damagedText = str.Length > 300 ? str.Substring(0, 300) + "..." : str;
                        SendNewLogMessage("StopLimits journal " + _name + ": record on line " + (i + 1)
                            + " skipped. Damaged record: " + damagedText + ". " + error.GetType().Name,
                            LogMessageType.Error);
                    }
                }

                if (stopLimits.Count == 0 && orders.Count > 0)
                { // All records are damaged (blank lines never parse and count as damaged): null
                  // means "load failed" and is not mistaken for an empty journal. The damaged
                  // content is preserved in the Error log above
                    _stopLimitsLoadFailed = true;
                    SendNewLogMessage("StopLimits journal " + _name + ": file exists but is not readable (" + orders.Count + " line(s), 0 records loaded). Saving is suppressed until the file is repaired or deleted and the bot is restarted.", LogMessageType.Error);
                    return null;
                }

                return stopLimits;
            }
            catch (Exception error)
            {
                _stopLimitsLoadFailed = true;
                SendNewLogMessage(error.ToString() + " StopLimits journal " + _name + ": file exists but is not readable. Saving is suppressed until the file is repaired or deleted and the bot is restarted.", LogMessageType.Error);
            }

            return null;
        }

        #endregion

        #region Last position

        private bool _lastPositionChange = true;

        public Position LastPosition
        {
            get
            {
                if (_lastPositionChange)
                {
                    if (_deals != null && _deals.Count != 0)
                    {
                        _lastPosition = _deals[_deals.Count - 1];
                    }
                    else
                    {
                        _lastPosition = null;
                    }
                    _lastPositionChange = false;
                }

                return _lastPosition;

            }
        }
        private Position _lastPosition;

        #endregion

        #region Reader snapshots and Iceberg add

        /// <summary>
        /// Copy of the open positions list under lock(_dealsLocker).
        /// For lock-free readers (Journal.IsMyOrder), BUG-0291.
        /// </summary>
        public List<Position> CreateOpenPositionsSnapshot()
        {
            lock (_dealsLocker)
            {
                try
                {
                    if (_openPositions == null)
                    {
                        return new List<Position>();
                    }
                    return new List<Position>(_openPositions);
                }
                catch (Exception error) when (error is InvalidOperationException || error is ArgumentException)
                {
                    // Unlocked mutators of already published data (residual: CopyTrader, UI paths,
                    // see CheckOrdersForStale) can tear the copy apart. Degrade to empty list,
                    // the reader then matches nothing instead of throwing.
                    SendNewLogMessage("Open positions snapshot skipped, journal " + _name + ". " + error.ToString(), LogMessageType.Error);
                    return new List<Position>();
                }
            }
        }

        /// <summary>
        /// Copy of all positions (history) list under lock(_dealsLocker).
        /// For lock-free readers (Journal.IsMyOrder), BUG-0291.
        /// </summary>
        public List<Position> CreateAllPositionsSnapshot()
        {
            lock (_dealsLocker)
            {
                try
                {
                    if (_deals == null)
                    {
                        return new List<Position>();
                    }
                    return new List<Position>(_deals);
                }
                catch (Exception error) when (error is InvalidOperationException || error is ArgumentException)
                {
                    // Same degradation as in CreateOpenPositionsSnapshot
                    SendNewLogMessage("All positions snapshot skipped, journal " + _name + ". " + error.ToString(), LogMessageType.Error);
                    return new List<Position>();
                }
            }
        }

        /// <summary>
        /// Copy of one position order list under lock(_dealsLocker). null order list in, null out.
        /// For lock-free readers (Journal.IsMyOrder), BUG-0291.
        /// </summary>
        public List<Order> CreateOrderListSnapshot(List<Order> orders)
        {
            if (orders == null)
            {
                return null;
            }

            lock (_dealsLocker)
            {
                try
                {
                    return new List<Order>(orders);
                }
                catch (Exception error) when (error is InvalidOperationException || error is ArgumentException)
                {
                    // Same degradation as in CheckOrdersForStale (transient), the reader
                    // treats null as an empty list and matches nothing in this position.
                    SendNewLogMessage("Order list snapshot skipped, journal " + _name + ". " + error.ToString(), LogMessageType.Error);
                    return null;
                }
            }
        }

        /// <summary>
        /// Adds an order of an iceberg worker to the position under lock(_dealsLocker).
        /// Before this method IcebergMaker.Check() called Position.AddNewOpenOrder /
        /// AddNewCloseOrder directly without a lock and raced with journal readers (BUG-0291).
        /// Returns false when arguments are null (Error log, no exception).
        /// </summary>
        public bool AddIcebergOrderToPosition(Position position, Order order, bool isCloseOrder)
        {
            if (position == null || order == null)
            {
                SendNewLogMessage("Iceberg order add refused. Position "
                    + (position == null ? "null" : position.Number.ToString())
                    + ", order " + (order == null ? "null" : order.NumberUser.ToString()),
                    LogMessageType.Error);
                return false;
            }

            lock (_dealsLocker)
            {
                if (isCloseOrder)
                {
                    position.AddNewCloseOrder(order);
                }
                else
                {
                    position.AddNewOpenOrder(order);
                }

                _needToSave = true;
            }

            return true;
        }

        #endregion

        #region Open positions

        public List<Position> OpenPositions
        {
            get
            {
                return _openPositions;
            }
        }
        private List<Position> _openPositions = new List<Position>();

        private void UpdateOpenPositionArray(Position position, bool checkNum = true)
        {
            if (position.State != PositionStateType.Done && position.State != PositionStateType.OpeningFail)
            {
                // then the open position
                // это открытая позиция
                if (checkNum == true)
                {
                    if (_openPositions.Find(pos => pos != null && pos.Number == position.Number) == null)
                    {
                        _openPositions.Add(position);
                    }
                }
                else
                {
                    _openPositions.Add(position);
                }
            }
            else
            {
                // closed
                // закрытая

                for(int i = 0; i< _openPositions.Count; i++)
                {
                    if (OpenPositions[i].Number == position.Number)
                    {
                        _openPositions.RemoveAt(i);
                        i--;
                    }
                }
            }
        }

        #endregion

        #region Open longs

        private bool _openLongChanged = true;

        public List<Position> OpenLongPosition
        {
            get
            {
                if (_openLongChanged)
                {
                    _openLongChanged = false;

                    if (_deals != null && _deals.Count != 0)
                    {
                        _openLongPosition = _deals.FindAll(
                            position => position != null
                                        && (position.State != PositionStateType.Done
                                        && position.State != PositionStateType.OpeningFail
                                        && position.Direction == Side.Buy)
                            );
                    }
                    else
                    {
                        _openLongPosition = null;
                    }
                }

                if (_openLongPosition == null)
                {
                    return _emptyList;
                }
                return _openLongPosition;
            }
        }
        private List<Position> _openLongPosition = new List<Position>();

        #endregion

        #region Open shorts

        private bool _openShortChanged = true;

        public List<Position> OpenShortPosition
        {
            get
            {
                if (_openShortChanged)
                {
                    _openShortChanged = false;

                    if (_deals != null && _deals.Count != 0)
                    {
                        _openShortPositions = _deals.FindAll(
                            position => position != null
                                        && (position.State != PositionStateType.Done
                                        && position.State != PositionStateType.OpeningFail
                                        && position.Direction == Side.Sell)
                            );
                    }
                    else
                    {
                        _openShortPositions = null;
                    }
                }
                if (_openShortPositions == null)
                {
                    return _emptyList;
                }
                return _openShortPositions;
            }
        }
        private List<Position> _openShortPositions = new List<Position>();

        #endregion

        #region Closed positions

        private bool _closePositionChanged = true;

        public List<Position> ClosePositions
        {
            get
            {
                if (_closePositionChanged)
                {
                    _closePositionChanged = false;

                    if (_deals != null && _deals.Count != 0)
                    {
                        _closePositions = _deals.FindAll(
                            position => position != null
                                        && (position.State == PositionStateType.Done
                                        || position.State == PositionStateType.OpeningFail));
                    }
                    else
                    {
                        _closePositions = null;
                    }
                }
                if (_closePositions == null)
                {
                    return _emptyList;
                }
                return _closePositions;
            }
        }
        private List<Position> _closePositions;

        #endregion

        #region Closed longs

        private bool _closeLongChanged = true;

        public List<Position> CloseLongPosition
        {
            get
            {
                if (_closeLongChanged)
                {
                    _closeLongChanged = false;

                    if (_deals != null && _deals.Count != 0)
                    {
                        _closeLongPositions = _deals.FindAll(
                            position => position != null && ((position.State == PositionStateType.Done
                                         || position.State == PositionStateType.OpeningFail)
                                        && position.Direction == Side.Buy));
                    }
                    else
                    {
                        _closeLongPositions = null;
                    }
                }
                if (_closeLongPositions == null)
                {
                    return _emptyList;
                }
                return _closeLongPositions;
            }
        }
        private List<Position> _closeLongPositions;

        #endregion

        #region Closed shorts

        private bool _closeShortChanged = true;

        public List<Position> CloseShortPosition
        {
            get
            {
                if (_closeShortChanged)
                {
                    _closeShortChanged = false;

                    if (_deals != null && _deals.Count != 0)
                    {
                        _closeShortPositions = _deals.FindAll(
                            position => position != null && ((position.State == PositionStateType.Done
                                         || position.State == PositionStateType.OpeningFail)
                                        && position.Direction == Side.Sell)
                            );
                    }
                    else
                    {
                        _closeShortPositions = null;
                    }
                }
                if (_closeShortPositions == null)
                {
                    return _emptyList;
                }
                return _closeShortPositions;
            }
        }
        private List<Position> _closeShortPositions;

        #endregion

        #region Stale unconfirmed orders

        // How long an order with State=None (never confirmed by the exchange) may keep the
        // position active before it is dropped by the periodic sweep.
        private static readonly TimeSpan _noneOrderStaleTimeout = TimeSpan.FromSeconds(180);

        /// <summary>
        /// Periodic sweep (called from WatcherHome): drop order records that were added to a
        /// position but never confirmed by the exchange (State=None, empty NumberMarket) and
        /// therefore keep the position stuck in Opening/Closing forever.
        /// </summary>
        private void TryCleanStaleNoneOrders()
        {
            DateTime cutoff = DateTime.Now - _noneOrderStaleTimeout;

            List<Position> changed = new List<Position>();
            List<Position> stateChanged = new List<Position>();

            try
            {
                lock (_dealsLocker)
                {
                    if (_deals == null || _deals.Count == 0)
                    {
                        return;
                    }

                    for (int i = 0; i < _deals.Count; i++)
                    {
                        Position position = _deals[i];

                        if (position == null)
                        {
                            continue;
                        }

                        PositionStateType stateBefore = position.State;

                        bool removed = CheckOrdersForStale(position.OpenOrders, position, cutoff);
                        removed |= CheckOrdersForStale(position.CloseOrders, position, cutoff);

                        if (removed == false)
                        {
                            continue;
                        }

                        changed.Add(position);

                        if (position.State != stateBefore)
                        {
                            stateChanged.Add(position);
                        }
                    }

                    if (changed.Count == 0)
                    {
                        return;
                    }

                    for (int i = 0; i < changed.Count; i++)
                    {
                        UpdateOpenPositionArray(changed[i]);
                    }

                    _openLongChanged = true;
                    _openShortChanged = true;
                    _closePositionChanged = true;
                    _closeLongChanged = true;
                    _closeShortChanged = true;
                    _needToSave = true;
                }
            }
            catch (Exception error)
            {
                SendNewLogMessage("Stale order check error: " + error.ToString(), LogMessageType.Error);
                return;
            }

            // Side effects outside the lock: UI queue and state change events.
            for (int i = 0; i < changed.Count; i++)
            {
                ProcessPosition(changed[i]);
            }

            for (int i = 0; i < stateChanged.Count; i++)
            {
                if (PositionStateChangeEvent != null)
                {
                    PositionStateChangeEvent(stateChanged[i]);
                }
            }
        }

        /// <summary>
        /// Remove stale unconfirmed (State=None, no market number) orders from one order list.
        /// Returns true if at least one order was removed.
        /// </summary>
        private bool CheckOrdersForStale(List<Order> orders, Position position, DateTime cutoff)
        {
            if (orders == null || orders.Count == 0)
            {
                return false;
            }

            List<Order> snapshot = null;

            try
            {
                snapshot = new List<Order>(orders);
            }
            catch (InvalidOperationException)
            {
                // IcebergMaker.Check() adds orders to the position without lock(_dealsLocker),
                // so the list can change while it is being copied. Skip this position for now;
                // it will be processed on the next WatcherHome pass (in 3 seconds).
                // Not an error: transient, minimized by the lock above.
                SendNewLogMessage("Stale order check skipped: position " + position.Number
                    + " order list was modified concurrently", LogMessageType.System);
                return false;
            }

            bool changed = false;

            for (int i = 0; i < snapshot.Count; i++)
            {
                Order order = snapshot[i];

                if (order == null)
                {
                    continue;
                }

                if (order.State != OrderStateType.None
                    || string.IsNullOrEmpty(order.NumberMarket) == false)
                {
                    continue;
                }

                if (order.PositionAddTime == DateTime.MinValue)
                {
                    // Legacy/other adders have no timestamp, the age cannot be proven - do not remove.
                    continue;
                }

                if (order.PositionAddTime >= cutoff)
                {
                    continue;
                }

                // RemoveOrder guards VolumeExecute/MyTrades and returns true only on a real removal,
                // so we never log or mark the position when the order was actually kept.
                if (position.RemoveOrder(order) == false)
                {
                    continue;
                }

                SendNewLogMessage("Stale unconfirmed order removed (State=None, no NumberMarket). Position "
                    + position.Number + ", NumberUser " + order.NumberUser, LogMessageType.Error);

                changed = true;
            }

            return changed;
        }

        #endregion

        #region All positions

        public List<Position> AllPositions
        {
            get
            {
                if (_deals == null)
                {
                    return _emptyList;
                }
                return _deals;
            }
        }

        public Position GetPositionForNumber(int number)
        {
            return _deals.Find(position => position != null && position.Number == number);
        }

        #endregion

        #region Drawing of positions in the tables

        private void TryPaintPositions()
        {
            if (_startProgram == StartProgram.IsOsOptimizer)
            {
                return;
            }

            try
            {
                if (_hostCloseDeal == null ||
                    _hostOpenDeal == null ||
                    _positionsToPaint.Count == 0)
                {
                    return;
                }

                if (_gridOpenDeal == null ||
                    _gridCloseDeal == null)
                {
                    return;
                }


                try
                {
                    while (_positionsToPaint.Count != 0)
                    {
                        Position newElement = _positionsToPaint[0];

                        if (newElement != null)
                        {
                            PaintPosition(newElement);
                        }
                        _positionsToPaint.RemoveAt(0);
                    }

                    Sort(_gridOpenDeal, _sortModeOpenPoses);
                    Sort(_gridCloseDeal, _sortModeClosePoses);
                }
                catch
                {
                    // ignore
                }
            }
            catch (Exception error)
            {
                SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        private List<Position> _positionsToPaint = new List<Position>();

        private void CreateTable()
        {
            _gridOpenDeal = CreateNewTable();
            _gridCloseDeal = CreateNewTable();

            _gridCloseDeal.ScrollBars = ScrollBars.Vertical;

            _gridOpenDeal.Click += _gridOpenDeal_Click;
            _gridOpenDeal.CellClick += _gridOpenDeal_CellClick;
            _gridOpenDeal.DataError += _gridOpenDeal_DataError;

            _gridCloseDeal.Click += _gridCloseDeal_Click;
            _gridCloseDeal.DataError += _gridOpenDeal_DataError;
            _gridCloseDeal.CellClick += _gridCloseDeal_CellClick;
        }

        private void _gridCloseDeal_CellClick(object sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex != -1)
                return;

            DataGridView grid = sender as DataGridView;
            if (grid == null) return;

            UpdateGridSortMod(ref grid, e, ref _sortModeClosePoses);
            Sort(grid, _sortModeClosePoses);
        }

        private void _gridOpenDeal_CellClick(object sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex != -1)
                return;

            DataGridView grid = sender as DataGridView;
            if (grid == null) return;

            UpdateGridSortMod(ref grid, e, ref _sortModeOpenPoses);
            Sort(grid, _sortModeOpenPoses);
        }

        private void _gridOpenDeal_DataError(object sender, DataGridViewDataErrorEventArgs e)
        {
            SendNewLogMessage(e.ToString(), Logging.LogMessageType.Error);
        }

        private DataGridView CreateNewTable()
        {
            try
            {
                DataGridView newGrid = DataGridFactory.GetDataGridPosition();
                newGrid.ScrollBars = ScrollBars.Vertical;

                return newGrid;
            }
            catch (Exception error)
            {
                SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }
            return null;
        }

        private void ClearPositionsGrid()
        {
            if (_gridOpenDeal == null || _hostOpenDeal == null)
            {
                return;
            }
            if (!_hostOpenDeal.Dispatcher.CheckAccess())
            {
                _hostOpenDeal.Dispatcher.Invoke(new Action(ClearPositionsGrid));
                return;
            }

            if (_gridOpenDeal != null)
            {
                _gridOpenDeal.Rows.Clear();
            }
            else if (_gridCloseDeal != null)
            {
                _gridCloseDeal.Rows.Clear();
            }
        }

        private void Sort(DataGridView grid, SortedMode sortedMode)
        {
            try
            {
                if (grid == null || _hostOpenDeal == null)
                {
                    return;
                }

                if (!_hostOpenDeal.Dispatcher.CheckAccess())
                {
                    _hostOpenDeal.Dispatcher.Invoke(new Action<DataGridView, SortedMode>(Sort), grid, sortedMode);
                    return;
                }

                List<DataGridViewRow> rows = new List<DataGridViewRow>();

                if (sortedMode == SortedMode.NumberPositionFromMoreToLess)
                {
                    for (int i = 0; i < grid.Rows.Count; i++)
                    {
                        DataGridViewRow row = grid.Rows[i];
                        int index = 0;

                        while (index < rows.Count && Convert.ToInt32(rows[index].Cells[0].Value.ToString()) >= Convert.ToInt32(row.Cells[0].Value))
                        {
                            index++;
                        }

                        rows.Insert(index, row);
                    }
                }
                else if (sortedMode == SortedMode.NumberPositionFromLessToMore)
                {
                    for (int i = 0; i < grid.Rows.Count; i++)
                    {
                        DataGridViewRow row = grid.Rows[i];
                        int index = 0;

                        while (index < rows.Count && Convert.ToInt32(rows[index].Cells[0].Value.ToString()) <= Convert.ToInt32(row.Cells[0].Value))
                        {
                            index++;
                        }

                        rows.Insert(index, row);
                    }
                }
                else if (sortedMode == SortedMode.OpenTimeFromMoreToLess)
                {
                    for (int i = 0; i < grid.Rows.Count; i++)
                    {
                        DataGridViewRow row = grid.Rows[i];
                        int index = 0;

                        while (index < rows.Count && Convert.ToDateTime(rows[index].Cells[1].Value.ToString()) >= Convert.ToDateTime(row.Cells[1].Value.ToString()))
                        {
                            index++;
                        }

                        rows.Insert(index, row);
                    }
                }
                else if (sortedMode == SortedMode.OpenTimeFromLessToMore)
                {
                    for (int i = 0; i < grid.Rows.Count; i++)
                    {
                        DataGridViewRow row = grid.Rows[i];
                        int index = 0;

                        while (index < rows.Count && Convert.ToDateTime(rows[index].Cells[1].Value.ToString()) <= Convert.ToDateTime(row.Cells[1].Value.ToString()))
                        {
                            index++;
                        }

                        rows.Insert(index, row);
                    }
                }
                else if (sortedMode == SortedMode.CloseTimeFromMoreToLess)
                {
                    for (int i = 0; i < grid.Rows.Count; i++)
                    {
                        DataGridViewRow row = grid.Rows[i];
                        int index = 0;

                        while (index < rows.Count && GetDateTimeFromCell(row.Cells[2]) <= GetDateTimeFromCell(rows[index].Cells[2]))
                        {
                            index++;
                        }

                        rows.Insert(index, row);
                    }
                }
                else if (sortedMode == SortedMode.CloseTimeFromLessToMore)
                {
                    for (int i = 0; i < grid.Rows.Count; i++)
                    {
                        DataGridViewRow row = grid.Rows[i];
                        int index = 0;

                        while (index < rows.Count && GetDateTimeFromCell(rows[index].Cells[2]) <= GetDateTimeFromCell(row.Cells[2]))
                        {
                            index++;
                        }

                        rows.Insert(index, row);
                    }
                }
                else if (sortedMode == SortedMode.SecurityNameFromMoreToLess)
                {
                    for (int i = 0; i < grid.Rows.Count; i++)
                    {
                        DataGridViewRow row = grid.Rows[i];
                        int index = 0;

                        while (index < rows.Count &&
                               String.Compare(rows[index].Cells[3].Value.ToString(),
                                              row.Cells[3].Value.ToString(),
                                              StringComparison.OrdinalIgnoreCase) <= 0)
                        {
                            index++;
                        }

                        rows.Insert(index, row);
                    }
                }
                else if (sortedMode == SortedMode.SecurityNameFromLessToMore)
                {
                    for (int i = 0; i < grid.Rows.Count; i++)
                    {
                        DataGridViewRow row = grid.Rows[i];
                        int index = 0;

                        while (index < rows.Count &&
                               String.Compare(row.Cells[3].Value.ToString(),
                                              rows[index].Cells[3].Value.ToString(),
                                              StringComparison.OrdinalIgnoreCase) <= 0)
                        {
                            index++;
                        }

                        rows.Insert(index, row);
                    }
                }
                else if (sortedMode == SortedMode.BotNameFromMoreToLess)
                {
                    for (int i = 0; i < grid.Rows.Count; i++)
                    {
                        DataGridViewRow row = grid.Rows[i];
                        int index = 0;

                        while (index < rows.Count &&
                               String.Compare(rows[index].Cells[4].Value.ToString(),
                                              row.Cells[4].Value.ToString(),
                                              StringComparison.OrdinalIgnoreCase) <= 0)
                        {
                            index++;
                        }

                        rows.Insert(index, row);
                    }
                }
                else if (sortedMode == SortedMode.BotNameFromLessToMore)
                {
                    for (int i = 0; i < grid.Rows.Count; i++)
                    {
                        DataGridViewRow row = grid.Rows[i];
                        int index = 0;

                        while (index < rows.Count &&
                               String.Compare(row.Cells[4].Value.ToString(),
                                              rows[index].Cells[4].Value.ToString(),
                                              StringComparison.OrdinalIgnoreCase) <= 0)
                        {
                            index++;
                        }

                        rows.Insert(index, row);
                    }
                }

                // saving the current selection so that the table does not jump to the top after redrawing
                // сохраняем текущее выделение, чтобы таблица не прыгала в начало после перерисовки
                int savedNumber = -1;
                int savedScroll = -1;
                int savedColumn = 0;

                try
                {
                    if (grid.CurrentCell != null
                    && grid.CurrentCell.RowIndex >= 0
                    && grid.CurrentCell.RowIndex < grid.Rows.Count)
                    {

                        savedNumber = Convert.ToInt32(grid.Rows[grid.CurrentCell.RowIndex].Cells[0].Value);
                        savedScroll = grid.FirstDisplayedScrollingRowIndex;
                        savedColumn = grid.CurrentCell.ColumnIndex;

                    }
                }
                catch
                {
                    // ignore
                }

                grid.Rows.Clear();
                grid.Rows.AddRange(rows.ToArray());

                // restore selection and scroll position
                // восстанавливаем выделение и позицию скролла
                if (savedNumber != -1)
                {
                    try
                    {
                        for (int i = 0; i < grid.Rows.Count; i++)
                        {

                            if (Convert.ToInt32(grid.Rows[i].Cells[0].Value) == savedNumber)
                            {
                                int col = savedColumn >= 0 && savedColumn < grid.Columns.Count
                                    ? savedColumn
                                    : 0;

                                grid.CurrentCell = grid.Rows[i].Cells[col];

                                if (savedScroll >= 0 && savedScroll < grid.Rows.Count)
                                {
                                    grid.FirstDisplayedScrollingRowIndex = savedScroll;
                                }
                                break;
                            }

                        }
                    }
                    catch
                    {
                        // ignore
                    }
                }
            }
            catch (Exception ex)
            {
                SendNewLogMessage(ex.ToString(), LogMessageType.Error);
            }
        }

        private WindowsFormsHost _hostOpenDeal;

        private WindowsFormsHost _hostCloseDeal;

        private DataGridView _gridOpenDeal;

        private DataGridView _gridCloseDeal;

        public bool CanShowToolStripMenu = true;

        private SortedMode _sortModeOpenPoses;

        private SortedMode _sortModeClosePoses;

        public void StartPaint(WindowsFormsHost dataGridOpenDeal, WindowsFormsHost dataGridCloseDeal)
        {
            _hostCloseDeal = dataGridCloseDeal;
            if (!_hostCloseDeal.Dispatcher.CheckAccess())
            {
                _hostCloseDeal.Dispatcher.Invoke(new Action<WindowsFormsHost, WindowsFormsHost>(StartPaint), dataGridOpenDeal, dataGridCloseDeal);
                return;
            }

            CreateTable();

            if (_positionsToPaint == null)
            {
                _positionsToPaint = new List<Position>();
            }

            for (int i = 0; i < AllPositions.Count; i++)
            {
                _positionsToPaint.Add(AllPositions[i]);
            }

            _hostOpenDeal = dataGridOpenDeal;
            _hostCloseDeal = dataGridCloseDeal;

            _hostCloseDeal.Child = _gridCloseDeal;
            _hostOpenDeal.Child = _gridOpenDeal;
        }

        public void StopPaint()
        {
            try
            {
                if (_hostCloseDeal == null)
                {
                    return;
                }

                if (!_hostCloseDeal.Dispatcher.CheckAccess())
                {
                    _hostCloseDeal.Dispatcher.Invoke(StopPaint);
                    return;
                }

                if (_hostCloseDeal != null)
                {
                    _hostCloseDeal.Child = null;
                    _hostOpenDeal.Child = null;
                    _hostOpenDeal = null;
                    _hostCloseDeal = null;
                }

                _positionsToPaint.Clear();
            }
            catch (Exception error)
            {
                SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        private void PaintPosition(Position position)
        {
            try
            {
                if (_gridOpenDeal == null || _hostOpenDeal == null || _hostCloseDeal == null)
                {
                    return;
                }

                if (!_hostOpenDeal.Dispatcher.CheckAccess())
                {
                    _hostOpenDeal.Dispatcher.Invoke(new Action<Position>(PaintPosition), position);
                    return;
                }

                if (_deals == null || _deals.Count == 0 ||
                    _deals.Find(position1 => position1.Number == position.Number) == null)
                {
                    // The deal has been removed. Need to remove it from everywhere
                    // сделка была удалена. Надо её удалить отовсюду
                    for (int i = 0; i < _gridOpenDeal.Rows.Count; i++)
                    {
                        if ((int)_gridOpenDeal.Rows[i].Cells[0].Value == position.Number)
                        {
                            _gridOpenDeal.Rows.Remove(_gridOpenDeal.Rows[i]);
                            return;
                        }
                    }

                    for (int i = 0; i < _gridCloseDeal.Rows.Count; i++)
                    {
                        if ((int)_gridCloseDeal.Rows[i].Cells[0].Value == position.Number)
                        {
                            _gridCloseDeal.Rows.Remove(_gridCloseDeal.Rows[i]);
                            return;
                        }
                    }
                    return;
                }

                if (position.State == PositionStateType.Done ||
                    position.State == PositionStateType.OpeningFail)
                {
                    // The transaction should be drawn in the table of closed transactions
                    // сделкка должна быть прорисована в таблице закрытых сделок
                    for (int i = 0; i < _gridOpenDeal.Rows.Count; i++)
                    {
                        if ((int)(_gridOpenDeal.Rows[i].Cells[0].Value) == position.Number)
                        {
                            _gridOpenDeal.Rows.Remove(_gridOpenDeal.Rows[i]);
                        }
                    }

                    for (int i = 0; i < _gridCloseDeal.Rows.Count; i++)
                    {
                        if ((int)_gridCloseDeal.Rows[i].Cells[0].Value == position.Number)
                        {
                            TryRePaint(position, _gridCloseDeal.Rows[i]);

                            return;
                        }
                    }
                    _gridCloseDeal.Rows.Insert(0, GetRow(position));
                }
                else
                {
                    //  The transaction should be drawn in the table of Open Transactions
                    // сделкка должна быть прорисована в таблице Открытых сделок

                    for (int i = 0; i < _gridOpenDeal.Rows.Count; i++)
                    {
                        if ((int)_gridOpenDeal.Rows[i].Cells[0].Value == position.Number)
                        {
                            if (position.State == PositionStateType.Deleted)
                            {
                                _gridOpenDeal.Rows.Remove(_gridOpenDeal.Rows[i]);
                                return;
                            }
                            TryRePaint(position, _gridOpenDeal.Rows[i]);

                            return;
                        }
                    }

                    if (position.State != PositionStateType.Deleted)
                    {
                        _gridOpenDeal.Rows.Insert(0, GetRow(position));
                    }
                }
            }
            catch (Exception error)
            {
                SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        private void TryRePaint(Position position, DataGridViewRow nRow)
        {
            if (nRow.Cells[1].Value == null
                || nRow.Cells[1].Value.ToString() != position.TimeCreate.ToString(_currentCulture))// == false) //AVP убрал, потому что  во вкладке все позиции, дату позиции не обновляло
            {
                nRow.Cells[1].Value = position.TimeCreate.ToString(_currentCulture);
            }
            if (position.TimeClose != position.TimeCreate)
            {
                if (nRow.Cells[2].Value == null
                || nRow.Cells[2].Value.ToString() != position.TimeClose.ToString(_currentCulture))// == false) //AVP убрал потому что во вкладке все позиции, дату позиции не обновляло
                {
                    nRow.Cells[2].Value = position.TimeClose.ToString(_currentCulture);
                }
            }

            if (nRow.Cells[6].Value == null
                || nRow.Cells[6].Value.ToString() != position.State.ToString())
            {
                nRow.Cells[6].Value = position.State;
            }

            if (nRow.Cells[7].Value == null
                || nRow.Cells[7].Value.ToString() != position.MaxVolume.ToStringWithNoEndZero())
            {
                nRow.Cells[7].Value = position.MaxVolume.ToStringWithNoEndZero();
            }

            if (nRow.Cells[8].Value == null
                || nRow.Cells[8].Value.ToString() != position.OpenVolume.ToStringWithNoEndZero())
            {
                nRow.Cells[8].Value = position.OpenVolume.ToStringWithNoEndZero();
            }

            if (nRow.Cells[9].Value == null
                || nRow.Cells[9].Value.ToString() != position.WaitVolume.ToStringWithNoEndZero())
            {
                nRow.Cells[9].Value = position.WaitVolume.ToStringWithNoEndZero();
            }

            int decimalsPrice = position.PriceStep.ToStringWithNoEndZero().DecimalsCount();

            decimalsPrice++;

            decimal openPrice = Math.Round(position.EntryPrice, decimalsPrice);

            if (openPrice == 0)
            {
                if (position.OpenOrders != null &&
                    position.OpenOrders.Count != 0 &&
                    position.State != PositionStateType.OpeningFail)
                {
                    openPrice = position.OpenOrders[position.OpenOrders.Count - 1].Price;
                }
            }

            if (nRow.Cells[10].Value == null
                || nRow.Cells[10].Value.ToString() != openPrice.ToStringWithNoEndZero())
            {
                nRow.Cells[10].Value = openPrice.ToStringWithNoEndZero();
            }

            decimal closePrice = Math.Round(position.ClosePrice, decimalsPrice);

            if (closePrice == 0)
            {
                if (position.CloseOrders != null &&
                    position.CloseOrders.Count != 0 &&
                    position.State != PositionStateType.ClosingFail)
                {
                    closePrice = position.ClosePrice;
                }
            }

            if (nRow.Cells[11].Value == null
                || nRow.Cells[11].Value.ToString() != closePrice.ToStringWithNoEndZero())
            {
                nRow.Cells[11].Value = closePrice.ToStringWithNoEndZero();
            }

            decimal profit = Math.Round(position.ProfitPortfolioAbs, decimalsPrice);

            if (nRow.Cells[12].Value == null
                || nRow.Cells[12].Value.ToString() != profit.ToStringWithNoEndZero())
            {
                nRow.Cells[12].Value = profit.ToStringWithNoEndZero();
            }

            decimal stopRedLine = Math.Round(position.StopOrderRedLine, decimalsPrice);

            if (nRow.Cells[13].Value == null ||
                nRow.Cells[13].Value.ToString() != stopRedLine.ToStringWithNoEndZero())
            {
                nRow.Cells[13].Value = stopRedLine.ToStringWithNoEndZero();
            }

            decimal stopPrice = Math.Round(position.StopOrderPrice, decimalsPrice);

            if (nRow.Cells[14].Value == null
                || nRow.Cells[14].Value.ToString() != stopPrice.ToStringWithNoEndZero())
            {
                nRow.Cells[14].Value = stopPrice.ToStringWithNoEndZero();
            }

            decimal profitRedLine = Math.Round(position.ProfitOrderRedLine, decimalsPrice);

            if (nRow.Cells[15].Value == null ||
                 nRow.Cells[15].Value.ToString() != profitRedLine.ToStringWithNoEndZero())
            {
                nRow.Cells[15].Value = profitRedLine.ToStringWithNoEndZero();
            }

            decimal profitPrice = Math.Round(position.ProfitOrderPrice, decimalsPrice);

            if (nRow.Cells[16].Value == null ||
                nRow.Cells[16].Value.ToString() != profitPrice.ToStringWithNoEndZero())
            {
                nRow.Cells[16].Value = profitPrice.ToStringWithNoEndZero();
            }

            if (string.IsNullOrEmpty(position.SignalTypeOpen) == false)
            {
                if (nRow.Cells[17].Value == null
                ||
                nRow.Cells[17].Value.ToString() != position.SignalTypeOpen.ToString())
                {
                    nRow.Cells[17].Value = position.SignalTypeOpen;
                }
            }
            if (string.IsNullOrEmpty(position.SignalTypeClose) == false)
            {
                if (nRow.Cells[18].Value == null ||
                nRow.Cells[18].Value.ToString() != position.SignalTypeClose)
                {
                    nRow.Cells[18].Value = position.SignalTypeClose;
                }
            }
        }

        public void ProcessPosition(Position position)
        {
            if (_startProgram == StartProgram.IsOsOptimizer)
            {
                return;
            }

            if (_positionsToPaint == null)
            {
                return;
            }

            try
            {
                for (int i = 0; i < _positionsToPaint.Count; i++)
                {
                    if (_positionsToPaint[i] == null)
                    {
                        continue;
                    }

                    if (_positionsToPaint[i].Number == position.Number)
                    {
                        _positionsToPaint[i] = position;
                        return;
                    }
                }

                _positionsToPaint.Add(position);

                if (_startProgram == StartProgram.IsTester)
                {
                    if (_positionsToPaint.Count > 200)
                    {
                        _positionsToPaint.RemoveAt(0);
                    }
                }
                else if (_startProgram == StartProgram.IsOsTrader)
                {
                    if (_positionsToPaint.Count > 500)
                    {
                        _positionsToPaint.RemoveAt(0);
                    }
                }
            }
            catch
            {
                // ignore
            }
        }

        private DataGridViewRow GetRow(Position position)
        {
            if (position == null)
            {
                return null;
            }

            try
            {
                DataGridViewRow nRow = new DataGridViewRow();

                nRow.Cells.Add(new DataGridViewTextBoxCell());
                nRow.Cells[0].Value = position.Number;

                nRow.Cells.Add(new DataGridViewTextBoxCell());
                nRow.Cells[1].Value = position.TimeOpen.ToString(_currentCulture);

                nRow.Cells.Add(new DataGridViewTextBoxCell());

                if (position.TimeClose != position.TimeCreate)
                {
                    nRow.Cells[2].Value = position.TimeClose.ToString(_currentCulture);
                }
                else
                {
                    nRow.Cells[2].Value = "";
                }

                nRow.Cells.Add(new DataGridViewTextBoxCell());
                nRow.Cells[3].Value = position.NameBot;

                nRow.Cells.Add(new DataGridViewTextBoxCell());
                nRow.Cells[4].Value = position.SecurityName;

                nRow.Cells.Add(new DataGridViewTextBoxCell());
                nRow.Cells[5].Value = position.Direction;

                nRow.Cells.Add(new DataGridViewTextBoxCell());
                nRow.Cells[6].Value = position.State;

                nRow.Cells.Add(new DataGridViewTextBoxCell());
                nRow.Cells[7].Value = position.MaxVolume.ToStringWithNoEndZero();

                nRow.Cells.Add(new DataGridViewTextBoxCell());
                nRow.Cells[8].Value = position.OpenVolume.ToStringWithNoEndZero();

                nRow.Cells.Add(new DataGridViewTextBoxCell());
                nRow.Cells[9].Value = position.WaitVolume.ToStringWithNoEndZero();

                int decimalsPrice = position.PriceStep.ToStringWithNoEndZero().DecimalsCount();

                decimalsPrice++;

                if (position.EntryPrice != 0)
                {
                    nRow.Cells.Add(new DataGridViewTextBoxCell());
                    nRow.Cells[10].Value = Math.Round(position.EntryPrice, decimalsPrice).ToStringWithNoEndZero();
                }
                else
                {
                    nRow.Cells.Add(new DataGridViewTextBoxCell());
                    if (position.OpenOrders != null &&
                        position.OpenOrders.Count != 0 &&
                        position.State != PositionStateType.OpeningFail)
                    {
                        nRow.Cells[10].Value = Math.Round(position.OpenOrders[position.OpenOrders.Count - 1].Price, decimalsPrice).ToStringWithNoEndZero();
                    }
                }

                if (position.ClosePrice != 0)
                {
                    nRow.Cells.Add(new DataGridViewTextBoxCell());
                    nRow.Cells[11].Value = Math.Round(position.ClosePrice, decimalsPrice).ToStringWithNoEndZero();
                }
                else
                {
                    nRow.Cells.Add(new DataGridViewTextBoxCell());
                    if (position.CloseOrders != null &&
                        position.CloseOrders.Count != 0 &&
                        position.State != PositionStateType.ClosingFail)
                    {
                        nRow.Cells[11].Value = Math.Round(position.CloseOrders[position.CloseOrders.Count - 1].Price, decimalsPrice).ToStringWithNoEndZero();
                    }
                    else
                    {
                        nRow.Cells[11].Value = "0";
                    }
                }

                nRow.Cells.Add(new DataGridViewTextBoxCell());
                nRow.Cells[12].Value = Math.Round(position.ProfitPortfolioAbs, decimalsPrice).ToStringWithNoEndZero();

                nRow.Cells.Add(new DataGridViewTextBoxCell());
                nRow.Cells[13].Value = Math.Round(position.StopOrderRedLine, decimalsPrice).ToStringWithNoEndZero();

                nRow.Cells.Add(new DataGridViewTextBoxCell());
                nRow.Cells[14].Value = Math.Round(position.StopOrderPrice, decimalsPrice).ToStringWithNoEndZero();

                nRow.Cells.Add(new DataGridViewTextBoxCell());
                nRow.Cells[15].Value = Math.Round(position.ProfitOrderRedLine, decimalsPrice).ToStringWithNoEndZero();

                nRow.Cells.Add(new DataGridViewTextBoxCell());
                nRow.Cells[16].Value = Math.Round(position.ProfitOrderPrice, decimalsPrice).ToStringWithNoEndZero();

                nRow.Cells.Add(new DataGridViewTextBoxCell());
                nRow.Cells[17].Value = position.SignalTypeOpen;

                nRow.Cells.Add(new DataGridViewTextBoxCell());
                nRow.Cells[18].Value = position.SignalTypeClose;

                return nRow;
            }
            catch (Exception error)
            {
                SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }
            return null;
        }

        private void _gridOpenDeal_Click(object sender, EventArgs e)
        {
            MouseEventArgs mouse = (MouseEventArgs)e;
            if (mouse.Button != MouseButtons.Right)
            {
                return;
            }

            if (CanShowToolStripMenu == false)
            {
                return;
            }

            try
            {
                ToolStripMenuItem[] items = new ToolStripMenuItem[7];

                items[0] = new ToolStripMenuItem { Text = OsLocalization.Journal.PositionMenuItem1 };
                items[0].Click += PositionCloseAll_Click;

                items[1] = new ToolStripMenuItem { Text = OsLocalization.Journal.PositionMenuItem2 };
                items[1].Click += PositionOpen_Click;

                items[2] = new ToolStripMenuItem { Text = OsLocalization.Journal.PositionMenuItem3 };
                items[2].Click += PositionCloseForNumber_Click;

                items[3] = new ToolStripMenuItem { Text = OsLocalization.Journal.PositionMenuItem14 };
                items[3].Click += PositionAddToSelected_Click;

                items[4] = new ToolStripMenuItem { Text = OsLocalization.Journal.PositionMenuItem5 };
                items[4].Click += PositionNewStop_Click;

                items[5] = new ToolStripMenuItem { Text = OsLocalization.Journal.PositionMenuItem6 };
                items[5].Click += PositionNewProfit_Click;

                items[6] = new ToolStripMenuItem { Text = OsLocalization.Journal.PositionMenuItem7 };
                items[6].Click += PositionClearDelete_Click;

                ContextMenuStrip menu = new ContextMenuStrip(); menu.Items.AddRange(items);

                _gridOpenDeal.ContextMenuStrip = menu;
                _gridOpenDeal.ContextMenuStrip.Show(_gridOpenDeal, new Point(mouse.X, mouse.Y));
            }
            catch (Exception error)
            {
                SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        private void _gridCloseDeal_Click(object sender, EventArgs e)
        {
            try
            {
                MouseEventArgs mouse = (MouseEventArgs)e;
                if (mouse.Button != MouseButtons.Right)
                {
                    return;
                }

                if (CanShowToolStripMenu == false)
                {
                    return;
                }

                ToolStripMenuItem[] items = new ToolStripMenuItem[2];

                items[0] = new ToolStripMenuItem { Text = OsLocalization.Journal.PositionMenuItem12 };
                items[0].Click += ClosedPosesGrid_PositionScrollOnChart_Click;

                items[1] = new ToolStripMenuItem { Text = OsLocalization.Journal.PositionMenuItem9 };
                items[1].Click += ClosedPosesGrid_PositionDelete_Click;

                ContextMenuStrip menu = new ContextMenuStrip(); menu.Items.AddRange(items);

                _gridCloseDeal.ContextMenuStrip = menu;
                _gridCloseDeal.ContextMenuStrip.Show(_gridCloseDeal, new Point(mouse.X, mouse.Y));
            }
            catch (Exception error)
            {
                SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        private void ClosedPosesGrid_PositionScrollOnChart_Click(object sender, EventArgs e)
        {
            try
            {
                int number;
                try
                {
                    number = Convert.ToInt32(_gridCloseDeal.Rows[_gridCloseDeal.CurrentCell.RowIndex].Cells[0].Value);
                }
                catch (Exception)
                {
                    return;
                }

                if (UserSelectActionEvent != null)
                {
                    Position pos = GetPositionForNumber(number);

                    if (pos == null
                        || pos.State == PositionStateType.OpeningFail)
                    {
                        return;
                    }


                    UserSelectActionEvent(pos, SignalType.FindPosition);
                }
            }
            catch (Exception error)
            {
                SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        private void ClosedPosesGrid_PositionDelete_Click(object sender, EventArgs e)
        {
            try
            {
                int number = -1;
                try
                {
                    number = Convert.ToInt32(_gridCloseDeal.Rows[_gridCloseDeal.CurrentCell.RowIndex].Cells[0].Value);
                }
                catch (Exception)
                {
                    return;
                }

                if (number == -1)
                {
                    return;
                }

                AcceptDialogUi ui = new AcceptDialogUi(OsLocalization.Journal.Message3);
                ui.ShowDialog();

                if (ui.UserAcceptAction == false)
                {
                    return;
                }

                if (UserSelectActionEvent != null)
                {
                    UserSelectActionEvent(GetPositionForNumber(number), SignalType.DeletePos);
                }
            }
            catch (Exception error)
            {
                SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        #endregion

        #region Work with context menu

        private void PositionOpen_Click(object sender, EventArgs e)
        {
            try
            {
                if (UserSelectActionEvent != null)
                {
                    UserSelectActionEvent(null, SignalType.OpenNew);
                }
            }
            catch (Exception error)
            {
                SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        private void PositionCloseAll_Click(object sender, EventArgs e)
        {
            try
            {
                if (OpenPositions == null)
                {
                    return;
                }

                AcceptDialogUi ui = new AcceptDialogUi(OsLocalization.Journal.Message5);
                ui.ShowDialog();

                if (ui.UserAcceptAction == false)
                {
                    return;
                }

                if (UserSelectActionEvent != null)
                {
                    UserSelectActionEvent(null, SignalType.CloseAll);
                }
            }
            catch (Exception error)
            {
                SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        private void PositionCloseForNumber_Click(object sender, EventArgs e)
        {
            try
            {
                int number;
                try
                {
                    if (_gridOpenDeal.Rows == null ||
                        _gridOpenDeal.Rows.Count == 0 ||
                        _gridOpenDeal.CurrentCell == null)
                    {
                        return;
                    }
                    number = Convert.ToInt32(_gridOpenDeal.Rows[_gridOpenDeal.CurrentCell.RowIndex].Cells[0].Value);
                }
                catch (Exception)
                {
                    return;
                }


                if (UserSelectActionEvent != null)
                {
                    UserSelectActionEvent(GetPositionForNumber(number), SignalType.CloseOne);
                }
            }
            catch (Exception error)
            {
                SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        private void PositionNewStop_Click(object sender, EventArgs e)
        {
            try
            {
                int number;
                try
                {
                    if (_gridOpenDeal.Rows.Count == 0)
                    {
                        return;
                    }

                    number = Convert.ToInt32(_gridOpenDeal.Rows[_gridOpenDeal.CurrentCell.RowIndex].Cells[0].Value);
                }
                catch (Exception)
                {
                    return;
                }

                if (UserSelectActionEvent != null)
                {
                    UserSelectActionEvent(GetPositionForNumber(number), SignalType.ReloadStop);
                }
            }
            catch (Exception error)
            {
                SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        private void PositionNewProfit_Click(object sender, EventArgs e)
        {
            try
            {
                int number;
                try
                {
                    if (_gridOpenDeal.Rows.Count == 0)
                    {
                        return;
                    }

                    number = Convert.ToInt32(_gridOpenDeal.Rows[_gridOpenDeal.CurrentCell.RowIndex].Cells[0].Value);
                }
                catch (Exception)
                {
                    return;
                }

                if (UserSelectActionEvent != null)
                {
                    UserSelectActionEvent(GetPositionForNumber(number), SignalType.ReloadProfit);
                }
            }
            catch (Exception error)
            {
                SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        private void PositionAddToSelected_Click(object sender, EventArgs e)
        {
            try
            {
                int number;
                try
                {
                    if (_gridOpenDeal.Rows == null ||
                        _gridOpenDeal.Rows.Count == 0 ||
                        _gridOpenDeal.CurrentCell == null)
                    {
                        return;
                    }
                    number = Convert.ToInt32(_gridOpenDeal.Rows[_gridOpenDeal.CurrentCell.RowIndex].Cells[0].Value);
                }
                catch (Exception)
                {
                    return;
                }

                if (UserSelectActionEvent != null)
                {
                    UserSelectActionEvent(GetPositionForNumber(number), SignalType.AddToPosition);
                }
            }
            catch (Exception error)
            {
                SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        private void PositionClearDelete_Click(object sender, EventArgs e)
        {
            try
            {
                AcceptDialogUi ui = new AcceptDialogUi(OsLocalization.Journal.Message3);
                ui.ShowDialog();

                if (ui.UserAcceptAction == false)
                {
                    return;
                }

                int number;
                try
                {
                    if (_gridOpenDeal.Rows.Count == 0)
                    {
                        return;
                    }

                    number = Convert.ToInt32(_gridOpenDeal.Rows[_gridOpenDeal.CurrentCell.RowIndex].Cells[0].Value);
                }
                catch (Exception)
                {
                    return;
                }

                if (UserSelectActionEvent != null)
                {
                    UserSelectActionEvent(GetPositionForNumber(number), SignalType.DeletePos);
                }
            }
            catch (Exception error)
            {
                SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        public event Action<Position, SignalType> UserSelectActionEvent;

        #endregion

        #region Log

        private void SendNewLogMessage(string message, LogMessageType type)
        {
            if (LogMessageEvent != null)
            {
                LogMessageEvent(message, type);
            }
            else if (type == LogMessageType.Error)
            {
                Market.ServerMaster.SendNewLogMessage(message, type);
            }
        }

        public event Action<string, LogMessageType> LogMessageEvent;

        #endregion

        #region Events

        public event Action<Position> PositionStateChangeEvent;

        public event Action<Position> PositionNetVolumeChangeEvent;

        #endregion

        #region Helpers

        private void UpdateGridSortMod(ref DataGridView grid, DataGridViewCellEventArgs e, ref SortedMode sortMode)
        {
            if (grid.Columns[e.ColumnIndex] is DataGridViewButtonColumn)
            {
                string header = grid.Columns[e.ColumnIndex].HeaderText;

                if (header == OsLocalization.Entity.PositionColumn1 || header == OsLocalization.Entity.PositionColumn1 + " ⌃")
                {
                    sortMode = SortedMode.NumberPositionFromMoreToLess;
                    grid.Columns[0].HeaderText = OsLocalization.Entity.PositionColumn1 + " ⌄";

                    grid.Columns[1].HeaderText = OsLocalization.Entity.PositionColumn2;
                    grid.Columns[2].HeaderText = OsLocalization.Entity.PositionColumn3;
                    grid.Columns[3].HeaderText = OsLocalization.Entity.PositionColumn4;
                    grid.Columns[4].HeaderText = OsLocalization.Entity.PositionColumn5;
                }
                else if (header == OsLocalization.Entity.PositionColumn1 + " ⌄")
                {
                    sortMode = SortedMode.NumberPositionFromLessToMore;
                    grid.Columns[0].HeaderText = OsLocalization.Entity.PositionColumn1 + " ⌃";

                    grid.Columns[1].HeaderText = OsLocalization.Entity.PositionColumn2;
                    grid.Columns[2].HeaderText = OsLocalization.Entity.PositionColumn3;
                    grid.Columns[3].HeaderText = OsLocalization.Entity.PositionColumn4;
                    grid.Columns[4].HeaderText = OsLocalization.Entity.PositionColumn5;
                }
                else if (header == OsLocalization.Entity.PositionColumn2 || header == OsLocalization.Entity.PositionColumn2 + " ⌃")
                {
                    sortMode = SortedMode.OpenTimeFromMoreToLess;
                    grid.Columns[1].HeaderText = OsLocalization.Entity.PositionColumn2 + " ⌄";

                    grid.Columns[0].HeaderText = OsLocalization.Entity.PositionColumn1;
                    grid.Columns[2].HeaderText = OsLocalization.Entity.PositionColumn3;
                    grid.Columns[3].HeaderText = OsLocalization.Entity.PositionColumn4;
                    grid.Columns[4].HeaderText = OsLocalization.Entity.PositionColumn5;
                }
                else if (header == OsLocalization.Entity.PositionColumn2 + " ⌄")
                {
                    sortMode = SortedMode.OpenTimeFromLessToMore;
                    grid.Columns[1].HeaderText = OsLocalization.Entity.PositionColumn2 + " ⌃";

                    grid.Columns[0].HeaderText = OsLocalization.Entity.PositionColumn1;
                    grid.Columns[2].HeaderText = OsLocalization.Entity.PositionColumn3;
                    grid.Columns[3].HeaderText = OsLocalization.Entity.PositionColumn4;
                    grid.Columns[4].HeaderText = OsLocalization.Entity.PositionColumn5;
                }
                else if (header == OsLocalization.Entity.PositionColumn3 || header == OsLocalization.Entity.PositionColumn3 + " ⌃")
                {
                    sortMode = SortedMode.CloseTimeFromMoreToLess;
                    grid.Columns[2].HeaderText = OsLocalization.Entity.PositionColumn3 + " ⌄";

                    grid.Columns[0].HeaderText = OsLocalization.Entity.PositionColumn1;
                    grid.Columns[1].HeaderText = OsLocalization.Entity.PositionColumn2;
                    grid.Columns[3].HeaderText = OsLocalization.Entity.PositionColumn4;
                    grid.Columns[4].HeaderText = OsLocalization.Entity.PositionColumn5;
                }
                else if (header == OsLocalization.Entity.PositionColumn3 + " ⌄")
                {
                    sortMode = SortedMode.CloseTimeFromLessToMore;
                    grid.Columns[2].HeaderText = OsLocalization.Entity.PositionColumn3 + " ⌃";

                    grid.Columns[0].HeaderText = OsLocalization.Entity.PositionColumn1;
                    grid.Columns[1].HeaderText = OsLocalization.Entity.PositionColumn2;
                    grid.Columns[3].HeaderText = OsLocalization.Entity.PositionColumn4;
                    grid.Columns[4].HeaderText = OsLocalization.Entity.PositionColumn5;
                }
                else if (header == OsLocalization.Entity.PositionColumn4 || header == OsLocalization.Entity.PositionColumn4 + " ⌃")
                {
                    sortMode = SortedMode.BotNameFromMoreToLess;
                    grid.Columns[3].HeaderText = OsLocalization.Entity.PositionColumn4 + " ⌄";

                    grid.Columns[0].HeaderText = OsLocalization.Entity.PositionColumn1;
                    grid.Columns[1].HeaderText = OsLocalization.Entity.PositionColumn2;
                    grid.Columns[2].HeaderText = OsLocalization.Entity.PositionColumn3;
                    grid.Columns[4].HeaderText = OsLocalization.Entity.PositionColumn5;
                }
                else if (header == OsLocalization.Entity.PositionColumn4 + " ⌄")
                {
                    sortMode = SortedMode.BotNameFromLessToMore;
                    grid.Columns[3].HeaderText = OsLocalization.Entity.PositionColumn4 + " ⌃";

                    grid.Columns[0].HeaderText = OsLocalization.Entity.PositionColumn1;
                    grid.Columns[1].HeaderText = OsLocalization.Entity.PositionColumn2;
                    grid.Columns[2].HeaderText = OsLocalization.Entity.PositionColumn3;
                    grid.Columns[4].HeaderText = OsLocalization.Entity.PositionColumn5;
                }
                else if (header == OsLocalization.Entity.PositionColumn5 || header == OsLocalization.Entity.PositionColumn5 + " ⌃")
                {
                    sortMode = SortedMode.SecurityNameFromMoreToLess;
                    grid.Columns[4].HeaderText = OsLocalization.Entity.PositionColumn5 + " ⌄";

                    grid.Columns[0].HeaderText = OsLocalization.Entity.PositionColumn1;
                    grid.Columns[1].HeaderText = OsLocalization.Entity.PositionColumn2;
                    grid.Columns[2].HeaderText = OsLocalization.Entity.PositionColumn3;
                    grid.Columns[3].HeaderText = OsLocalization.Entity.PositionColumn4;
                }
                else if (header == OsLocalization.Entity.PositionColumn5 + " ⌄")
                {
                    sortMode = SortedMode.SecurityNameFromLessToMore;
                    grid.Columns[4].HeaderText = OsLocalization.Entity.PositionColumn5 + " ⌃";

                    grid.Columns[0].HeaderText = OsLocalization.Entity.PositionColumn1;
                    grid.Columns[1].HeaderText = OsLocalization.Entity.PositionColumn2;
                    grid.Columns[2].HeaderText = OsLocalization.Entity.PositionColumn3;
                    grid.Columns[3].HeaderText = OsLocalization.Entity.PositionColumn4;
                }
            }
        }

        private DateTime GetDateTimeFromCell(DataGridViewCell cell)
        {
            if (cell.Value == null || cell.Value == DBNull.Value)
                return DateTime.MinValue;

            string str = cell.Value.ToString().Trim();

            if (string.IsNullOrEmpty(str))
                return DateTime.MinValue;

            if (DateTime.TryParse(str, out DateTime result))
                return result;

            return DateTime.MinValue;
        }

        public enum SortedMode
        {
            NumberPositionFromMoreToLess,
            NumberPositionFromLessToMore,
            OpenTimeFromMoreToLess,
            OpenTimeFromLessToMore,
            CloseTimeFromMoreToLess,
            CloseTimeFromLessToMore,
            BotNameFromMoreToLess,
            BotNameFromLessToMore,
            SecurityNameFromMoreToLess,
            SecurityNameFromLessToMore
        }

        #endregion
    }
}