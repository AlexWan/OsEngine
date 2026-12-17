using OsEngine.Entity;
using OsEngine.Market;
using OsEngine.Market.Servers;
using System;
using System.Collections.Generic;
using System.Globalization;

namespace OsEngine.Robots.AutoTestBots.ServerTests
{
    public class Data_5_Stress_Trades : AServerTester
    {
        public string SecNames;

        public string SecClass;

        public string SecuritiesSeparator = "_";

        public override void Process()
        {
            if(string.IsNullOrEmpty(SecuritiesSeparator))
            {
                SetNewError("Error -1. Securities separator is null or empty");
                TestEnded();
                return;
            }

            IServerPermission serverPermission = ServerMaster.GetServerPermission(_myServer.ServerType);

            if (serverPermission == null)
            {
                SetNewError("Error. No server permission.");
                TestEnded();
                return;
            }

            if (serverPermission.DataFeedTfTickCanLoad == false)
            {
                SetTestSkipped("No permission. Server can`t download trades. Test over");
                TestEnded();
                return;
            }

            List<Security> securities = Server.Securities;

            if (securities != null &&
                securities.Count > 0)
            {
                List<Security> securitiesActivated = GetActivateSecurities(SecNames);

                if (securitiesActivated == null ||
                    securitiesActivated.Count == 0)
                {
                    SetNewError("Error 0. Security set user is not found " + SecNames);
                    TestEnded();
                    return;
                }

                for (int i = 0; i < securitiesActivated.Count; i++)
                {
                    StartTestSecurity(securitiesActivated[i]);
                }
            }
            else
            {
                SetNewError("Error 1. No securities in server found");
            }

            TestEnded();
        }

        private List<Security> GetActivateSecurities(string securitiesInStr)
        {
            string[] secInArray = securitiesInStr.Split(new[] { SecuritiesSeparator }, StringSplitOptions.None);

            List<Security> securitiesFromServer = Server.Securities;

            if (secInArray.Length == 0)
            {
                return null;
            }
            if (securitiesFromServer == null)
            {
                return null;
            }

            List<Security> securitiesActivated = new List<Security>();

            for (int i = 0; i < securitiesFromServer.Count; i++)
            {
                string curSec = securitiesFromServer[i].Name;

                string curClass = securitiesFromServer[i].NameClass;

                for (int j = 0; j < secInArray.Length; j++)
                {
                    if (curSec == secInArray[j] &&
                        curClass == SecClass)
                    {
                        securitiesActivated.Add(securitiesFromServer[i]);
                        break;
                    }
                }
            }

            return securitiesActivated;
        }

        private void StartTestSecurity(Security security)
        {
            //3.Скачать по 2 инструментам трейды. За последние 10 дней.Просмотреть входящие в сет данные.Проверить время старта и конца данных.
            //4.Скачать трейды по 2 инструментам за 10 дней три месяца назад. Просмотреть входящие в сет данные.Проверить время старта и конца данных.

            DateTime lastMidnightTime = DateTime.Now.Date.AddMinutes(1).AddSeconds(1);

            SetNewServiceInfo("Security to load: " + security.Name);

            IServerPermission permission = ServerMaster.GetServerPermission(Server.ServerType);

            if (permission == null)
            {
                SetNewError("Error 2. No server permission to server. Type: " + Server.ServerType.ToString());
                return;
            }

            // трейды за последние 10 дней

            if (permission.DataFeedTfTickCanLoad)
            {
                DateTime startTime = lastMidnightTime.AddDays(-10);
                DateTime endTime = lastMidnightTime.AddDays(-1).AddHours(-1);

                SetNewServiceInfo("Start time trades: " + startTime.ToString());
                SetNewServiceInfo("End time trades: " + endTime.ToString());

                CheckTradeData(TimeFrame.Tick, security, startTime, endTime);
            }

            // трейды за последние 10 дней 20 дней назад

            if (permission.DataFeedTfTickCanLoad)
            {
                DateTime startTime = lastMidnightTime.AddDays(-20);
                DateTime endTime = lastMidnightTime.AddDays(-1).AddHours(-1).AddDays(-10);

                SetNewServiceInfo("Start time trades: " + startTime.ToString());
                SetNewServiceInfo("End time trades: " + endTime.ToString());

                CheckTradeData(TimeFrame.Tick, security, startTime, endTime);
            }
        }

        private void CheckTradeData(TimeFrame timeFrame, Security security, DateTime startTime, DateTime endTime)
        {
            SetNewServiceInfo("Tf checked: " + timeFrame.ToString());

            string secName = security.Name;
            string secClass = security.NameClass;

            List<Trade> trades = null;

            BeginServerErrorCapture();

            try
            {
                trades = Server.GetTickDataToSecurity(secName, secClass, startTime, endTime, startTime, false);
            }
            catch (Exception ex)
            {
                EndServerErrorCaptureReason();
                SetNewError("Error 3. Exception on server request. " + timeFrame.ToString() + "\n" + ex.ToString());
                return;
            }

            string serverErrorReason = EndServerErrorCaptureReason();

            if (trades == null)
            {
                SetNewError("Error 4. Null in array. " + timeFrame.ToString()
                    + " | Window " + startTime.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)
                    + ".." + endTime.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)
                    + " | " + (serverErrorReason.Length == 0
                        ? "No server error recorded. Possible no data"
                        : "Rejected by server: " + serverErrorReason));
                return;
            }

            if (trades.Count == 0)
            {
                SetNewError("Error 5. Zero count elements in array. " + timeFrame.ToString());
                return;
            }

            // Намерение 6.1.3/6.1.4: покрытие интервала. Перенос критерия D1 (bug-0535/PR 2210): точное
            // совпадение дат резало полное покрытие на архивах со своей границей (OKXData — 16:00 UTC);
            // чистый span режет сессионные биржи (Finam, Polygon). Error 6, если интервал не покрыт
            // (span < окна-3ч) И нет сессионного паттерна: обе даты окна затронуты и концевая дата
            // докачана не ниже 75% сегмента. Данные шире окна (голова/хвост вне границ) — норма.
            // Дыра внутри окна при целом span не ловится (зона D3 Validation_Trades).
            // shortcut: укороченный торговый день глубже 75% сегмента => ложный Error 6; апгрейд — оракул TradingTimes.
            DateTime spanStart = trades[0].Time;
            DateTime spanEnd = trades[0].Time;
            DateTime endDayStart = endTime.Date > startTime ? endTime.Date : startTime;
            DateTime endDayLast = DateTime.MinValue;
            bool startDayTouched = false;

            for (int i = 0; i < trades.Count; i++)
            {
                DateTime t = trades[i].Time;
                if (t < spanStart) spanStart = t;
                if (t > spanEnd) spanEnd = t;
                if (t >= startTime && t < endDayStart) startDayTouched = true;
                if (t >= endDayStart && t <= endTime && t > endDayLast) endDayLast = t;
            }

            bool covered = spanEnd - spanStart >= (endTime - startTime) - TimeSpan.FromHours(3);
            bool sessionPattern = startDayTouched && endDayLast != DateTime.MinValue
                && (endDayLast - endDayStart).TotalHours >= (endTime - endDayStart).TotalHours * 0.75;

            if (!covered && !sessionPattern)
            {
                SetNewError("Error 6. Trades do not cover the requested interval. Tf " + timeFrame.ToString() + "\n"
                    + " Requested: " + startTime.ToString() + " - " + endTime.ToString()
                    + " Actual: " + spanStart.ToString() + " - " + spanEnd.ToString() + "| Security: " + secName);
            }
        }

    
    }
}
