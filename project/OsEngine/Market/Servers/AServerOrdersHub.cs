/*
 *Your rights to use the code are governed by this license https://github.com/AlexWan/OsEngine/blob/master/LICENSE
 *Ваши права на использование кода регулируются данной лицензией http://o-s-a.net/doc/license_simple_engine.pdf
*/

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using LiteDB;
using OsEngine.Entity;
using OsEngine.Logging;
using System.Linq;

namespace OsEngine.Market.Servers
{
    public class AServerOrdersHub
    {
        #region Constructor, Settings

        public AServerOrdersHub(AServer server)
        {
            _server = server;

            IServerPermission permission = ServerMaster.GetServerPermission(server.ServerType);

            if (permission == null)
            {
                return;
            }

            if (permission.CanQueryOrdersAfterReconnect == false
                && permission.CanQueryOrderStatus == false)
            {
                return;
            }

            _canQueryOrdersAfterReconnect = permission.CanQueryOrdersAfterReconnect;
            _canQueryOrderStatus = permission.CanQueryOrderStatus;
            _secondsToWaitRequest = permission.WaitTimeSecondsAfterFirstStartToSendOrders;

            if(_secondsToWaitRequest < 15)
            {
                _secondsToWaitRequest = 15;
            }

            Thread worker = new Thread(ThreadWorkerArea);
            worker.Name = "AServerOrdersHubThreadWorker";
            worker.IsBackground = true;
            worker.Start();

        }

        AServer _server;

        bool _canQueryOrdersAfterReconnect;

        bool _canQueryOrderStatus;

        bool _fullLogIsOn = false;

        // Invariant: SaveOrdersInFile is called only from the hub thread (ThreadWorkerArea). If a second caller appears, guard these two fields with a lock.
        DateTime _lastSaveErrorMessageTime;

        int _saveFailuresCount;

        #endregion

        #region Set orders

        public void SetOrderFromOsEngine(Order order)
        {
            if (_canQueryOrderStatus == false)
            {
                return;
            }

            _ordersFromOsEngineQueue.Enqueue(order);

            if (_fullLogIsOn)
            {
                SendLogMessage("New order in OsEngine. NumUser: " + order.NumberUser
                     + " State: " + order.State
                    , LogMessageType.System);
            }
        }

        public void SetOrderFromApi(Order order)
        {
            if (_canQueryOrderStatus == false)
            {
                return;
            }

            _orderFromApiQueue.Enqueue(order);

            if (_fullLogIsOn)
            {
                SendLogMessage("New order in Api. NumUser: " + order.NumberUser
                    + " NumMarket: " + order.NumberMarket
                    + " State: " + order.State
                    , LogMessageType.System);
            }
        }

        public void SetMyTradeFromApi(MyTrade myTrade)
        {
            if (_canQueryOrderStatus == false)
            {
                return;
            }

            _myTradesFromApiQueue.Enqueue(myTrade);

            if (_fullLogIsOn)
            {
                SendLogMessage("New my Trade in Api. Number: " + myTrade.NumberTrade
                    + " Order number: " + myTrade.NumberOrderParent
                    , LogMessageType.System);
            }
        }

        ConcurrentQueue<Order> _ordersFromOsEngineQueue = new ConcurrentQueue<Order>();

        ConcurrentQueue<Order> _orderFromApiQueue = new ConcurrentQueue<Order>();

        ConcurrentQueue<MyTrade> _myTradesFromApiQueue = new ConcurrentQueue<MyTrade>();

        #endregion

        #region Main Thread

        private void ThreadWorkerArea()
        {
            while (true)
            {
                try
                {
                    Thread.Sleep(1000);

                    if (MainWindow.ProccesIsWorked == false)
                    {
                        return;
                    }

                    if(_server.IsDeleted == true)
                    {
                        _server = null;
                        return;
                    }

                    // 1 проверяем не надо ли запросить список активных ордеров после переподключения
                    
                    if(_canQueryOrdersAfterReconnect)
                    {
                        CheckReconnectStatus();
                    }

                    if (_server.ServerStatus == ServerConnectStatus.Disconnect)
                    {
                        continue;
                    }

                    // 2 загружаем ордера внутрь из очередей и из баз. Сохраняем

                    if (_canQueryOrderStatus)
                    {
                        ManageOrders();
                        ManageMyTrades();
                    }
                   
                    // 3 проверка статусов ордеров и трейдов к ним

                    if(_canQueryOrderStatus)
                    {
                        CheckOrdersStatus();
                        CheckMyTradesStatus();
                        CheckTtlExpiredOrders();
                        DrainStatusCheckRequests();
                    }
                }
                catch (Exception e)
                {
                    SendLogMessage(e.ToString(), LogMessageType.Error);
                    Thread.Sleep(5000);
                }
            }
        }

