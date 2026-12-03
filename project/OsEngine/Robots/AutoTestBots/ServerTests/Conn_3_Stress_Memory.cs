using OsEngine.Entity;
using OsEngine.Market.Servers;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;

namespace OsEngine.Robots.AutoTestBots.ServerTests
{
    public class Conn_3_Stress_Memory : AServerTester
    {
        public string SecClass = "Futures";

        public override void Process()
        {
            AServer myServer = Server;

            myServer.ConnectStatusChangeEvent += MyServer_ConnectStatusChangeEvent;

            myServer.LogMessageEvent += MyServer_LogMessageEvent;

            // bug-0281: отписка от всех подписок в finally — обработчики не утекают
            // в переиспользуемый инстанс AServer между тестами

            try
            {
                if (myServer.ServerStatus == ServerConnectStatus.Disconnect)
                {
                    myServer.StartServer();
                }
                else if (myServer.ServerStatus == ServerConnectStatus.Connect)
                {
                    myServer.StopServer();
                    WaitStatusChange(myServer, ServerConnectStatus.Connect, StatusChangeTimeoutMs);
                    myServer.StartServer();
                }

                DateTime endWaitTime = DateTime.Now.AddMinutes(2);

                while (_startSubscribe == false)
                {
                    if (endWaitTime < DateTime.Now)
                    {
                        break;
                    }

                    Thread.Sleep(50);
                }

                if (_startSubscribe == false)
                {
                    this.SetNewError(
                      "Error 1. ServerStatus don`t be Connect by the 2 minutes ");
                    TestEnded();
                    return;
                }

                Test();
                TestEnded();
            }
            finally
            {
                myServer.ConnectStatusChangeEvent -= MyServer_ConnectStatusChangeEvent;
                myServer.LogMessageEvent -= MyServer_LogMessageEvent;
            }
        }

        private const int StatusChangeTimeoutMs = 30000;

        private static void WaitStatusChange(AServer myServer, ServerConnectStatus previousStatus, int timeoutMs)
        {
            int waited = 0;
            while (myServer.ServerStatus == previousStatus && waited < timeoutMs)
            {
                Thread.Sleep(250);
                waited += 250;
            }
        }

        private static void WaitConnectWithSecurities(AServer myServer, int timeoutMs)
        {
            int waited = 0;
            while (waited < timeoutMs &&
                (myServer.ServerStatus != ServerConnectStatus.Connect ||
                 myServer.Securities.Count == 0))
            {
                Thread.Sleep(250);
                waited += 250;
            }
        }

        private void MyServer_LogMessageEvent(string arg1, Logging.LogMessageType arg2)
        {
            if (arg2 != Logging.LogMessageType.Error)
            {
                return;
            }

            // bug-0281: серверная Error считается только впервые наблюдавшейся
            // в окне этого теста; остаток прошлого теста глушит гейт ([Isolation] пишет сам)

            if (!ShouldCountServerError(arg1, out _))
            {
                return;
            }

            this.SetNewError("Error 2. Error in Server: " + arg1);
        }

        private void Test()
        {
            try
            {
                TestBody();
            }
            finally
            {
                // bug-0734: уборка серий в finally — досрочные выходы по Error 1/3/4/5
                // оставляли серии живыми в переиспользуемом инстансе сервера (pollution
                // последующих тестов); StartThisSecurity регистрирует серии в
                // ServerCandleStorage, хранилище живёт до дизпоуза инстанса AServer

                StopSubscribedSeries();
            }
        }

        private void TestBody()
        {
            Thread.Sleep(10000);

            // bug-0734: база мерится той же метрикой, что и итерации (кучка после full GC);
            // PrivateMemorySize64 — high-water маркер процесса, по нему Error 2 ловил
            // разовый пик и FAIL-ил все итерации; справочно он остаётся в SERVICE INFO
            // bug-0734 (G4): база не до подписки — первая подписка 30 серий грузит историю
            // в кучу, над пустой базой прирост давал >20% и ложный Error 2 на первой же
            // итерации.
            // Base is captured after the heap settles, not on the first post-subscribe sample

            long startMemory = 0;

            List<long> memoryList = new List<long>();

            ServerConnectStatus _lastStatus = ServerConnectStatus.Disconnect;

            AServer myServer = Server;

            for (int i = 0; i < 10; i++)
            {
                Thread.Sleep(1000);

                if (i != 0 && _lastStatus == myServer.ServerStatus)
                {
                    this.SetNewError(
                        "Error 1. ServerStatus don`t change after 10 seconds before it`s start or stop. Iteration: " + i);
                    return;
                }

                if (myServer.ServerStatus == ServerConnectStatus.Disconnect)
                {
                    _lastStatus = ServerConnectStatus.Disconnect;
                    myServer.StartServer();
                    WaitConnectWithSecurities(myServer, StatusChangeTimeoutMs);
                    if (SubscribeFirst30Securities())
                    {
                        long curMemory = GetMeasuredMemory();

                        if (startMemory == 0)
                        {
                            // Settling waits for the async history load before the memory base is captured
                            curMemory = WaitHeapSettled();

                            if (_settleWindowExpired)
                            {
                                this.SetNewServiceInfo("Memory base settle window expired");
                            }

                            startMemory = curMemory;
                            this.SetNewServiceInfo("Memory on start: " + startMemory);
                            this.SetNewServiceInfo("Private memory on start: " + System.Diagnostics.Process.GetCurrentProcess().PrivateMemorySize64);
                        }

                        memoryList.Add(curMemory);
                        this.SetNewServiceInfo("Iteration " + i + " Memory: " + curMemory);
                        this.SetNewServiceInfo("Iteration " + i + " Private memory: " + System.Diagnostics.Process.GetCurrentProcess().PrivateMemorySize64);
                    }
                    else
                    {
                        return;
                    }
                }

                if (myServer.ServerStatus == ServerConnectStatus.Connect)
                {
                    _lastStatus = ServerConnectStatus.Connect;

                    // bug-0734: StopThisSecurity при статусе != Connect — молчаливый no-op
                    // (AServer.cs:2810-2814), поэтому серии останавливаются до StopServer

                    StopSubscribedSeries();

                    myServer.StopServer();
                    WaitStatusChange(myServer, ServerConnectStatus.Connect, StatusChangeTimeoutMs);
                }
            }

            for (int i = 0; i < memoryList.Count; i++)
            {
                if (memoryList[i] / (startMemory / 100) > 120)
                {
                    this.SetNewError("Error 2. Iteration: " + i + " Memory up more 20 %. Actual: " + memoryList[i]);
                }
            }
        }

