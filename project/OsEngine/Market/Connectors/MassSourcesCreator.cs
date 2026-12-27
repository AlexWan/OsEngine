/*
 * Your rights to use code governed by this license https://github.com/AlexWan/OsEngine/blob/master/LICENSE
 * Ваши права на использование кода регулируются данной лицензией http://o-s-a.net/doc/license_simple_engine.pdf
*/

using System;
using System.Collections.Generic;
using OsEngine.Candles;
using OsEngine.Candles.Series;
using OsEngine.Entity;
using OsEngine.Language;


namespace OsEngine.Market.Connectors
{
    public class MassSourcesCreator
    {
        public string GetSaveString()
        {
            string result = "";
            result += PortfolioName + "\n";
            result += SecuritiesClass + "\n";
            result += TimeFrame + "\n";
            result += ServerType + "&" + ServerName + "\n";
            result += EmulatorIsOn + "\n";
            result += CandleMarketDataType + 
                "&" + MarketDepthBuildMaxSpreadIsOn.ToString() + 
                "&" + MarketDepthBuildMaxSpread +"\n";

            result += CommissionType + "\n";
            result += CommissionValue + "\n";
            result += SaveTradesInCandles + "\n";
            result += CandleCreateMethodType + "\n";
            result += CandleSeriesRealization.GetSaveString() + "\n";

            for (int i = 0; i < SecuritiesNames.Count; i++)
            {
                result += SecuritiesNames[i].GetSaveStr() + "\n";
            }

            return result;
        }

        public void LoadFromString(string saveStr)
        {
            string normalized = saveStr.Replace("\r\n", "\n").TrimEnd('\r');
            string[] values = normalized.Split('\n');

            TimeFrame parsedTimeFrame;
            if (TryReadEnumName(values[2], out parsedTimeFrame) == false)
            {
                throw CreateDamagedProfileException("Eng:Settings file is damaged. Cannot read time frame_Ru:Файл настроек повреждён. Не читается таймфрейм_", "TimeFrame", values[2]);
            }

            ServerType parsedServerType;
            string serverTypeName = values[3].Split('&')[0];
            if (TryReadEnumName(serverTypeName, out parsedServerType) == false)
            {
                throw CreateDamagedProfileException("Eng:Settings file is damaged. Cannot read server type_Ru:Файл настроек повреждён. Не читается тип сервера_", "ServerType", serverTypeName);
            }

            CandleMarketDataType parsedMarketDataType;
            string marketDataTypeName = values[5].Split('&')[0];
            if (TryReadEnumName(marketDataTypeName, out parsedMarketDataType) == false)
            {
                throw CreateDamagedProfileException("Eng:Settings file is damaged. Cannot read candle market data type_Ru:Файл настроек повреждён. Не читается тип данных для свечей_", "CandleMarketDataType", marketDataTypeName);
            }

            CommissionType parsedCommissionType;
            if (TryReadEnumName(values[6], out parsedCommissionType) == false)
            {
                throw CreateDamagedProfileException("Eng:Settings file is damaged. Cannot read commission type_Ru:Файл настроек повреждён. Не читается тип комиссии_", "CommissionType", values[6]);
            }

            PortfolioName = values[0];
            SecuritiesClass = values[1];
            TimeFrame = parsedTimeFrame;

            ServerType = parsedServerType;

            if(values[3].Split('&').Length > 1)
            {
                ServerName = values[3].Split('&')[1];
            }
            else
            {
                ServerName = ServerType.ToString();
            }

            EmulatorIsOn = Convert.ToBoolean(values[4]);

            string[] candleMarketDataType = values[5].Split("&");

            CandleMarketDataType = parsedMarketDataType;

            if(candleMarketDataType.Length > 1)
            {
                MarketDepthBuildMaxSpreadIsOn = Convert.ToBoolean(candleMarketDataType[1]);
                MarketDepthBuildMaxSpread = candleMarketDataType[2].ToDecimal();
            }

            CommissionType = parsedCommissionType;
            CommissionValue = values[7].ToDecimal();
            SaveTradesInCandles = Convert.ToBoolean(values[8]);
            CandleCreateMethodType = values[9];
            CandleSeriesRealization.SetSaveString(values[10]);

            for (int i = 11; i < values.Length; i++)
            {
                string value = values[i];
                if (string.IsNullOrEmpty(value))
                {
                    continue;
                }

                if (value == "\r")
                {
                    break;
                }

                ActivatedSecurity curSec = new ActivatedSecurity();
                curSec.SetFromStr(value);

                SecuritiesNames.Add(curSec);
            }
        }

