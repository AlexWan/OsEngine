/*
 * Your rights to use code governed by this license https://github.com/AlexWan/OsEngine/blob/master/LICENSE
 * Ваши права на использование кода регулируются данной лицензией http://o-s-a.net/doc/license_simple_engine.pdf
 */

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using Newtonsoft.Json.Linq;
using OsEngine.Market.FundingLayer.Bybit;

namespace OsEngine.Market.FundingLayer.Sources
{
    /// <summary>
    /// Bybit source of settled funding for linear perpetuals.
    /// Источник итогового фандинга Bybit для линейных бессрочных контрактов.
    /// </summary>
    public class BybitFundingSource
    {
        private const string BaseUrl = "https://api.bybit.com/v5/market/funding/history";

        private readonly IFundingHttpTransport _transport;

        public BybitFundingSource(IFundingHttpTransport transport)
        {
            _transport = transport;
        }

        /// <summary>
        /// Fetches settled funding for a linear exchange symbol (without the .P suffix).
        /// Возвращает итоговый фандинг для линейного биржевого символа (без суффикса .P).
        /// </summary>
        public List<BybitFundingEvent> GetSettled(string symbol, DateTime from, DateTime to, CancellationToken token)
        {
            List<BybitFundingEvent> result = new List<BybitFundingEvent>();

            long startMs = ToUnixMs(from);
            long endMs = ToUnixMs(to);
            long currentEnd = endMs;

            for (int page = 0; page < 1000; page++)
            {
                string url = BaseUrl + "?category=linear&symbol=" + symbol +
                    "&startTime=" + startMs + "&endTime=" + currentEnd + "&limit=200";

                string json = _transport.Get(url, token);
                JObject root = JObject.Parse(json);

                if (root["retCode"] == null || (int)root["retCode"] != 0)
                {
                    break; // бизнес-ошибка
                }

                JObject resultObj = root["result"] as JObject;
                JArray list = resultObj == null ? null : resultObj["list"] as JArray;

                if (list == null || list.Count == 0)
                {
                    break;
                }

                long minTimestamp = long.MaxValue;

                for (int i = 0; i < list.Count; i++)
                {
                    JObject item = list[i] as JObject;

                    if (item == null)
                    {
                        continue;
                    }

                    string rateStr = item["fundingRate"] == null ? null : item["fundingRate"].ToString();
                    string timeStr = item["fundingRateTimestamp"] == null ? null : item["fundingRateTimestamp"].ToString();

                    if (rateStr == null || timeStr == null)
                    {
                        continue;
                    }

                    decimal rate;
                    long timestamp;

                    if (decimal.TryParse(rateStr, NumberStyles.Number, CultureInfo.InvariantCulture, out rate) == false
                        || long.TryParse(timeStr, NumberStyles.Integer, CultureInfo.InvariantCulture, out timestamp) == false)
                    {
                        continue;
                    }

                    BybitFundingEvent fundingEvent = new BybitFundingEvent();
                    fundingEvent.FundingRate = rate;
                    fundingEvent.MarkPrice = null; // история Bybit не отдаёт mark
                    fundingEvent.EventTimeUtc = DateTimeOffset.FromUnixTimeMilliseconds(timestamp);

                    result.Add(fundingEvent);

                    if (timestamp < minTimestamp)
                    {
                        minTimestamp = timestamp;
                    }
                }

                if (list.Count < 200 || minTimestamp <= startMs)
                {
                    break;
                }

                currentEnd = minTimestamp - 1;
            }

            return result;
        }

        private static long ToUnixMs(DateTime date)
        {
            return new DateTimeOffset(DateTime.SpecifyKind(date, DateTimeKind.Utc)).ToUnixTimeMilliseconds();
        }
    }
}
