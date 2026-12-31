/*
 * Your rights to use code governed by this license http://o-s-a.net/doc/license_simple_engine.pdf
 * Ваши права на использование кода регулируются данной лицензией http://o-s-a.net/doc/license_simple_engine.pdf
*/

using Newtonsoft.Json;
using OsEngine.Logging;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Linq;

namespace OsEngine.Market.Proxy
{
    public class ProxyMaster
    {

        public void Activate()
        {
            LoadSettings();
            LoadProxy();

            SendLogMessage("Proxy master activated. Proxy count: " 
                + Proxies.Count, LogMessageType.System);

            Task.Run(AutoPingThreadArea);
        }

        private void LoadSettings()
        {
            if (!File.Exists(@"Engine\" + @"ProxyMaster.txt"))
            {
                return;
            }
            try
            {
                using (StreamReader reader = new StreamReader(@"Engine\" + @"ProxyMaster.txt"))
                {
                    AutoPingIsOn = Convert.ToBoolean(reader.ReadLine());
                    AutoPingLastTime = Convert.ToDateTime(reader.ReadLine());
                    AutoPingMinutes = Convert.ToInt32(reader.ReadLine());

                    reader.Close();
                }
            }
            catch
            {
                // ignore
            }
        }

        public void SaveSettings()
        {
            try
            {
                using (StreamWriter writer = new StreamWriter(@"Engine\" + @"ProxyMaster.txt", false))
                {
                    writer.WriteLine(AutoPingIsOn);
                    writer.WriteLine(AutoPingLastTime);
                    writer.WriteLine(AutoPingMinutes);

                    writer.Close();
                }
            }
            catch (Exception error)
            {
                SendLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        public void ShowDialog()
        {
            if(_ui == null)
            {
                _ui = new ProxyMasterUi(this);
                _ui.Show();
                _ui.Closed += _ui_Closed;
            }
            else
            {
                if(_ui.WindowState == System.Windows.WindowState.Minimized)
                {
                    _ui.WindowState = System.Windows.WindowState.Normal;
                }

                _ui.Activate();
            }
        }

        private void _ui_Closed(object sender, EventArgs e)
        {
            _ui = null;
        }

        private ProxyMasterUi _ui;

        private readonly HttpClient _defaultHttpClient = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };

        public bool AutoPingIsOn = true;

        public DateTime AutoPingLastTime;

        public int AutoPingMinutes = 10;

        #region Proxy hub

        public List<ProxyOsa> Proxies = new List<ProxyOsa>();

        // All structural access to Proxies takes this lock. Pings, file I/O and logging stay outside it.
        private readonly object _getProxyLocker = new object();

        public WebProxy GetProxyAutoRegime(ServerType serverType, string serverName)
        {
            try
            {
                ProxyOsa[] snapshot;
                lock (_getProxyLocker)
                {
                    // PingProxy blocks for seconds: the lock guards only the snapshot, never the ping.
                    if (Proxies == null
                                    || Proxies.Count == 0)
                    {
                        return null;
                    }

                    snapshot = Proxies.ToArray();
                }

                List<ProxyOsa> connectedProxy = new List<ProxyOsa>();

                for (int i = 0; i < snapshot.Length; i++)
                {
                    if (snapshot[i].AutoPingLastStatus != "Connect")
                    {
                        PingProxy(snapshot[i]);

                        if (snapshot[i].AutoPingLastStatus != "Connect")
                        {
                            continue;
                        }
                    }

                    if (snapshot[i].IsOn == false)
                    {
                        continue;
                    }

                    connectedProxy.Add(snapshot[i]);
                }

                if (connectedProxy.Count == 0)
                {
                    return null;
                }

                if (connectedProxy.Count > 1)
                {
                    connectedProxy = connectedProxy.OrderBy(x => x.UseConnectionCount).ToList();
                }

                ProxyOsa winner = connectedProxy[0];

                lock (_getProxyLocker)
                {
                    // A removed winner must resolve null: re-read by reference, not by Number.
                    for (int i = 0; i < Proxies.Count; i++)
                    {
                        if (ReferenceEquals(Proxies[i], winner))
                        {
                            winner.UseConnectionCount++;
                            return winner.GetWebProxy();
                        }
                    }
                    return null;
                }
            }
            catch
            {
                return null;
            }
        }

        public WebProxy GetProxyManualRegime(string userValue)
        {
            try
            {
                ProxyOsa[] snapshot;
                lock (_getProxyLocker)
                {
                    if (Proxies == null
                 || Proxies.Count == 0)
                    {
                        return null;
                    }

                    snapshot = Proxies.ToArray();
                }

                ProxyOsa winner = null;

                for (int i = 0; i < snapshot.Length; i++)
                {
                    if (snapshot[i].AutoPingLastStatus != "Connect")
                    {
                        PingProxy(snapshot[i]);

                        if (snapshot[i].AutoPingLastStatus != "Connect")
                        {
                            continue;
                        }
                    }

                    if (snapshot[i].IsOn == false)
                    {
                        continue;
                    }

                    if (snapshot[i].Number.ToString() == userValue)
                    {
                        winner = snapshot[i];
                        break;
                    }

                    if (snapshot[i].Ip == userValue)
                    {
                        winner = snapshot[i];
                        break;
                    }

                    if (snapshot[i].Ip + ":" + snapshot[i].Port == userValue)
                    {
                        winner = snapshot[i];
                        break;
                    }
                }

                if (winner == null)
                {
                    return null;
                }

                lock (_getProxyLocker)
                {
                    for (int i = 0; i < Proxies.Count; i++)
                    {
                        if (ReferenceEquals(Proxies[i], winner))
                        {
                            winner.UseConnectionCount++;
                            return winner.GetWebProxy();
                        }
                    }
                    return null;
                }
            }
            catch
            {
                return null;
            }
        }

        private void LoadProxy()
        {
            if (!File.Exists(@"Engine\" + @"ProxyHub.txt"))
            {
                return;
            }

            List<ProxyOsa> loaded = ReadProxiesFromFile();

            lock (_getProxyLocker)
            {
                Proxies.AddRange(loaded);
            }
        }

        private static List<ProxyOsa> ReadProxiesFromFile()
        {
            List<ProxyOsa> loaded = new List<ProxyOsa>();

            try
            {
                using (StreamReader reader = new StreamReader(@"Engine\" + @"ProxyHub.txt"))
                {
                    while(reader.EndOfStream == false)
                    {
                        string line = reader.ReadLine();

                        if(string.IsNullOrEmpty(line))
                        {
                            continue;
                        }

                        ProxyOsa newProxy = new ProxyOsa();
                        newProxy.LoadFromString(line);
                        loaded.Add(newProxy);
                    }

                    reader.Close();
                }
            }
            catch
            {
                // игнор
            }

            return loaded;
        }

        public void SaveProxy()
        {
            try
            {
                ProxyOsa[] snapshot;

                lock (_getProxyLocker)
                {
                    if (Proxies == null)
                    {
                        return;
                    }

                    snapshot = Proxies.ToArray();
                }

                using (StreamWriter writer = new StreamWriter(@"Engine\" + @"ProxyHub.txt", false))
                {
                    for (int i = 0; i < snapshot.Length; i++)
                    {
                        writer.WriteLine(snapshot[i].GetStringToSave());
                    }

                    writer.Close();
                }
            }
            catch (Exception error)
            {
                SendLogMessage(error.ToString(), LogMessageType.Error);
            }
        }

        public ProxyOsa CreateNewProxy()
        {
            ProxyOsa newProxy = new ProxyOsa();

            lock (_getProxyLocker)
            {
                int actualNumber = 0;

                for(int i = 0;i < Proxies.Count;i++)
                {
                    if (Proxies[i].Number >= actualNumber)
                    {
                        actualNumber = Proxies[i].Number + 1;
                    }
                }

                newProxy.Number = actualNumber;

                Proxies.Add(newProxy);
            }

            SaveProxy();

            return newProxy;
        }

        public void RemoveProxy(int number)
        {
            bool removed = false;

            lock (_getProxyLocker)
            {
                for(int i = 0;i < Proxies.Count;i++)
                {
                    if (Proxies[i].Number == number)
                    {
                        Proxies.RemoveAt(i);
                        removed = true;
                        break;
                    }
                }
            }

            if (removed)
            {
                SaveProxy();
            }
        }

        public void AddProxy(ProxyOsa proxy)
        {
            lock (_getProxyLocker)
            {
                Proxies.Add(proxy);
            }
        }

        public ProxyOsa[] GetProxiesSnapshot()
        {
            lock (_getProxyLocker)
            {
                if (Proxies == null)
                {
                    return new ProxyOsa[0];
                }

                return Proxies.ToArray();
            }
        }

        #endregion

        #region Proxy ping

        private void AutoPingThreadArea()
        {
            while (true)
            {
                try
                {
                   Thread.Sleep(10000);

                    if(MainWindow.ProccesIsWorked == false)
                    {
                        return;
                    }

                    if(AutoPingIsOn == false)
                    {
                        continue;
                    }

                    int proxyCount;

                    lock (_getProxyLocker)
                    {
                        proxyCount = Proxies == null ? 0 : Proxies.Count;
                    }

                    if (proxyCount == 0)
                    {
                        continue;
                    }

                    if(AutoPingLastTime.AddMinutes(AutoPingMinutes) > DateTime.Now)
                    {
                        continue;
                    }

                    AutoPingLastTime = DateTime.Now;

                    CheckPing();

                }
                catch (Exception ex)
                {
                    SendLogMessage(ex.ToString(), LogMessageType.Error);
                }
            }

        }

        public void CheckPing()
        {
            try
            {
                if (_pingThread != null)
                {
                    SendLogMessage("Ping in process", LogMessageType.Error);
                    return;
                }

                _pingThread = new Thread(CheckPingThreadArea);
                _pingThread.Start();
            }
            catch (Exception ex)
            {
                SendLogMessage(ex.ToString(), LogMessageType.Error);
            }
        }

        private Thread _pingThread;

        private void CheckPingThreadArea()
        {
            try
            {
                ProxyOsa[] proxies;

                lock (_getProxyLocker)
                {
                    proxies = Proxies.ToArray();
                }

                for (int i = 0; i < proxies.Length; i++)
                {
                    PingProxy(proxies[i]);
                }
            }
            catch (Exception ex)
            {
                SendLogMessage(ex.ToString(), LogMessageType.Error);
            }
            finally
            {
                try
                {
                    AutoPingLastTime = DateTime.Now;

                    try
                    {
                        SaveProxy();
                    }
                    catch (Exception ex)
                    {
                        SendLogMessage(ex.ToString(), LogMessageType.Error);
                    }

                    try
                    {
                        Action handler = ProxyPingEndEvent;
                        if (handler != null)
                        {
                            handler();
                        }
                    }
                    catch (Exception ex)
                    {
                        SendLogMessage(ex.ToString(), LogMessageType.Error);
                    }
                }
                finally
                {
                    _pingThread = null;
                }
            }
        }

        public void PingProxy(ProxyOsa proxy)
        {
            if (string.IsNullOrEmpty(proxy.Ip) == true)
            {
                proxy.AutoPingLastStatus = "Error. no IP";
                return;
            }
            bool hasLogin = string.IsNullOrWhiteSpace(proxy.Login) == false;
            bool hasPassword = string.IsNullOrWhiteSpace(proxy.UserPassword) == false;

            if (hasLogin != hasPassword)
            {
                proxy.AutoPingLastStatus = hasLogin ? "Error. no Password" : "Error. no Login";
                return;
            }
            if (proxy.Port == 0)
            {
                proxy.AutoPingLastStatus = "Error. no Port";
                return;
            }
            if (string.IsNullOrEmpty(proxy.PingWebAddress) == true)
            {
                proxy.AutoPingLastStatus = "Error. no ping address";
                return;
            }

            string address = proxy.PingWebAddress;

            WebProxy myProxy = proxy.GetWebProxy();

            HttpClientHandler handler = new HttpClientHandler();
            if (myProxy != null)
            {
                handler.Proxy = myProxy;
                handler.UseProxy = true;
            }

            bool haveError = false;

            try
            {
                using (HttpClient client = new HttpClient(handler))
                {
                    // иначе на мёртвом прокси запрос висит до дефолтных 100 секунд
                    client.Timeout = TimeSpan.FromSeconds(10);

                    using (HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Get, address))
                    using (HttpResponseMessage response = client.Send(request))
                    {
                        if (response == null || !response.IsSuccessStatusCode)
                        {
                            haveError = true;
                        }
                    }
                }
            }
            catch
            {
                haveError = true;
            }

            if (haveError)
            {
                proxy.AutoPingLastStatus = "Error. Ping failed";
            }
            else
            {
                proxy.AutoPingLastStatus = "Connect";
            }
        }

        public event Action ProxyPingEndEvent;

        #endregion

        #region Proxy location

        public void CheckLocation()
        {
            if (_locationThread != null)
            {
                SendLogMessage("Location in process", LogMessageType.Error);
                return;
            }

            _locationThread = new Thread(CheckLocationThreadArea);
            _locationThread.Start();
        }

        private Thread _locationThread;

        private void CheckLocationThreadArea()
        {
            try
            {
                ProxyOsa[] proxies;

                lock (_getProxyLocker)
                {
                    proxies = Proxies.ToArray();
                }

                for (int i = 0; i < proxies.Length; i++)
                {
                    CheckLocationProxy(proxies[i]);
                }
            }
            catch (Exception ex)
            {
                SendLogMessage(ex.ToString(), LogMessageType.Error);
            }
            finally
            {
                try
                {
                    try
                    {
                        SaveProxy();
                    }
                    catch (Exception ex)
                    {
                        SendLogMessage(ex.ToString(), LogMessageType.Error);
                    }

                    try
                    {
                        Action handler = ProxyCheckLocationEndEvent;
                        if (handler != null)
                        {
                            handler();
                        }
                    }
                    catch (Exception ex)
                    {
                        SendLogMessage(ex.ToString(), LogMessageType.Error);
                    }
                }
                finally
                {
                    _locationThread = null;
                }
            }
        }

        private void CheckLocationProxy(ProxyOsa proxy)
        {
            if (string.IsNullOrEmpty(proxy.Ip) == true)
            {
                proxy.Location = "Error. no IP";
                return;
            }

            IpInfo ipInfo = new IpInfo();
            try
            {
                using (HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Get, "http://ipinfo.io/" + proxy.Ip))
                using (HttpResponseMessage response = _defaultHttpClient.Send(request))
                {
                    response.EnsureSuccessStatusCode();
                    string info;
                    using (Stream stream = response.Content.ReadAsStream())
                    using (StreamReader reader = new StreamReader(stream))
                    {
                        info = reader.ReadToEnd();
                    }
                    ipInfo = JsonConvert.DeserializeObject<IpInfo>(info);
                    RegionInfo myRI1 = new RegionInfo(ipInfo.Country);
                    ipInfo.Country = myRI1.EnglishName;
                }
            }
            catch
            {
                ipInfo.Country = null;
            }

            if(string.IsNullOrEmpty(ipInfo.Country) == false)
            {
                if(string.IsNullOrEmpty(ipInfo.City) == false
                   && ipInfo.Country != ipInfo.City)
                {
                    proxy.Location = ipInfo.Country + "_" + ipInfo.City;
                }
                else
                {
                    proxy.Location = ipInfo.Country;
                }
                
            }
        }

        public event Action ProxyCheckLocationEndEvent;

        #endregion

        #region Log

        public event Action<string, LogMessageType> LogMessageEvent;

        public void SendLogMessage(string message, LogMessageType messageType)
        {
            message = "Proxy master.  " + message;
            LogMessageEvent?.Invoke(message, messageType);
        }

        #endregion

    }

    public class IpInfo
    {
        [JsonProperty("ip")]
        public string Ip { get; set; }

        [JsonProperty("hostname")]
        public string Hostname { get; set; }

        [JsonProperty("city")]
        public string City { get; set; }

        [JsonProperty("region")]
        public string Region { get; set; }

        [JsonProperty("country")]
        public string Country { get; set; }

        [JsonProperty("loc")]
        public string Loc { get; set; }

        [JsonProperty("org")]
        public string Org { get; set; }

        [JsonProperty("postal")]
        public string Postal { get; set; }
    }
}