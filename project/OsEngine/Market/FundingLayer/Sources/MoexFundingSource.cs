/*
 * Your rights to use code governed by this license https://github.com/AlexWan/OsEngine/blob/master/LICENSE
 * Ваши права на использование кода регулируются данной лицензией http://o-s-a.net/doc/license_simple_engine.pdf
 */

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using Newtonsoft.Json.Linq;
using OsEngine.Market.FundingLayer.Moex;

namespace OsEngine.Market.FundingLayer.Sources
{
    /// <summary>
    /// MOEX ISS source of settled funding (SWAPRATE) for perpetual futures.
    /// Источник итогового фандинга (SWAPRATE) MOEX ISS для бессрочных фьючерсов.
    /// </summary>
    public class MoexFundingSource
    {
        private const string BaseUrl = "https://iss.moex.com/iss/history/engines/futures/markets/forts/securities/";

        private readonly IFundingHttpTransport _transport;

        public MoexFundingSource(IFundingHttpTransport transport)
        {
            _transport = transport;
        }

        /// <summary>
        /// Fetches settled SWAPRATE events for a SECID in the inclusive date range.
        /// Возвращает итоговые события SWAPRATE для SECID в диапазоне дат включительно.
        /// </summary>
        public List<MoexFundingEvent> GetSettled(string secid, DateTime from, DateTime to, CancellationToken token)
        {
            List<MoexFundingEvent> result = new List<MoexFundingEvent>();

            int start = 0;

            for (int page = 0; page < 1000; page++)
            {
                string url = BaseUrl + secid + ".json" +
                    "?from=" + from.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) +
                    "&till=" + to.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) +
                    "&history.columns=BOARDID,TRADEDATE,SECID,SWAPRATE,SWAPRATE_CURR,SETTLEPRICE" +
                    "&start=" + start;

                string json = _transport.Get(url, token);
                JObject root = JObject.Parse(json);
                JObject history = root["history"] as JObject;

                if (history == null)
                {
                    break;
                }

                JArray columns = history["columns"] as JArray;
                JArray data = history["data"] as JArray;

                if (data == null || data.Count == 0)
                {
                    break;
                }

                int tradeDateIndex = ColumnIndex(columns, "TRADEDATE");
                int swapRateIndex = ColumnIndex(columns, "SWAPRATE");
                int settlePriceIndex = ColumnIndex(columns, "SETTLEPRICE");

                for (int i = 0; i < data.Count; i++)
                {
                    JArray row = data[i] as JArray;

                    if (row == null)
                    {
                        continue;
                    }

                    string tradeDateStr = RowValue(row, tradeDateIndex);
                    decimal? swapRate = RowDecimal(row, swapRateIndex);

                    if (string.IsNullOrEmpty(tradeDateStr) || swapRate == null)
                    {
                        continue;
                    }

                    DateTime tradeDate;

                    if (DateTime.TryParseExact(tradeDateStr, "yyyy-MM-dd", CultureInfo.InvariantCulture,
                        DateTimeStyles.None, out tradeDate) == false)
                    {
                        continue;
                    }

                    MoexFundingEvent fundingEvent = new MoexFundingEvent();
                    fundingEvent.TradeDate = tradeDateStr;
                    fundingEvent.SwapRate = swapRate.Value;
                    fundingEvent.SettlePrice = RowDecimal(row, settlePriceIndex);
                    fundingEvent.EventTimeUtc = MoexClearingToUtc(tradeDate);

                    if (fundingEvent.SettlePrice != null && fundingEvent.SettlePrice.Value > 0)
                    {
                        fundingEvent.FundingRate = fundingEvent.SwapRate / fundingEvent.SettlePrice.Value;
                    }

                    result.Add(fundingEvent);
                }

                start += data.Count;

                if (data.Count < 500)
                {
                    break; // ISS отдаёт до 500 строк на страницу
                }
            }

            return result;
        }

        /// <summary>
        /// MOEX evening clearing (19:00 MSK) of the trade date, normalised to UTC. MSK is fixed UTC+3.
        /// Вечерний клиринг MOEX (19:00 МСК) торговой даты, нормализовано в UTC. МСК — фиксированный UTC+3.
        /// </summary>
        public static DateTimeOffset MoexClearingToUtc(DateTime tradeDate)
        {
            DateTimeOffset msk = new DateTimeOffset(tradeDate.Year, tradeDate.Month, tradeDate.Day, 19, 0, 0, TimeSpan.FromHours(3));
            return msk.ToUniversalTime();
        }

        private static int ColumnIndex(JArray columns, string name)
        {
            for (int i = 0; i < columns.Count; i++)
            {
                if (columns[i].ToString() == name)
                {
                    return i;
                }
            }

            return -1;
        }

        private static string RowValue(JArray row, int index)
        {
            if (index < 0 || index >= row.Count)
            {
                return null;
            }

            JToken token = row[index];

            if (token == null || token.Type == JTokenType.Null)
            {
                return null;
            }

            return token.ToString();
        }

        private static decimal? RowDecimal(JArray row, int index)
        {
            if (index < 0 || index >= row.Count)
            {
                return null;
            }

            JToken token = row[index];

            if (token == null || token.Type == JTokenType.Null)
            {
                return null;
            }

            if (token.Type == JTokenType.String)
            {
                string text = token.ToString();

                if (text.Length == 0)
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

            if (token.Type == JTokenType.Integer || token.Type == JTokenType.Float)
            {
                // числовой токен конвертируем напрямую, без культуры (token.ToString() в ru-RU даёт запятую)
                return token.Value<decimal>();
            }

            return null;
        }
    }
}