        private bool SubscribeFirst30Securities()
        {
            List<Security> securitiesAll = Server.Securities;

            List<Security> secs = new List<Security>();

            for (int i = 0; i < securitiesAll.Count; i++)
            {
                if (securitiesAll[i].NameClass == SecClass)
                {
                    secs.Add(securitiesAll[i]);
                }
            }

            if (secs == null || secs.Count == 0)
            {
                this.SetNewError(
                "Error 3. No securities in server! Class: " + SecClass);
                return false;
            }

            DateTime endWaitTime = DateTime.Now.AddMinutes(10);

            for (int i = 0; i < 30 && i < secs.Count; i++)
            {
                if (endWaitTime < DateTime.Now)
                {
                    this.SetNewError(
                      "Error 4. Subscribe time is over! 10 minutes");

                    // bug-0734: раньше был break и return true — замер считался успешным
                    // при нуле подписок; теперь тест честно останавливается

                    return false;
                }

                try
                {
                    CandleSeries series = Server.StartThisSecurity(secs[i].Name, new Entity.TimeFrameBuilder(StartProgram.IsOsTrader), secs[i].NameClass);

                    if (series == null)
                    {
                        i--;
                    }
                    else
                    {
                        // bug-0734: G1 — в список остановки только non-null серии
                        _subscribedSeries.Add(series);
                    }
                }
                catch (Exception ex)
                {
                    this.SetNewError("Error 5. Error on subscribe: " + ex.ToString());
                    return false;
                }
            }

            return true;

        }

        // bug-0734: G1 — StopThisSecurity(null) бросает NRE на series.Security (AServer.cs:2827,
        // вне null-гейта), catch превращает его в серверный Error-лог, а обработчик
        // MyServer_LogMessageEvent конвертирует любой Error в Error 2 (самоFAIL).
        // StartThisSecurity возвращает null штатно (тест сам ретраит) — в список идут только non-null

        private readonly List<CandleSeries> _subscribedSeries = new List<CandleSeries>();

        /// <summary>
        /// bug-0734: G2 — остановка серий, запущенных тестом. Вызывается перед StopServer
        /// (при статусе != Connect остановка была бы no-op) и в finally Test()
        /// M1: при досрочном выходе Error 1 статус переходный и StopThisSecurity из
        /// finally — no-op, серии доживут до дизпоуза инстанса; тест уже в FAIL, ретрай
        /// остановки после возврата в Connect не делаем — на вердикт теста не влияет
        /// </summary>
        private void StopSubscribedSeries()
        {
            for (int i = 0; i < _subscribedSeries.Count; i++)
            {
                Server.StopThisSecurity(_subscribedSeries[i]);
            }

            _subscribedSeries.Clear();
        }

        private static bool _settleWindowExpired;

        private static long WaitHeapSettled()
        {
            _settleWindowExpired = false;

            long prev = GetMeasuredMemory();
            long last = prev;
            int waited = 0;

            while (waited < 120000)
            {
                Thread.Sleep(5000);
                waited += 5000;
                long cur = GetMeasuredMemory();
                last = cur;
                long diff = cur >= prev ? cur - prev : prev - cur;

                if (diff <= prev / 20)
                {
                    return cur;
                }

                prev = cur;
            }

            _settleWindowExpired = true;
            return last;
        }

        /// <summary>
        /// bug-0734: метрика утечки — managed-кучка после полной сборки.
        /// GetTotalMemory(true) собирает сам, Collect до него — для детерминизма отсчёта;
        /// реальное удержание после Stop даёт по ней рост, транзиенты — нет
        /// </summary>
        private static long GetMeasuredMemory()
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();

            return GC.GetTotalMemory(true);
        }

        private bool _startSubscribe;

        private void MyServer_ConnectStatusChangeEvent(string stats)
        {
            ServerConnectStatus curStatus;

            Enum.TryParse(stats, out curStatus);

            if (curStatus == ServerConnectStatus.Connect)
            {
                _startSubscribe = true;
            }
        }
    }
}