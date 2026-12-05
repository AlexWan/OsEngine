/*
 *Your rights to use the code are governed by this license https://github.com/AlexWan/OsEngine/blob/master/LICENSE
 *Ваши права на использование кода регулируются данной лицензией http://o-s-a.net/doc/license_simple_engine.pdf
*/

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading;
using OsEngine.Entity;
using OsEngine.Logging;

namespace OsEngine.Market.Servers
{

    /// <summary>
    /// server ticks storage
    /// </summary>
    public class ServerTickStorage
    {
        /// <summary>
        /// constructor
        /// </summary>
        /// <param name="server"> server for saving trades</param>
        public ServerTickStorage(AServer server)
        {
            _server = server;

            if (!Directory.Exists(@"Data"))
            {
                Directory.CreateDirectory(@"Data");
            }

            _pathName = @"Data" + @"\" + server.ServerNameUnique + @"Trades";

            // LoadTick can seed the save state from the calling thread right after this constructor
            _tradeSaveInfo = new List<TradeSaveInfo>();

            Thread saver = new Thread(TickSaverSpaceInOneFile);
            saver.CurrentCulture = new CultureInfo("RU-ru");
            saver.IsBackground = false;
            saver.Start();
        }

        /// <summary>
        /// Serviced connection
        /// </summary>
        private AServer _server;

        /// <summary>
        /// shows whether need to save trades
        /// </summary>
        public bool NeedToSave;

        /// <summary>
        /// how many days upload from history
        /// </summary>
        public int DaysToLoad;

        /// <summary>
        /// directory for saving data
        /// </summary>
        private string _pathName;

        /// <summary>
        /// securities for saving
        /// </summary>
        private List<Security> _securities;

        /// <summary>
        /// save security data 
        /// </summary>
        public void SetSecurityToSave(Security security)
        {
            if (_securities == null)
            {
                _securities = new List<Security>();
            }

            if (_securities.Find(security1 => security1.Name == security.Name) == null)
            {
                _securities.Add(security);
            }
        }

        /// <summary>
        /// upload ticks for some instrument
        /// </summary>
        public event Action<List<Trade>[]> TickLoadedEvent;

        /// <summary>
        /// service information for saving trades
        /// </summary>
        private List<TradeSaveInfo> _tradeSaveInfo;

        // for saving in one file