        #endregion

        #region Query orders after reconnect

        private void CheckReconnectStatus()
        {
            if (_server.ServerStatus == ServerConnectStatus.Disconnect)
            {
                _lastDisconnectTime = DateTime.Now;
                _checkOrdersAfterLastConnect = false;
                return;
            }

            if (_checkOrdersAfterLastConnect == true)
            {
                return;
            }

            if(_server.IsReadyToTrade == false)
            {
                return;
            }

            if (_lastDisconnectTime.AddSeconds(_secondsToWaitRequest) < DateTime.Now)
            {
                _checkOrdersAfterLastConnect = true;

                Action handler = GetAllActiveOrdersOnReconnectEvent;
                if (handler != null)
                {
                    handler();

                    if (_fullLogIsOn)
                    {
                        SendLogMessage("Event: GetAllActiveOrdersOnReconnectEvent", LogMessageType.System);
                    }
                }

                if(_canQueryOrderStatus == true)
                {
                    if (_fullLogIsOn)
                    {
                        SendLogMessage("We start requesting the status of our orders at the start. Number of: " + _ordersActive.Count, LogMessageType.System);
                    }

                    for (int i = 0; i < _ordersActive.Count; i++)
                    {
                        if (_ordersActive[i].IsFinallyLost == false
                            && _ordersActive[i].CountTriesToGetOrderStatus < 5)
                        {
                            ActiveStateOrderCheckStatusEvent?.Invoke(_ordersActive[i].Order);
                        }
                    }

                    if (_fullLogIsOn)
                    {
                        SendLogMessage("Completed requesting the status of their orders at the start. ", LogMessageType.System);
                    }
                }
            }
        }

        private DateTime _lastDisconnectTime;

        private int _secondsToWaitRequest;

        private bool _checkOrdersAfterLastConnect = false;

        public event Action GetAllActiveOrdersOnReconnectEvent;

        public void ForceCheckOrdersAfterReconnect()
        {
            _lastDisconnectTime = DateTime.Now;
            _checkOrdersAfterLastConnect = false;
        }

        #endregion

        #region Orders Hub

        private List<OrderToWatch> _ordersActive = new List<OrderToWatch>();

        bool _ordersIsLoaded = false;

        private void ManageOrders()
        {
            if (_ordersIsLoaded == false)
            {
                _ordersIsLoaded = true;
                LoadOrdersFromFile();
            }

            if (_orderFromApiQueue.IsEmpty == false
                || _ordersFromOsEngineQueue.IsEmpty == false)
            {
                GetOrdersFromQueue();
            }

            TryRemoveOrders();
        }

        private void TryRemoveOrders()
        {
            // 1 entries older than the TTL enter status escalation instead of being removed

            bool orderIsDelete = false;

            for (int i = 0; i < _ordersActive.Count; i++)
            {
                Order order = _ordersActive[i].Order;

                if (order.TypeOrder == OrderPriceType.StopLimit
                    || order.TypeOrder == OrderPriceType.StopMarket)
                {
                    continue;
                }

                bool timeIsExpired = (order.TimeCreate != DateTime.MinValue
                        && order.TimeCreate.AddDays(1) < DateTime.Now)
                    || (order.TimeCallBack != DateTime.MinValue
                        && order.TimeCallBack.AddDays(1) < DateTime.Now);

                if (timeIsExpired == false)
                {
                    continue;
                }

                OrderToWatch watch = _ordersActive[i];

                // lost entries are removed in the second loop below
                if (watch.IsFinallyLost)
                {
                    continue;
                }

                // the MinValue timestamp means this process has not flagged the entry yet.
                // After a live API status cleared the flag, TtlNextProbeTime stays set and TTL does not re-trigger in the session.
                if (watch.TtlNextProbeTime == DateTime.MinValue)
                {
                    watch.TtlExpired = true;
                    watch.TtlProbes = 0;
                    watch.TtlNextProbeTime = DateTime.Now;

                    SendLogMessage("TTL expired. NumUser: " + order.NumberUser
                     + " NumMarket: " + order.NumberMarket
                     + " Status: " + order.State
                     + " TimeCreate: " + order.TimeCreate
                     + ". Order state not confirmed by broker, status escalation started"
                     , LogMessageType.Warning);
                }
            }

            // 2 удаляем окончательно потерянные ордера о которых на верх уже выслали сообщение

            for (int i = 0; i < _ordersActive.Count; i++)
            {
                OrderToWatch order = _ordersActive[i];

                if (order.IsFinallyLost)
                {
                    SendLogMessage("Order remove BY FINALLY LOST. NumUser: " + order.Order.NumberUser
                     + " NumMarket: " + order.Order.NumberMarket
                     + " Status: " + order.Order.State
                     , LogMessageType.System);

                    _ordersActive.RemoveAt(i);
                    i--;
                    orderIsDelete = true;
                }
            }

            if(orderIsDelete)
            {
                SaveOrdersInFile();
            }
        }