        private static bool TryReadEnumName<T>(string raw, out T value) where T : struct
        {
            value = default(T);

            if (string.IsNullOrWhiteSpace(raw))
            {
                return false;
            }

            object parsed;

            if (Enum.TryParse(typeof(T), raw.Trim(), true, out parsed) == false
                || parsed == null)
            {
                return false;
            }

            value = (T)parsed;
            return true;
        }

        private static Exception CreateDamagedProfileException(string locString, string enumName, string raw)
        {
            string value = (raw ?? string.Empty).Replace("\r", string.Empty).Replace("\n", string.Empty);

            if (value.Length > 50)
            {
                value = value.Substring(0, 50);
            }

            return new Exception(OsLocalization.ConvertToLocString(locString) + " Field=" + enumName + ", Value=" + value);
        }

        public MassSourcesCreator(StartProgram startProgram)
        {
            _startProgram = startProgram;

            CandleSeriesRealization = CandleFactory.CreateCandleSeriesRealization("Simple");
            CandleSeriesRealization.Init(startProgram);
            _candleCreateMethodType = "Simple";
        }

        public ACandlesSeriesRealization CandleSeriesRealization;

        public StartProgram StartProgram
        {
            get { return _startProgram; }
        }
        private StartProgram _startProgram;

        public string PortfolioName;

        public string SecuritiesClass;

        public List<ActivatedSecurity> SecuritiesNames = new List<ActivatedSecurity>();

        public TimeFrame TimeFrame = TimeFrame.Min1;

        public ServerType ServerType;

        public string ServerName;

        public bool EmulatorIsOn;

        public CandleMarketDataType CandleMarketDataType;

        public string CandleCreateMethodType
        {
            get
            {
                return _candleCreateMethodType;
            }
            set
            {
                string newType = value;

                if (newType == _candleCreateMethodType)
                {
                    return;
                }

                // Factory returns null on unknown type. Create the replacement before discarding the current one.
                ACandlesSeriesRealization next = CandleFactory.CreateCandleSeriesRealization(newType);

                if (next == null)
                {
                    return;
                }

                if (CandleSeriesRealization != null)
                {
                    CandleSeriesRealization.Delete();
                    CandleSeriesRealization = null;
                }
                _candleCreateMethodType = newType;
                CandleSeriesRealization = next;
                CandleSeriesRealization.Init(_startProgram);
            }
        }
        private string _candleCreateMethodType;

        public CommissionType CommissionType;

        public decimal CommissionValue;

        public bool SaveTradesInCandles;

        public bool MarketDepthBuildMaxSpreadIsOn;

        public decimal MarketDepthBuildMaxSpread = 0.5m;

    }

    public class ActivatedSecurity
    {

        public string SecurityName;

        public string SecurityClass;

        public bool IsOn;

        public string GetSaveStr()
        {
            string result = "";

            result += SecurityName + "^" + SecurityClass + "^" + IsOn;

            return result;
        }

        public void SetFromStr(string str)
        {
            string[] strArray = str.Split('^');

            SecurityName = strArray[0];
            SecurityClass = strArray[1];
            IsOn = Convert.ToBoolean(strArray[2]);

        }
    }
}