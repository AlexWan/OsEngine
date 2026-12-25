/*
 * Your rights to use code governed by this license https://github.com/AlexWan/OsEngine/blob/master/LICENSE
 * Ваши права на использование кода регулируются данной лицензией http://o-s-a.net/doc/license_simple_engine.pdf
 */

using System;
using System.Collections.Generic;
using System.Threading;
using OsEngine.Market.FundingLayer.Binance;
using OsEngine.Market.FundingLayer.Bybit;
using OsEngine.Market.FundingLayer.Moex;
using OsEngine.Market.FundingLayer.Sources;

namespace OsEngine.Market.FundingLayer
{
    public enum FundingExchange
    {
        None,
        Moex,
        Bybit,
        Binance
    }

    public enum FundingUpdateMode
    {
        Full,
        Range,
        Incremental
    }

    /// <summary>
    /// Result of updating one security.
    /// Результат обновления одного инструмента.
    /// </summary>
    public class FundingUpdateResult
    {
        public int Inserted;

        public int Updated;

        public List<string> NoData = new List<string>();

        public bool Success;
    }

    /// <summary>
    /// Orchestrates funding download: modes, watermark + overlap, idempotent merge.
    /// Оркестрирует скачивание фандинга: режимы, водяной знак + overlap, идемпотентное слияние.
    /// </summary>
    public class FundingUpdateService
    {
        private const int IncrementalOverlapDays = 7;

        private const int InitialTradingDays = 2;

        private readonly MoexFundingStore _moexStore;

        private readonly BybitFundingStore _bybitStore;

        private readonly BinanceFundingStore _binanceStore;

        private readonly MoexFundingSource _moexSource;

        private readonly BybitFundingSource _bybitSource;

        private readonly BinanceFundingSource _binanceSource;

        public FundingUpdateService(string fundingRoot, IFundingHttpTransport transport)
        {
            _moexStore = new MoexFundingStore(fundingRoot);
            _bybitStore = new BybitFundingStore(fundingRoot);
            _binanceStore = new BinanceFundingStore(fundingRoot);
            _moexSource = new MoexFundingSource(transport);
            _bybitSource = new BybitFundingSource(transport);
            _binanceSource = new BinanceFundingSource(transport);
        }

        /// <summary>
        /// Updates one security. securityName — storage name (OsEngine name, e.g. "ADAUSDT.P" for Bybit).
        /// Обновляет один инструмент. securityName — имя в хранилище (имя OsEngine, напр. "ADAUSDT.P" для Bybit).
        /// </summary>
        public FundingUpdateResult UpdateSecurity(FundingExchange exchange, string securityName, string securityClass,
            FundingUpdateMode mode, DateTime? from, DateTime? to, CancellationToken token, bool includeCurrent = false)
        {
            if (securityName.EndsWith(".txt", StringComparison.OrdinalIgnoreCase))
            {
                securityName = securityName.Substring(0, securityName.Length - 4);
            }

            string symbol = ToExchangeSymbol(exchange, securityName);

            if (symbol == null)
            {
                return new FundingUpdateResult { Success = false }; // inverse — не качаем
            }

            DateTime rangeFrom;
            DateTime rangeTo;

            if (ResolveRange(exchange, securityName, mode, from, to, out rangeFrom, out rangeTo) == false)
            {
                return new FundingUpdateResult { Success = false };
            }

            bool overwrite = mode == FundingUpdateMode.Range || mode == FundingUpdateMode.Full;

            switch (exchange)
            {
                case FundingExchange.Moex:
                    List<MoexFundingEvent> moexEvents = _moexSource.GetSettled(symbol, rangeFrom, rangeTo, token);
                    FundingCurrentData moexCurrent = includeCurrent ? _moexSource.GetCurrent(symbol, token) : null;
                    return MergeMoex(securityName, securityClass, moexEvents, overwrite, includeCurrent, moexCurrent);

                case FundingExchange.Bybit:
                    List<BybitFundingEvent> bybitEvents = _bybitSource.GetSettled(symbol, rangeFrom, rangeTo, token);
                    FundingCurrentData bybitCurrent = includeCurrent ? _bybitSource.GetCurrent(symbol, token) : null;
                    return MergeBybit(securityName, securityClass, bybitEvents, overwrite, includeCurrent, bybitCurrent);

                case FundingExchange.Binance:
                    List<BinanceFundingEvent> binanceEvents = _binanceSource.GetSettled(symbol, rangeFrom, rangeTo, token);
                    FundingCurrentData binanceCurrent = includeCurrent ? _binanceSource.GetCurrent(symbol, token) : null;
                    return MergeBinance(securityName, securityClass, binanceEvents, overwrite, includeCurrent, binanceCurrent);
            }

            return new FundingUpdateResult { Success = false };
        }