        private void GetOrdersFromQueue()
        {
            // 1 перегружаем ордера из очередей в соответствующие массивы

            while (_ordersFromOsEngineQueue.IsEmpty == false)
            {
                Order newOpenOrder = null;

                if(_ordersFromOsEngineQueue.TryDequeue(out newOpenOrder))
                {
                    OrderToWatch orderToWatch = new OrderToWatch();
                    orderToWatch.Order = newOpenOrder;

                    _ordersActive.Add(orderToWatch);
                }
            }

            while (_orderFromApiQueue.IsEmpty == false)
            {
                Order newOrder = null;

                if (_orderFromApiQueue.TryDequeue(out newOrder))
                {
                   // 2 перегружаем ордера которые пришли из АПИ в хранилище ордеров которые сгенерировал OsEngine
                    TrySetOrderInHub(newOrder);
                    TrySetOrderInOrdersWithVolume(newOrder);
                }
            }

            // 3 сохраняем

            SaveOrdersInFile();
        }

        private void TrySetOrderInHub(Order orderFromApi)
        {
            // удаляем всё что исполнилось или отменено или ошибочно

            for (int i = 0;i < _ordersActive.Count;i++)
            {
                Order curOrderFromOsEngine = _ordersActive[i].Order;

                if(orderFromApi.NumberUser != curOrderFromOsEngine.NumberUser)
                {
                    continue;
                }

                if(orderFromApi.State == OrderStateType.Active
                    || orderFromApi.State == OrderStateType.Partial
                    || orderFromApi.State == OrderStateType.Pending)
                {
                    
                    _ordersActive[i].Order = orderFromApi;
                    _ordersActive[i].CountEventsFromApi++;
                    // a live broker status outranks the local TTL suspicion
                    _ordersActive[i].TtlExpired = false;

                    if (_fullLogIsOn)
                    {
                        SendLogMessage("New order alive status. NumUser: " + orderFromApi.NumberUser
                           + " NumMarket: " + orderFromApi.NumberMarket
                           + " Status: " + orderFromApi.State, LogMessageType.System);
                    }

                    break;
                }
                else if(orderFromApi.State == OrderStateType.Cancel 
                    || orderFromApi.State == OrderStateType.Fail
                    || orderFromApi.State == OrderStateType.Done
                    || orderFromApi.State == OrderStateType.LostAfterActive)
                {
                    _ordersActive.RemoveAt(i);

                    if (_fullLogIsOn)
                    {
                        SendLogMessage("New order dead status. NumUser: " + orderFromApi.NumberUser
                             + " NumMarket: " + orderFromApi.NumberMarket
                             + " Status: " + orderFromApi.State, LogMessageType.System);
                    }

                    break;
                }
                else
                {
                    SendLogMessage(
                        "Error status. State: " + orderFromApi.State 
                        + " NumUser: " + orderFromApi.NumberUser
                         + " NumMarket: " + orderFromApi.NumberMarket
                         + " Connection: " + orderFromApi.ServerType
                        , LogMessageType.Error);
                }
            }
        }

