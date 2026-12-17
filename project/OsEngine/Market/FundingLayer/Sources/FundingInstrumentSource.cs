/*
 * Your rights to use code governed by this license https://github.com/AlexWan/OsEngine/blob/master/LICENSE
 * Ваши права на использование кода регулируются данной лицензией http://o-s-a.net/doc/license_simple_engine.pdf
 */

using System;
using System.Collections.Generic;
using System.Threading;
using Newtonsoft.Json.Linq;

namespace OsEngine.Market.FundingLayer.Sources
{
    /// <summary>
    /// Perpetual futures instrument available for funding download.
    /// Бессрочный фьючерс, доступный для скачивания фандинга.
    /// </summary>
    public class FundingInstrumentInfo
    {
        public string Name;
    }

    /// <summary>
    /// Fetches the full list of linear perpetual futures for a funding exchange via public HTTP APIs.
    /// Возвращает полный список линейных бессрочных фьючерсов выбранной биржи через публичные HTTP API.
    /// </summary>
    public class FundingInstrumentSource
    {
        private readonly IFundingHttpTransport _transport;

        public FundingInstrumentSource(IFundingHttpTransport transport)
        {
            _transport = transport;
        }

        public List<FundingInstrumentInfo> GetPerpetuals(FundingExchange exchange, CancellationToken token)
        {
            for (int attempt = 1; attempt <= 3; attempt++)
            {
                token.ThrowIfCancellationRequested();

                try
                {
                    List<FundingInstrumentInfo> raw;

                    switch (exchange)
                    {
                        case FundingExchange.Moex: raw = GetMoexPerpetuals(token); break;
                        case FundingExchange.Bybit: raw = GetBybitPerpetuals(token); break;
                        case FundingExchange.Binance: raw = GetBinancePerpetuals(token); break;
                        default: raw = new List<FundingInstrumentInfo>(); break;
                    }

                    return DeduplicateByName(raw);
                }
                catch (Exception error)
                {
                    if (token.IsCancellationRequested)
                    {
                        throw;
                    }

                    if (attempt >= 3)
                    {
                        throw;
                    }

                    WaitBeforeRetry(token);
                }
            }

            throw new InvalidOperationException("Failed to load funding instruments for " + exchange);
        }

        private static void WaitBeforeRetry(CancellationToken token)
        {
            if (token.WaitHandle == null)
            {
                Thread.Sleep(2000);
                return;
            }

            if (token.WaitHandle.WaitOne(2000))
            {
                token.ThrowIfCancellationRequested();
            }
        }

        private List<FundingInstrumentInfo> GetMoexPerpetuals(CancellationToken token)
        {
            List<FundingInstrumentInfo> result = new List<FundingInstrumentInfo>();

            // ISS board endpoint returns the whole board at once and ignores start/limit
            string url = "https://iss.moex.com/iss/engines/futures/markets/forts/boards/RFUD/securities.json" +
                "?securities.columns=SECID&marketdata.columns=SECID";

            JObject root = JObject.Parse(_transport.Get(url, token));
            JObject securities = root["securities"] as JObject;

            if (securities == null)
            {
                return result;
            }

            JArray columns = securities["columns"] as JArray;
            JArray data = securities["data"] as JArray;

            if (columns == null || data == null || data.Count == 0)
            {
                return result;
            }

            int secIdIndex = ColumnIndex(columns, "SECID");

            for (int i = 0; i < data.Count; i++)
            {
                JArray row = data[i] as JArray;

                if (row == null || secIdIndex < 0 || secIdIndex >= row.Count)
                {
                    continue;
                }

                string secId = row[secIdIndex]?.ToString();

                // MOEX perpetual futures on RFUD end with F, dated futures end with the year digit
                if (string.IsNullOrEmpty(secId) || char.IsDigit(secId[secId.Length - 1]))
                {
                    continue;
                }

                FundingInstrumentInfo info = new FundingInstrumentInfo();
                info.Name = secId;
                result.Add(info);
            }

            return result;
        }

        private List<FundingInstrumentInfo> GetBybitPerpetuals(CancellationToken token)
        {
            List<FundingInstrumentInfo> result = new List<FundingInstrumentInfo>();
            string cursor = "";

            for (int page = 0; page < 20; page++)
            {
                string url = "https://api.bybit.com/v5/market/instruments-info?category=linear&limit=1000";

                if (string.IsNullOrEmpty(cursor) == false)
                {
                    url += "&cursor=" + Uri.EscapeDataString(cursor);
                }

                JObject root = JObject.Parse(_transport.Get(url, token));
                JObject body = root["result"] as JObject;
                JArray list = body?["list"] as JArray;

                if (list == null)
                {
                    break;
                }

                for (int i = 0; i < list.Count; i++)
                {
                    JObject item = list[i] as JObject;

                    if (item == null)
                    {
                        continue;
                    }

                    string contractType = item["contractType"]?.ToString();
                    string quoteCoin = item["quoteCoin"]?.ToString();
                    string status = item["status"]?.ToString();
                    string symbol = item["symbol"]?.ToString();

                    if (contractType != "LinearPerpetual" || quoteCoin != "USDT"
                        || status != "Trading" || string.IsNullOrEmpty(symbol))
                    {
                        continue;
                    }

                    FundingInstrumentInfo info = new FundingInstrumentInfo();
                    info.Name = symbol + ".P";
                    result.Add(info);
                }

                cursor = body["nextPageCursor"]?.ToString();

                if (string.IsNullOrEmpty(cursor))
                {
                    break;
                }
            }

            return result;
        }

        private List<FundingInstrumentInfo> GetBinancePerpetuals(CancellationToken token)
        {
            List<FundingInstrumentInfo> result = new List<FundingInstrumentInfo>();

            string url = "https://fapi.binance.com/fapi/v1/exchangeInfo";
            JObject root = JObject.Parse(_transport.Get(url, token));
            JArray symbols = root["symbols"] as JArray;

            if (symbols == null)
            {
                return result;
            }

            for (int i = 0; i < symbols.Count; i++)
            {
                JObject item = symbols[i] as JObject;

                if (item == null)
                {
                    continue;
                }

                string contractType = item["contractType"]?.ToString();
                string quoteAsset = item["quoteAsset"]?.ToString();
                string status = item["status"]?.ToString();
                string symbol = item["symbol"]?.ToString();

                if (contractType != "PERPETUAL" || quoteAsset != "USDT"
                    || status != "TRADING" || string.IsNullOrEmpty(symbol))
                {
                    continue;
                }

                FundingInstrumentInfo info = new FundingInstrumentInfo();
                info.Name = symbol;
                result.Add(info);
            }

            return result;
        }

        private static List<FundingInstrumentInfo> DeduplicateByName(List<FundingInstrumentInfo> source)
        {
            List<FundingInstrumentInfo> result = new List<FundingInstrumentInfo>();
            HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);

            for (int i = 0; i < source.Count; i++)
            {
                FundingInstrumentInfo info = source[i];

                if (info == null || string.IsNullOrEmpty(info.Name))
                {
                    continue;
                }

                if (seen.Add(info.Name))
                {
                    result.Add(info);
                }
            }

            return result;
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
    }
}