        #region Range resolution

        private bool ResolveRange(FundingExchange exchange, string securityName, FundingUpdateMode mode,
            DateTime? from, DateTime? to, out DateTime rangeFrom, out DateTime rangeTo)
        {
            rangeFrom = DateTime.MinValue;
            rangeTo = DateTime.UtcNow;

            if (mode == FundingUpdateMode.Range)
            {
                if (from == null || to == null)
                {
                    return false;
                }

                rangeFrom = DateTime.SpecifyKind(from.Value, DateTimeKind.Utc);
                rangeTo = DateTime.SpecifyKind(to.Value, DateTimeKind.Utc);
                return true;
            }

            if (mode == FundingUpdateMode.Full)
            {
                rangeFrom = new DateTime(2019, 1, 1, 0, 0, 0, DateTimeKind.Utc);
                return true;
            }

            // Incremental
            DateTime watermark = GetWatermark(exchange, securityName);

            if (watermark == DateTime.MinValue)
            {
                rangeFrom = GetInitialWindowStart(exchange);
            }
            else
            {
                rangeFrom = watermark.AddDays(-IncrementalOverlapDays);
            }

            return true;
        }

        private DateTime GetWatermark(FundingExchange exchange, string securityName)
        {
            DateTimeOffset max = DateTimeOffset.MinValue;

            switch (exchange)
            {
                case FundingExchange.Moex:
                    MoexFundingFile moex = _moexStore.Load(securityName);

                    if (moex != null)
                    {
                        for (int i = 0; i < moex.Events.Count; i++)
                        {
                            if (moex.Events[i].EventTimeUtc > max)
                            {
                                max = moex.Events[i].EventTimeUtc;
                            }
                        }
                    }
                    break;

                case FundingExchange.Bybit:
                    BybitFundingFile bybit = _bybitStore.Load(securityName);

                    if (bybit != null)
                    {
                        for (int i = 0; i < bybit.Events.Count; i++)
                        {
                            if (bybit.Events[i].EventTimeUtc > max)
                            {
                                max = bybit.Events[i].EventTimeUtc;
                            }
                        }
                    }
                    break;

                case FundingExchange.Binance:
                    BinanceFundingFile binance = _binanceStore.Load(securityName);

                    if (binance != null)
                    {
                        for (int i = 0; i < binance.Events.Count; i++)
                        {
                            if (binance.Events[i].EventTimeUtc > max)
                            {
                                max = binance.Events[i].EventTimeUtc;
                            }
                        }
                    }
                    break;
            }

            return max == DateTimeOffset.MinValue ? DateTime.MinValue : max.UtcDateTime;
        }

        private DateTime GetInitialWindowStart(FundingExchange exchange)
        {
            DateTime now = DateTime.UtcNow;

            if (exchange == FundingExchange.Moex)
            {
                return SubtractTradingDays(now, InitialTradingDays);
            }

            return now.AddDays(-InitialTradingDays);
        }

        private DateTime SubtractTradingDays(DateTime date, int days)
        {
            DateTime result = date;
            int remaining = days;

            while (remaining > 0)
            {
                result = result.AddDays(-1);

                if (result.DayOfWeek != DayOfWeek.Saturday && result.DayOfWeek != DayOfWeek.Sunday)
                {
                    remaining--;
                }
            }

            return result;
        }

        private string ToExchangeSymbol(FundingExchange exchange, string securityName)
        {
            if (exchange == FundingExchange.Bybit)
            {
                if (securityName.EndsWith(".I", StringComparison.Ordinal))
                {
                    return null; // inverse — не начисляем и не качаем
                }

                if (securityName.EndsWith(".P", StringComparison.Ordinal))
                {
                    return securityName.Substring(0, securityName.Length - 2);
                }

                return securityName;
            }

            return securityName;
        }

        #endregion

        #region Merge