        private void LoadOrdersFromFile()
        {
            string dbPath = "";

            try
            {
                string dir = EnginePaths.Get(@"DataBases");

                if (Directory.Exists(dir) == false)
                {
                    Directory.CreateDirectory(dir);
                }

                dbPath = Path.Combine(dir, _server.ServerNameUnique + "_active_orders.db");

                using (LiteDatabase db = new LiteDatabase(dbPath))
                {
                    var collection = db.GetCollection<OrderToSave>("orders");

                    List<OrderToSave> col = collection.FindAll().ToList();

                    for (int i = 0; i < col.Count; i++)
                    {
                        OrderToSave curOrdInBd = col[i];

                        // one damaged record must not drop the rest of the journal
                        try
                        {
                            string orderInString = curOrdInBd.SaveString;

                            if (string.IsNullOrEmpty(orderInString) == false)
                            {
                                Order newOrder = new Order();
                                newOrder.SetOrderFromString(orderInString);

                                if (newOrder.State == OrderStateType.Fail
                                    || newOrder.State == OrderStateType.Cancel
                                    || newOrder.State == OrderStateType.Done
                                    || newOrder.State == OrderStateType.LostAfterActive)
                                {
                                    if (_fullLogIsOn)
                                    {
                                        SendLogMessage("Bad State order LOAD. Ignore. NumUser: " + newOrder.NumberUser
                                            + " NumMarket: " + newOrder.NumberMarket
                                            + " Status: " + newOrder.State, LogMessageType.System);
                                    }
                                    continue;
                                }
                                OrderToWatch orderToWatch = new OrderToWatch();
                                orderToWatch.Order = newOrder;

                                _ordersActive.Add(orderToWatch);

                                if (_fullLogIsOn)
                                {
                                    SendLogMessage("New alive order LOAD. NumUser: " + newOrder.NumberUser
                                        + " NumMarket: " + newOrder.NumberMarket
                                        + " Status: " + newOrder.State, LogMessageType.System);
                                }
                            }
                        }
                        catch (Exception e)
                        {
                            string badData = "";
                            int badNumUser = 0;
                            if (curOrdInBd != null)
                            {
                                badNumUser = curOrdInBd.NumberUser;
                                badData = curOrdInBd.SaveString;
                            }
                            if (badData == null)
                            {
                                badData = "";
                            }
                            else if (badData.Length > 200)
                            {
                                badData = badData.Substring(0, 200);
                            }

                            SendLogMessage("Bad order record in journal. Skip. Index: " + i
                                + " NumUser: " + badNumUser
                                + " Data: " + badData
                                + " " + e.ToString(), LogMessageType.Error);
                        }
                    }
                }
            }
            catch (LiteDB.LiteException liteEx)
            {
                SendLogMessage("Active orders DB corrupted. Recreating empty. " + liteEx.Message, LogMessageType.Error);
                RecoverCorruptedOrdersDb(dbPath);
            }
            catch (Exception e)
            {
                SendLogMessage(e.ToString(), LogMessageType.Error);
            }
        }

        private void SaveOrdersInFile()
        {
            string dbPath = "";

            try
            {
                string dir = EnginePaths.Get(@"DataBases");

                if (Directory.Exists(dir) == false)
                {
                    Directory.CreateDirectory(dir);
                }

                dbPath = Path.Combine(dir, _server.ServerNameUnique + "_active_orders.db");

                using (LiteDatabase db = new LiteDatabase(dbPath))
                {
                    var collection = db.GetCollection<OrderToSave>("orders");

                    List<OrderToSave> col = collection.FindAll().ToList();

                    // 1 вставляем в базу ордера которые сейчас есть в массиве активных ордеров

                    for (int i = 0; i < _ordersActive.Count; i++)
                    {
                        OrderToSave orderToSave = new OrderToSave();
                        orderToSave.NumberId = i;
                        orderToSave.NumberMarket = _ordersActive[i].Order.NumberMarket;
                        orderToSave.NumberUser = _ordersActive[i].Order.NumberUser;
                        orderToSave.SaveString = _ordersActive[i].Order.GetStringForSave().ToString();

                        bool isInArray = false;

                        for (int j = 0; j < col.Count; j++)
                        {
                            OrderToSave curOrd = col[j];

                            if (curOrd.NumberUser != 0 &&
                                orderToSave.NumberUser != 0
                                && curOrd.NumberUser == orderToSave.NumberUser)
                            {
                                col[j] = orderToSave;
                                isInArray = true;
                                break;
                            }

                            if (string.IsNullOrEmpty(curOrd.NumberMarket) == false
                                && string.IsNullOrEmpty(orderToSave.NumberMarket) == false
                                && curOrd.NumberMarket == orderToSave.NumberMarket)
                            {
                                col[j] = orderToSave;
                                isInArray = true;
                                break;
                            }
                        }

                        if (isInArray == false)
                        {
                            col.Add(orderToSave);
                        }
                    }

                    // 2 удаляем лишние ордера из базы

                    for (int i = 0; i < col.Count; i++)
                    {
                        OrderToSave curOrdInBd = col[i];

                        bool isInArray = false;

                        for (int j = 0; j < _ordersActive.Count; j++)
                        {
                            OrderToWatch order = _ordersActive[j];

                            if (order.Order.NumberUser != 0 &&
                                curOrdInBd.NumberUser != 0 &&
                                order.Order.NumberUser == curOrdInBd.NumberUser)
                            {
                                isInArray = true;
                                break;
                            }
                            if (string.IsNullOrEmpty(order.Order.NumberMarket) == false &&
                                string.IsNullOrEmpty(curOrdInBd.NumberMarket) == false &&
                                order.Order.NumberMarket == curOrdInBd.NumberMarket)
                            {
                                isInArray = true;
                                break;
                            }
                        }

                        if (isInArray == false)
                        {
                            col.RemoveAt(i);
                            i--;
                        }
                    }

                    collection.DeleteAll();

                    for (int i = 0; i < col.Count; i++)
                    {
                        collection.Insert(i, col[i]);
                    }

                    if (col.Count > 0)
                    {
                        collection.EnsureIndex(x => x.NumberId);
                    }

                    db.Commit();
                }

                if (_saveFailuresCount > 0)
                {
                    SendLogMessage("SaveOrdersInFile restored. Saved after " + _saveFailuresCount + " failures", LogMessageType.System);
                    _saveFailuresCount = 0;
                    _lastSaveErrorMessageTime = DateTime.MinValue;
                }
            }
            catch (LiteDB.LiteException liteEx)
            {
                // throttled: вызывается из потока хаба каждый тик
                if (_lastSaveErrorMessageTime == DateTime.MinValue
                    || (DateTime.Now - _lastSaveErrorMessageTime).TotalSeconds >= 60)
                {
                    _lastSaveErrorMessageTime = DateTime.Now;
                    SendLogMessage("Active orders DB corrupted. Recreating empty. " + liteEx.Message, LogMessageType.Error);
                }

                RecoverCorruptedOrdersDb(dbPath);
            }
            catch (Exception e)
            {
                _saveFailuresCount++;

                // throttled: the method is called from the hub thread on every tick
                if (_lastSaveErrorMessageTime == DateTime.MinValue
                    || (DateTime.Now - _lastSaveErrorMessageTime).TotalSeconds >= 60)
                {
                    _lastSaveErrorMessageTime = DateTime.Now;
                    SendLogMessage("SaveOrdersInFile error. Active orders are not saved. " + e, LogMessageType.Error);
                }
            }
        }

