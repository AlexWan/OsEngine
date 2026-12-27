/*
 * Your rights to use code governed by this license https://github.com/AlexWan/OsEngine/blob/master/LICENSE
 * Ваши права на использование кода регулируются данной лицензией http://o-s-a.net/doc/license_simple_engine.pdf
 */

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using Newtonsoft.Json.Linq;
using OsEngine.Market.FundingLayer.Binance;

namespace OsEngine.Market.FundingLayer.Sources
{
    /// <summary>
    /// Binance USD-M source of settled funding.
    /// Источник итогового фандинга Binance USD-M.
    /// </summary>
    public class BinanceFundingSource
    {
        private const string BaseUrl = "https://fapi.binance.com/fapi/v1/fundingRate";

        private readonly IFundingHttpTransport _transport;

        public BinanceFundingSource(IFundingHttpTransport transport)
        {
            _transport = transport;
        }

        /// <summary>
        /// Fetches settled funding for a USD-M exchange symbol.
        /// Возвращает итоговый фандинг для биржевого символа USD-M.
        /// </summary>
        public List<BinanceFundingEvent> GetSettled(string symbol, DateTime from, DateTime to, CancellationToken token)
        {
            List<BinanceFundingEvent> result = new List<BinanceFundingEvent>();

            long startMs = ToUnixMs(from);
            long endMs = ToUnixMs(to);
            long currentStart = startMs;

            for (int page = 0; page < 1000; page++)
            {
                string url = BaseUrl + "?symbol=" + symbol + "&startTime=" + currentStart + "&endTime=" + endMs + "&limit=1000";

                string json = _transport.Get(url, token);
                JArray array = JArray.Parse(json);

                if (array == null || array.Count == 0)
                {
                    break;
                }

                long maxTimestamp = long.MinValue;

                for (int i = 0; i < array.Count; i++)
                {
                    JObject item = array[i] as JObject;

                    if (item == null)
                    {
                        continue;
                    }

                    JToken timeToken = item["fundingTime"];
                    JToken rateToken = item["fundingRate"];

                    if (timeToken == null || rateToken == null || timeToken.Type == JTokenType.Null)
                    {
                        continue;
                    }

                    long fundingTime = timeToken.Value<long>();
                    string rateStr = rateToken.ToString();

                    decimal rate;

                    if (fundingTime == 0
                        || decimal.TryParse(rateStr, NumberStyles.Number, CultureInfo.InvariantCulture, out rate) == false)
                    {
                        continue;
                    }

                    string markStr = item["markPrice"] == null || item["markPrice"].Type == JTokenType.Null ? null : item["markPrice"].ToString();
                    string rateType = item["rateType"] == null || item["rateType"].Type == JTokenType.Null ? null : item["rateType"].ToString();

                    BinanceFundingEvent fundingEvent = new BinanceFundingEvent();
                    fundingEvent.FundingRate = rate;
                    fundingEvent.MarkPrice = ParseNullableDecimal(markStr);
                    fundingEvent.RateType = string.IsNullOrEmpty(rateType) ? "Regular" : rateType;
                    fundingEvent.EventTimeUtc = DateTimeOffset.FromUnixTimeMilliseconds(fundingTime);

                    result.Add(fundingEvent);

                    if (fundingTime > maxTimestamp)
                    {
                        maxTimestamp = fundingTime;
                    }
                }

                if (array.Count < 1000 || maxTimestamp >= endMs)
                {
                    break;
                }

                currentStart = maxTimestamp + 1;
            }

            return result;
        }

        public FundingCurrentData GetCurrent(string symbol, CancellationToken token)
        {
            string url = "https://fapi.binance.com/fapi/v1/premiumIndex?symbol=" + symbol;
            string json = _transport.Get(url, token);
            JToken root = JToken.Parse(json);
            JObject item = root as JObject;

            if (item == null)
            {
                JArray array = root as JArray;

                if (array != null && array.Count > 0)
                {
                    item = array[0] as JObject;
                }
            }

            if (item == null)
            {
                return null;
            }

            FundingCurrentData data = new FundingCurrentData();
            decimal? rate = ParseNullableDecimal(item["lastFundingRate"] == null ? null : item["lastFundingRate"].ToString());

            if (rate != null)
            {
                data.CurrentFundingRatePercent = rate.Value * 100m;
            }

            long nextFundingTime;

            if (long.TryParse(item["nextFundingTime"] == null ? null : item["nextFundingTime"].ToString(),
                NumberStyles.Integer, CultureInfo.InvariantCulture, out nextFundingTime)
                && nextFundingTime > 0)
            {
                data.NextFundingTimeUtc = DateTimeOffset.FromUnixTimeMilliseconds(nextFundingTime);
            }

            return data;
        }

        private static decimal? ParseNullableDecimal(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return null;
            }

            decimal value;

            if (decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out value))
            {
                return value;
            }

            return null;
        }

        private static long ToUnixMs(DateTime date)
        {
            return new DateTimeOffset(DateTime.SpecifyKind(date, DateTimeKind.Utc)).ToUnixTimeMilliseconds();
        }
    }
}