        private FundingUpdateResult MergeMoex(string securityName, string securityClass,
            List<MoexFundingEvent> fetched, bool overwrite, bool includeCurrent, FundingCurrentData current)
        {
            FundingUpdateResult result = new FundingUpdateResult();

            MoexFundingFile file = _moexStore.Load(securityName);

            if (fetched.Count == 0)
            {
                result.Success = true;

                if (file == null)
                {
                    result.NoData.Add(securityName); // данных нет — пустой файл не создаём
                }
                else if (includeCurrent)
                {
                    ApplyMoexCurrent(file, current);
                    _moexStore.Save(file);
                }

                return result;
            }

            if (overwrite || file == null)
            {
                file = new MoexFundingFile();
                file.SecurityName = securityName;
                file.SecurityClass = securityClass;
            }

            if (overwrite)
            {
                fetched.Sort(delegate (MoexFundingEvent a, MoexFundingEvent b) { return a.EventTimeUtc.CompareTo(b.EventTimeUtc); });
                file.Events = fetched;
                result.Inserted = fetched.Count;
            }
            else
            {
                Dictionary<DateTimeOffset, MoexFundingEvent> map = new Dictionary<DateTimeOffset, MoexFundingEvent>();

                for (int i = 0; i < file.Events.Count; i++)
                {
                    map[file.Events[i].EventTimeUtc] = file.Events[i];
                }

                for (int i = 0; i < fetched.Count; i++)
                {
                    if (map.ContainsKey(fetched[i].EventTimeUtc))
                    {
                        result.Updated++;
                    }
                    else
                    {
                        result.Inserted++;
                    }

                    map[fetched[i].EventTimeUtc] = fetched[i];
                }

                List<MoexFundingEvent> merged = new List<MoexFundingEvent>(map.Values);
                merged.Sort(delegate (MoexFundingEvent a, MoexFundingEvent b) { return a.EventTimeUtc.CompareTo(b.EventTimeUtc); });

                file.Events = merged;
            }

            if (includeCurrent)
            {
                ApplyMoexCurrent(file, current);
            }

            _moexStore.Save(file);

            result.Success = true;
            return result;
        }

        private FundingUpdateResult MergeBybit(string securityName, string securityClass, List<BybitFundingEvent> fetched,
            bool overwrite, bool includeCurrent, FundingCurrentData current)
        {
            FundingUpdateResult result = new FundingUpdateResult();

            BybitFundingFile file = _bybitStore.Load(securityName);

            if (fetched.Count == 0)
            {
                result.Success = true;

                if (file == null)
                {
                    result.NoData.Add(securityName); // данных нет — пустой файл не создаём
                }
                else if (includeCurrent)
                {
                    ApplyBybitCurrent(file, current);
                    _bybitStore.Save(file);
                }

                return result;
            }

            if (overwrite || file == null)
            {
                file = new BybitFundingFile();
                file.SecurityName = securityName;
                file.SecurityClass = securityClass;
            }

            if (overwrite)
            {
                fetched.Sort(delegate (BybitFundingEvent a, BybitFundingEvent b) { return a.EventTimeUtc.CompareTo(b.EventTimeUtc); });
                file.Events = fetched;
                result.Inserted = fetched.Count;
            }
            else
            {
                Dictionary<DateTimeOffset, BybitFundingEvent> map = new Dictionary<DateTimeOffset, BybitFundingEvent>();

                for (int i = 0; i < file.Events.Count; i++)
                {
                    map[file.Events[i].EventTimeUtc] = file.Events[i];
                }

                for (int i = 0; i < fetched.Count; i++)
                {
                    if (map.ContainsKey(fetched[i].EventTimeUtc))
                    {
                        result.Updated++;
                    }
                    else
                    {
                        result.Inserted++;
                    }

                    map[fetched[i].EventTimeUtc] = fetched[i];
                }

                List<BybitFundingEvent> merged = new List<BybitFundingEvent>(map.Values);
                merged.Sort(delegate (BybitFundingEvent a, BybitFundingEvent b) { return a.EventTimeUtc.CompareTo(b.EventTimeUtc); });

                file.Events = merged;
            }

            if (includeCurrent)
            {
                ApplyBybitCurrent(file, current);
            }

            _bybitStore.Save(file);

            result.Success = true;
            return result;
        }