        // при повреждении базы активных ордеров (LiteDB) — отодвигаем файлы db и WAL в сторону,
        // при следующем обращении LiteDatabase создаст чистую пару
        private void RecoverCorruptedOrdersDb(string dbPath)
        {
            try
            {
                if (string.IsNullOrEmpty(dbPath)
                    || File.Exists(dbPath) == false)
                {
                    return;
                }

                string corruptSuffix = ".corrupt-" + DateTime.Now.ToString("yyyyMMdd-HHmmss");
                string corruptPath = dbPath + corruptSuffix;

                File.Move(dbPath, corruptPath);

                SendLogMessage("Corrupted active orders DB moved to: " + corruptPath, LogMessageType.System);

                string logPath = Path.Combine(Path.GetDirectoryName(dbPath),
                    Path.GetFileNameWithoutExtension(dbPath) + "-log.db");

                if (File.Exists(logPath))
                {
                    string corruptLogPath = logPath + corruptSuffix;

                    File.Move(logPath, corruptLogPath);

                    SendLogMessage("Corrupted active orders DB log moved to: " + corruptLogPath, LogMessageType.System);
                }
            }
            catch (Exception e)
            {
                SendLogMessage(e.ToString(), LogMessageType.Error);
            }
        }

        #endregion

        #region Query order status

        // TTL entries are still probed by the plain loop. The ladder bounds the wait when the broker never confirms.
        private void CheckTtlExpiredOrders()
        {
            if (_server == null
                || _server.ServerStatus != ServerConnectStatus.Connect)
            {
                return;
            }

            int[] backoffSeconds = new int[] { 5, 5, 10, 15, 20 };

            for (int i = 0; i < _ordersActive.Count; i++)
            {
                OrderToWatch order = _ordersActive[i];

                if (order.TtlExpired == false
                    || order.IsFinallyLost
                    || order.TtlNextProbeTime > DateTime.Now)
                {
                    continue;
                }

                order.TtlProbes++;

                int gapIndex = order.TtlProbes - 1;

                if (gapIndex >= backoffSeconds.Length)
                {
                    gapIndex = backoffSeconds.Length - 1;
                }

                order.TtlNextProbeTime = DateTime.Now.AddSeconds(backoffSeconds[gapIndex]);

                ActiveStateOrderCheckStatusEvent?.Invoke(order.Order);

                if (order.TtlProbes >= 5)
                {
                    order.IsFinallyLost = true;
                    order.Order.State = OrderStateType.LostAfterActive; // the robot must not keep a stale Active

                    SendLogMessage("TTL escalation finally lost. NumUser: " + order.Order.NumberUser
                        + " NumMarket: " + order.Order.NumberMarket
                        + ". Five status probes after TTL, broker never confirmed the order"
                        , LogMessageType.Error);

                    LostOrderEvent?.Invoke(order.Order);
                }
            }
        }