        /// <summary>
        /// method with tick saving thread
        /// </summary>
        private void TickSaverSpaceInOneFile()
        {
            if (!Directory.Exists(_pathName))
            {
                Directory.CreateDirectory(_pathName);
            }

            while (true)
            {
                try
                {
                    Thread.Sleep(15000);

                    if(_server.IsDeleted == true)
                    {
                        _server = null;
                        return;
                    }

                    if (_server.ServerStatus != ServerConnectStatus.Connect)
                    {
                        continue;
                    }

                    if (NeedToSave == false)
                    {
                        continue;
                    }

                    if (_weLoadTrades == false)
                    {
                        continue;
                    }

                    if (MainWindow.ProccesIsWorked == false)
                    {
                        return;
                    }

                    List<Trade>[] allTrades = _server.AllTrades;

                    for (int i1 = 0;
                        allTrades != null && Thread.CurrentThread.Name != "deleteThread" && i1 < allTrades.Length;
                        i1++)
                    {
                        // AServer swaps the list object on trade-memory trim; the snapshot is stable across slot swaps
                        List<Trade> trades = allTrades[i1];

                        if (trades.Count == 0)
                        {
                            continue;
                        }
                        if (MainWindow.ProccesIsWorked == false)
                        {
                            // если приложение закрывается
                            return;
                        }

                        if (_securities == null ||
                            (_securities != null &&
                             _securities.Find(security => security.Name == trades[0].SecurityNameCode) == null))
                        {
                            continue;
                        }

                        TradeSaveInfo tradeInfo =
                            _tradeSaveInfo.Find(s => s.NameSecurity == trades[0].SecurityNameCode);

                        if (tradeInfo == null)
                        {
                            tradeInfo = new TradeSaveInfo();
                            tradeInfo.NameSecurity = trades[0].SecurityNameCode;
                            _tradeSaveInfo.Add(tradeInfo);
                        }

                        DateTime savedTime = tradeInfo.LastSaveObjectTime;
                        int savedMicro = tradeInfo.LastSaveMicroSeconds;

                        if (savedTime > trades[trades.Count - 1].Time)
                        {
                            SendNewLogMessage("TickSaver. Saved watermark is newer than the newest trade in memory, "
                                + trades[0].SecurityNameCode, LogMessageType.Warning);
                        }

                        // trades arrive in time order and head trims remove only the oldest, positions keep arrival order
                        int start = 0;
                        if (savedTime != DateTime.MinValue)
                        {
                            for (int j = trades.Count - 2; j >= 0; j--)
                            {
                                // an unsaved trade keeps MicroSeconds at zero until the generator stamps it on write
                                bool alreadySaved = trades[j].Time < savedTime
                                    || (trades[j].Time == savedTime && trades[j].MicroSeconds <= savedMicro
                                        && !(trades[j].MicroSeconds == 0 && savedMicro > 0));

                                if (alreadySaved)
                                {
                                    start = j + 1;
                                    break;
                                }
                            }
                        }

                        if (start > trades.Count - 2)
                        {
                            continue;
                        }

                        string name = trades[0].SecurityNameCode;

                        name = name.Replace("/","");

                        StreamWriter writer =
                            new StreamWriter(_pathName + @"\" + name + ".txt", true);
                        int lastSecond = savedTime.Second;
                        int lastMillisecond = savedMicro;
                        Trade lastWritten = null;
                        for (int i = start; i < trades.Count - 1; i++)
                        {
                            if (trades[i].MicroSeconds == 0)
                            { // for some time in microseconds if the connector did not issue them to us / генерим какое-то время микросекунд, если нам коннектор их не выдал
                                if (lastSecond != trades[i].Time.Second)
                                {
                                    lastMillisecond = 0;
                                    lastSecond = trades[i].Time.Second;
                                }

                                trades[i].MicroSeconds = lastMillisecond += 10;
                            }

                            writer.WriteLine(trades[i].GetSaveString());
                            lastWritten = trades[i];
                        }
                        if (lastWritten != null)
                        {
                            tradeInfo.LastSaveObjectTime = lastWritten.Time;
                            tradeInfo.LastSaveMicroSeconds = lastWritten.MicroSeconds;
                        }
                        writer.Close();


                    }
                }
                catch (Exception error)
                {
                    SendNewLogMessage(error.ToString(), LogMessageType.Error);
                }
            }
        }

        private bool _weLoadTrades;

        /// <summary>
        /// upload ticks
        /// </summary>
        /// <param name="dayCount"> number of days for uploading </param>
        public void LoadTick()
        {
            try
            {
                if (!Directory.Exists(_pathName))
                {
                    _weLoadTrades = true;
                    return;
                }

                List<Trade>[] allTrades = _server.AllTrades;

                string[] saves = Directory.GetFiles(_pathName);

                for (int i = 0; i < saves.Length; i++)
                {
                    // upload / загружаем
                    StreamReader reader = new StreamReader(saves[i]);

                    List<Trade> newList = new List<Trade>();

                    string nameSecurity;

                    try
                    {
                        string[] array = saves[i].Split('\\');

                        string nameStr = array[2];

                        nameSecurity = nameStr.Replace(".txt","");
                    }
                    catch
                    {
                        continue;
                    }

                    try
                    {
                        DateTime timeStart = DateTime.Now.AddDays(-DaysToLoad - 1);

                        if (timeStart.Month == 1 && timeStart.Day < 10)
                        {
                            timeStart = timeStart.AddDays(-10);
                        }

                        List<string> tradesInStr = new List<string>();

                        while (!reader.EndOfStream)
                        {
                            tradesInStr.Add(reader.ReadLine());
                        }

                        for (int i2 = 0; i2 < tradesInStr.Count; i2++)
                        {
                            Trade newTrade = new Trade();

                            string curTrade = tradesInStr[i2];

                            try
                            {
                                newTrade.SetTradeFromString(curTrade);
                            }
                            catch
                            {
                                continue;
                            }

                            newTrade.SecurityNameCode = nameSecurity;

                            if (newTrade.Time.Date < timeStart.Date)
                            {
                                i2 += 100;
                                continue;
                            }

                            newList.Add(newTrade);
                        }

                        // The append boundary is the newest valid line by time, independent of the DaysToLoad window
                        DateTime lastSavedTime = DateTime.MinValue;
                        int lastSavedMicro = 0;
                        for (int i2 = 0; i2 < tradesInStr.Count; i2++)
                        {
                            string savedLine = tradesInStr[i2];

                            // a blank line returns from the parser silently and leaves Time at default
                            if (string.IsNullOrWhiteSpace(savedLine))
                            {
                                continue;
                            }

                            Trade savedTrade = new Trade();

                            try
                            {
                                savedTrade.SetTradeFromString(savedLine);
                            }
                            catch
                            {
                                continue;
                            }

                            if (savedTrade.Time == DateTime.MinValue)
                            {
                                continue;
                            }

                            // midnight-stamped parser lines must not pull the watermark back into the saved range
                            if (savedTrade.Time >= lastSavedTime)
                            {
                                lastSavedTime = savedTrade.Time;
                                lastSavedMicro = savedTrade.MicroSeconds;
                            }
                        }

                        if (_tradeSaveInfo.Find(s => s.NameSecurity == nameSecurity) == null)
                        {
                            TradeSaveInfo tradeInfo = new TradeSaveInfo();
                            tradeInfo.NameSecurity = nameSecurity;
                            tradeInfo.LastSaveObjectTime = lastSavedTime;
                            tradeInfo.LastSaveMicroSeconds = lastSavedMicro;
                            _tradeSaveInfo.Add(tradeInfo);
                        }
                    }
                    catch (Exception)
                    {
                        continue;
                    }

                    // save / сохраняем

                    if (newList.Count == 0)
                    {
                        // the watermark above is seeded, the saver must be able to append to this file
                        reader.Close();
                        continue;
                    }

                    if (allTrades == null)
                    {
                        allTrades = new[] { newList };
                    }
                    else
                    {
                        List<Trade>[] newListsArray = new List<Trade>[allTrades.Length + 1];
                        for (int ii = 0; ii < allTrades.Length; ii++)
                        {
                            newListsArray[ii] = allTrades[ii];
                        }
                        newListsArray[newListsArray.Length - 1] = newList;
                        allTrades = newListsArray;
                    }

                    reader.Close();
                }

                if (TickLoadedEvent != null
                    && allTrades != null)
                {
                    TickLoadedEvent(allTrades);
                }
            }
            catch (Exception error)
            {
                SendNewLogMessage(error.ToString(), LogMessageType.Error);
            }
            _weLoadTrades = true;
        }

        // log messages

        /// <summary>
        /// send a new message to up
        /// </summary>
        private void SendNewLogMessage(string message, LogMessageType type)
        {
            Action<string, LogMessageType> handler = LogMessageEvent;
            if (handler != null)
            {
                handler(message, type);
            }
            else if (type == LogMessageType.Error)
            { // if nobody is subscribed to us and there is a log error / если на нас никто не подписан и в логе ошибка
                ServerMaster.SendNewLogMessage(message, LogMessageType.Error);
            }
        }

        /// <summary>
        /// outgoing log message
        /// </summary>
        public event Action<string, LogMessageType> LogMessageEvent;

    }

    /// <summary>
    /// information to save trades
    /// </summary>
    public class TradeSaveInfo
    {
        /// <summary>
        /// Security name
        /// </summary>
        public string NameSecurity;

        /// <summary>
        /// last save time
        /// </summary>
        public DateTime LastSaveObjectTime;

        /// <summary>
        /// microseconds inside the last saved line, keeps the watermark monotone within one second
        /// </summary>
        public int LastSaveMicroSeconds;

        /// <summary>
        /// the last trade Id we saved
        /// </summary>
        public string LastTradeId;

        /// <summary>
        /// last stored index, not used by the saver
        /// </summary>
        public int LastSaveIndex;
    }
}