        private FundingUpdateResult MergeBinance(string securityName, string securityClass, List<BinanceFundingEvent> fetched,
            bool overwrite, bool includeCurrent, FundingCurrentData current)
        {
            FundingUpdateResult result = new FundingUpdateResult();

            BinanceFundingFile file = _binanceStore.Load(securityName);

            if (fetched.Count == 0)
            {
                result.Success = true;

                if (file == null)
                {
                    result.NoData.Add(securityName); // данных нет — пустой файл не создаём
                }
                else if (includeCurrent)
                {
                    ApplyBinanceCurrent(file, current);
                    _binanceStore.Save(file);
                }

                return result;
            }

            if (overwrite || file == null)
            {
                file = new BinanceFundingFile();
                file.SecurityName = securityName;
                file.SecurityClass = securityClass;
            }

            if (overwrite)
            {
                fetched.Sort(delegate (BinanceFundingEvent a, BinanceFundingEvent b) { return a.EventTimeUtc.CompareTo(b.EventTimeUtc); });
                file.Events = fetched;
                result.Inserted = fetched.Count;
            }
            else
            {
                Dictionary<DateTimeOffset, BinanceFundingEvent> map = new Dictionary<DateTimeOffset, BinanceFundingEvent>();

                for (int i = 0; i < file.Events.Count; i++)
                {
                    map[file.Events[i].EventTimeUtc] = file.Events[i];
                }

                for (int i = 0; i < fetched.Count; i++)
                {
                    if (map.ContainsKey(fetched[i].EventTimeUtc))
                    {
                        result.Updated++;
                    }
                    else
                    {
                        result.Inserted++;
                    }

                    map[fetched[i].EventTimeUtc] = fetched[i];
                }

                List<BinanceFundingEvent> merged = new List<BinanceFundingEvent>(map.Values);
                merged.Sort(delegate (BinanceFundingEvent a, BinanceFundingEvent b) { return a.EventTimeUtc.CompareTo(b.EventTimeUtc); });

                file.Events = merged;
            }

            if (includeCurrent)
            {
                ApplyBinanceCurrent(file, current);
            }

            _binanceStore.Save(file);

            result.Success = true;
            return result;
        }

        private void ApplyMoexCurrent(MoexFundingFile file, FundingCurrentData current)
        {
            List<DateTimeOffset> times = new List<DateTimeOffset>();

            for (int i = 0; i < file.Events.Count; i++)
            {
                times.Add(file.Events[i].EventTimeUtc);
            }

            DateTimeOffset? previous;
            int? interval;
            GetPreviousAndInterval(times, out previous, out interval);
            file.PreviousFundingTimeUtc = previous;

            if (current == null)
            {
                return;
            }

            file.NextFundingTimeUtc = current.NextFundingTimeUtc;
            file.CurrentFundingRatePercent = current.CurrentFundingRatePercent;
            file.FundingIntervalMinutes = current.FundingIntervalMinutes ?? interval;
        }

        private void ApplyBybitCurrent(BybitFundingFile file, FundingCurrentData current)
        {
            List<DateTimeOffset> times = new List<DateTimeOffset>();

            for (int i = 0; i < file.Events.Count; i++)
            {
                times.Add(file.Events[i].EventTimeUtc);
            }

            DateTimeOffset? previous;
            int? interval;
            GetPreviousAndInterval(times, out previous, out interval);
            file.PreviousFundingTimeUtc = previous;

            if (current == null)
            {
                return;
            }

            file.NextFundingTimeUtc = current.NextFundingTimeUtc;
            file.CurrentFundingRatePercent = current.CurrentFundingRatePercent;
            file.FundingIntervalMinutes = current.FundingIntervalMinutes ?? interval;
        }

        private void ApplyBinanceCurrent(BinanceFundingFile file, FundingCurrentData current)
        {
            List<DateTimeOffset> times = new List<DateTimeOffset>();

            for (int i = 0; i < file.Events.Count; i++)
            {
                times.Add(file.Events[i].EventTimeUtc);
            }

            DateTimeOffset? previous;
            int? interval;
            GetPreviousAndInterval(times, out previous, out interval);
            file.PreviousFundingTimeUtc = previous;

            if (current == null)
            {
                return;
            }

            file.NextFundingTimeUtc = current.NextFundingTimeUtc;
            file.CurrentFundingRatePercent = current.CurrentFundingRatePercent;
            file.FundingIntervalMinutes = current.FundingIntervalMinutes ?? interval;
        }

        private static void GetPreviousAndInterval(List<DateTimeOffset> times,
            out DateTimeOffset? previous, out int? interval)
        {
            DateTimeOffset latest = DateTimeOffset.MinValue;
            DateTimeOffset prior = DateTimeOffset.MinValue;

            for (int i = 0; i < times.Count; i++)
            {
                DateTimeOffset time = times[i];

                if (time > latest)
                {
                    prior = latest;
                    latest = time;
                }
                else if (time < latest && time > prior)
                {
                    prior = time;
                }
            }

            previous = latest == DateTimeOffset.MinValue ? null : latest;
            interval = null;

            if (latest != DateTimeOffset.MinValue && prior != DateTimeOffset.MinValue)
            {
                double minutes = (latest - prior).TotalMinutes;

                if (minutes > 0 && minutes <= int.MaxValue)
                {
                    interval = (int)Math.Round(minutes);
                }
            }
        }

        #endregion
    }
}