        // Status re-check runs on this thread. The grid thread only enqueues.
        private void DrainStatusCheckRequests()
        {
            if (_server == null
                || _server.ServerStatus != ServerConnectStatus.Connect)
            {
                return;
            }

            for (int i = 0; i < 20; i++)
            {
                Order order;

                if (_statusCheckRequests.TryDequeue(out order) == false)
                {
                    break;
                }

                ActiveStateOrderCheckStatusEvent?.Invoke(order);
            }
        }

        ConcurrentQueue<Order> _statusCheckRequests = new ConcurrentQueue<Order>();

        public void RequestOrderStatusCheck(Order order)
        {
            if (_canQueryOrderStatus == false
                || order == null)
            {
                return;
            }

            _statusCheckRequests.Enqueue(order);
        }

        private void CheckOrdersStatus()
        {
            if (_server.ServerStatus != ServerConnectStatus.Connect)
            {
                return;
            }

            for (int i = 0;i < _ordersActive.Count;i++)
            {
                CheckOrderState(_ordersActive[i]);
            }
        }

        private void CheckOrderState(OrderToWatch order)
        {
            if(order.IsFinallyLost)
            {
                return;
            }

            if(order.CountTriesToGetOrderStatus >= 5)
            {
                order.IsFinallyLost = true;
                order.Order.State = OrderStateType.LostAfterActive; // BUG-0123: робот не должен оставаться с залипшей Active

                    LostOrderEvent?.Invoke(order.Order);
            }

            if (order.LastTryGetStatusTime == DateTime.MinValue)
            {
                order.LastTryGetStatusTime = DateTime.Now;
            }

            if(order.Order.TypeOrder == OrderPriceType.Market)
            {
                CheckMarketOrder(order);
            }
            else if (order.Order.TypeOrder == OrderPriceType.Limit
                || order.Order.TypeOrder == OrderPriceType.StopLimit
                || order.Order.TypeOrder == OrderPriceType.StopMarket)
            {
                CheckLimitOrder(order);
            }
        }

        private void CheckMarketOrder(OrderToWatch order)
        {
            if(order.CountEventsFromApi == 0
                && order.CountTriesToGetOrderStatus == 0
                && order.LastTryGetStatusTime.AddSeconds(5) < DateTime.Now)
            { // не пришло ни одного отклика от АПИ. Запрашиваем статус ордера в первый раз

                if (_fullLogIsOn)
                {
                    SendLogMessage("Ask order status. Market. No response from API after 5 sec NumUser: " + order.Order.NumberUser
                        + " NumMarket: " + order.Order.NumberMarket
                        + " Status: " + order.Order.State
                        + " Try: " + order.CountTriesToGetOrderStatus
                        , LogMessageType.System);
                }

                order.CountTriesToGetOrderStatus++;
                ActiveStateOrderCheckStatusEvent?.Invoke(order.Order);
                order.LastTryGetStatusTime = DateTime.Now;

                return;
            }

            if (order.Order.State == OrderStateType.None
                 && order.CountTriesToGetOrderStatus > 0
                 && order.LastTryGetStatusTime.AddSeconds(5 * order.CountTriesToGetOrderStatus) < DateTime.Now)
            { // не пришёл статус Activ. Всё ещё NONE
              // периоды запросов: через 5 сек. через 5 сек. через 10 сек. через 15 сек. через 20 сек. Всё.

                if (_fullLogIsOn)
                {
                    SendLogMessage("Ask order status. Market. No response from API. sec NumUser: " + order.Order.NumberUser
                        + " NumMarket: " + order.Order.NumberMarket
                        + " Status: " + order.Order.State
                        + " Try: " + order.CountTriesToGetOrderStatus
                        , LogMessageType.System);
                }

                order.CountTriesToGetOrderStatus++;
                ActiveStateOrderCheckStatusEvent?.Invoke(order.Order);
                order.LastTryGetStatusTime = DateTime.Now;
                return;
            }
        }

        private void CheckLimitOrder(OrderToWatch order)
        {
            if (order.CountEventsFromApi == 0
               && order.CountTriesToGetOrderStatus == 0
               && order.LastTryGetStatusTime.AddSeconds(5) < DateTime.Now)
            { // не пришло ни одного отклика от АПИ. Запрашиваем статус ордера в первый раз

                if (_fullLogIsOn)
                {
                    SendLogMessage("Ask order status. Limit. No response from API after 5 sec NumUser: " + order.Order.NumberUser
                        + " NumMarket: " + order.Order.NumberMarket
                        + " Status: " + order.Order.State
                        + " Try: " + order.CountTriesToGetOrderStatus
                        , LogMessageType.System);
                }

                order.CountTriesToGetOrderStatus++;
                ActiveStateOrderCheckStatusEvent?.Invoke(order.Order);
                order.LastTryGetStatusTime = DateTime.Now;

                return;
            }

            if (order.Order.State == OrderStateType.None
                && order.CountTriesToGetOrderStatus > 0
                && order.LastTryGetStatusTime.AddSeconds(5 * order.CountTriesToGetOrderStatus) < DateTime.Now)
            {   // не пришёл статус Activ. Всё ещё NONE
                // периоды запросов: через 5 сек. через 5 сек. через 10 сек. через 15 сек. через 20 сек. Всё.

                if (_fullLogIsOn)
                {
                    SendLogMessage("Ask order status. Limit. No response from API. sec NumUser: " + order.Order.NumberUser
                        + " NumMarket: " + order.Order.NumberMarket
                        + " Status: " + order.Order.State
                        + " Try: " + order.CountTriesToGetOrderStatus
                        , LogMessageType.System);
                }

                order.CountTriesToGetOrderStatus++;
                ActiveStateOrderCheckStatusEvent?.Invoke(order.Order);
                order.LastTryGetStatusTime = DateTime.Now;

                return;
            }

            if (order.LastTryGetStatusTime.AddSeconds(300) < DateTime.Now)
            {   // статусы лимиток дополнительно проверяем раз в 5ть минут. 

                if (_fullLogIsOn)
                {
                    SendLogMessage("Ask order status. Limit. Standart ask in five minutes. NumUser: " + order.Order.NumberUser
                        + " NumMarket: " + order.Order.NumberMarket
                        + " Status: " + order.Order.State
                        , LogMessageType.System);
                }

                ActiveStateOrderCheckStatusEvent?.Invoke(order.Order);
                order.LastTryGetStatusTime = DateTime.Now;
                return;
            }
        }

        public event Action<Order> ActiveStateOrderCheckStatusEvent;

        public event Action<Order> LostOrderEvent;

        #endregion

        #region Query MyTrades to execute orders

        private List<OrderToWatch> _ordersWithVolume = new List<OrderToWatch>();

        private List<MyTrade> _myTrades = new List<MyTrade>();

        private void TrySetOrderInOrdersWithVolume(Order orderFromApi)
        {
            if(orderFromApi == null)
            {
                return;
            }

            if(orderFromApi.State != OrderStateType.Partial
                && orderFromApi.State != OrderStateType.Done)
            {
                return;
            }

            bool isInArray = false;

            for (int i = 0; i < _ordersWithVolume.Count; i++)
            {
                if (_ordersWithVolume[i].Order.NumberMarket == orderFromApi.NumberMarket)
                {
                    isInArray = true;
                    _ordersWithVolume[i].Order = orderFromApi;
                }
            }

            if(isInArray == false)
            {
                OrderToWatch newOrder = new OrderToWatch();
                newOrder.Order = orderFromApi;

                _ordersWithVolume.Add(newOrder);

                if (_fullLogIsOn)
                {
                    SendLogMessage("New order have volume.: "
                        + " NumMarket: " + orderFromApi.NumberMarket
                        + " Status: " + orderFromApi.State
                        + " Volume: " + orderFromApi.VolumeExecute
                        , LogMessageType.System);
                }
            }
        }

        private void ManageMyTrades()
        {
            while (_myTradesFromApiQueue.Count > 0)
            {
                MyTrade newMyTrade = null;

                if (_myTradesFromApiQueue.TryDequeue(out newMyTrade))
                {
                    bool isInArray = false;

                    for (int i = 0; i < _myTrades.Count; i++)
                    {
                        if (_myTrades[i].NumberTrade == newMyTrade.NumberTrade)
                        {
                            isInArray = true;
                        }
                    }

                    if(isInArray == false)
                    {
                        if (_fullLogIsOn)
                        {
                            SendLogMessage("New MyTrade"
                                + " NumMarket: " + newMyTrade.NumberTrade
                                + " NumOrder: " + newMyTrade.NumberOrderParent
                                , LogMessageType.System);
                        }

                        _myTrades.Add(newMyTrade);
                    }
                    
                    if(_myTrades.Count > 500)
                    {
                        _myTrades.RemoveAt(0);
                    }
                }
            }
        }

        private void CheckMyTradesStatus()
        {
            for(int i = 0;i < _ordersWithVolume.Count;i++)
            {
                OrderToWatch order = _ordersWithVolume[i];

                if (order.IsFinallyLost)
                {
                    continue;
                }

                if (order.CountTriesToGetOrderStatus >= 5)
                {
                    order.IsFinallyLost = true;

                        LostMyTradesEvent?.Invoke(order.Order);
                }

                if (order.LastTryGetStatusTime == DateTime.MinValue)
                {
                    order.LastTryGetStatusTime = DateTime.Now;
                }

                decimal volumeInMyTrades 
                    = GetVolumeToTradeNumInMyTradesArray(order.Order.NumberMarket);

                if((order.Order.State == OrderStateType.Partial
                    || order.Order.State == OrderStateType.Done)
                    && volumeInMyTrades == 0 
                    && order.LastTryGetStatusTime.AddSeconds(5 * order.CountTriesToGetOrderStatus) < DateTime.Now)
                { // проблема 1. Ордер частично исполнен по статусу, но трейдов нет вообще

                    if (_fullLogIsOn)
                    {
                        SendLogMessage("Error. No MyTrades by order." 
                            + " Order NumMarket: " + order.Order.NumberMarket
                            + " Status: " + order.Order.State
                            + " Try: " + order.CountTriesToGetOrderStatus
                            , LogMessageType.System);
                    }

                    order.CountTriesToGetOrderStatus++;
                    ActiveStateOrderCheckStatusEvent?.Invoke(order.Order);
                    order.LastTryGetStatusTime = DateTime.Now;

                }
                else if(order.Order.State == OrderStateType.Done
                    && volumeInMyTrades < order.Order.VolumeExecute
                    && order.LastTryGetStatusTime.AddSeconds(5 * order.CountTriesToGetOrderStatus) < DateTime.Now)
                {// проблема 2. Объёмов меньше чем заявлено в исполненном ордере

                    if (_fullLogIsOn)
                    {
                        SendLogMessage("Error in MyTrades volume to order." 
                            + " Order NumMarket: " + order.Order.NumberMarket
                            + " Status: " + order.Order.State
                            + " Try: " + order.CountTriesToGetOrderStatus
                            + " VolumeInMyTrades: " + volumeInMyTrades
                            , LogMessageType.System);
                    }

                    order.CountTriesToGetOrderStatus++;
                    ActiveStateOrderCheckStatusEvent?.Invoke(order.Order);
                    order.LastTryGetStatusTime = DateTime.Now;
                }
                else if((order.Order.State == OrderStateType.Cancel
                    || order.Order.State == OrderStateType.Done)
                    && volumeInMyTrades != 0
                    && volumeInMyTrades == order.Order.VolumeExecute)
                {
                    if (_fullLogIsOn)
                    {
                        SendLogMessage("Success. MyTrades volume to order."
                            + " Order NumMarket: " + order.Order.NumberMarket
                            + " Status: " + order.Order.State
                            + " Try: " + order.CountTriesToGetOrderStatus
                            + " VolumeInMyTrades: " + volumeInMyTrades
                            + " VolumeInOrder: " + order.Order.VolumeExecute
                            , LogMessageType.System);
                    }

                    RemoveTradesByOrder(order.Order.NumberMarket);
                    _ordersWithVolume.RemoveAt(i);
                    return;
                }
            }
        }

        private decimal GetVolumeToTradeNumInMyTradesArray(string orderNum)
        {
            decimal result = 0;

            for(int i = 0;i < _myTrades.Count;i++)
            {
                MyTrade trade = _myTrades[i];

                if(trade.NumberOrderParent == orderNum)
                {
                    result += trade.Volume;
                }
            }

            return result;
        }

        private void RemoveTradesByOrder(string orderNum)
        {
            for (int i = 0; i < _myTrades.Count; i++)
            {
                MyTrade trade = _myTrades[i];

                if (trade.NumberOrderParent == orderNum)
                {
                    _myTrades.RemoveAt(i);
                    i--;
                }
            }
        }

        public event Action<Order> LostMyTradesEvent;

        #endregion

        #region Log

        /// <summary>
        /// add a new message in the log
        /// </summary>
        private void SendLogMessage(string message, LogMessageType type)
        {
            LogMessageEvent?.Invoke("AServerOrderHub: " + message, type);
        }

        /// <summary>
        /// outgoing messages for the log event
        /// </summary>
        public event Action<string, LogMessageType> LogMessageEvent;

        #endregion
    }

    public class OrderToWatch
    {
        public Order Order;

        public int CountTriesToGetOrderStatus;

        public int CountEventsFromApi;

        public bool IsFinallyLost;

        public DateTime LastTryGetStatusTime;

        // Runtime-only fields: the orders journal format is frozen, a restart re-arms escalation.
        public bool TtlExpired;

        public int TtlProbes;

        public DateTime TtlNextProbeTime;

    }

    public class OrderToSave
    {
        public int NumberId { get; set; }

        public int NumberUser { get; set; }

        public string NumberMarket { get; set; }

        public string SaveString { get; set; }
    }
}