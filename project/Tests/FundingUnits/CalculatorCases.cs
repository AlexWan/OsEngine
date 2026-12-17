// FundingLayer шаг 3 — golden-юниты калькуляторов (без сети, без движка).
// Проверяют знак и формулу: Long/Short × Positive/Negative/Zero.
using System;
using OsEngine.Entity;
using OsEngine.Market.FundingLayer.Binance;
using OsEngine.Market.FundingLayer.Bybit;
using OsEngine.Market.FundingLayer.Moex;

namespace OsEngine.Tests.FundingUnits
{
    internal static partial class Program
    {
        private static void CaseCalculators()
        {
            Console.WriteLine("-- калькуляторы (golden long/short × +/−/0)");

            // Linear (Bybit/Binance): baseVolume=2 BTC, price=50000, rate=0.0001
            Check("L1 linear long +rate = -10",
                BybitFundingCalculator.Calculate(2m, 50000m, 0.0001m, Side.Buy) == -10m,
                "value=" + BybitFundingCalculator.Calculate(2m, 50000m, 0.0001m, Side.Buy));
            Check("L2 linear short +rate = +10",
                BybitFundingCalculator.Calculate(2m, 50000m, 0.0001m, Side.Sell) == 10m,
                "value=" + BybitFundingCalculator.Calculate(2m, 50000m, 0.0001m, Side.Sell));
            Check("L3 linear long -rate = +10",
                BybitFundingCalculator.Calculate(2m, 50000m, -0.0001m, Side.Buy) == 10m,
                "value=" + BybitFundingCalculator.Calculate(2m, 50000m, -0.0001m, Side.Buy));
            Check("L4 linear short -rate = -10",
                BybitFundingCalculator.Calculate(2m, 50000m, -0.0001m, Side.Sell) == -10m,
                "value=" + BybitFundingCalculator.Calculate(2m, 50000m, -0.0001m, Side.Sell));
            Check("L5 linear zero = 0",
                BybitFundingCalculator.Calculate(2m, 50000m, 0m, Side.Buy) == 0m,
                "value=" + BybitFundingCalculator.Calculate(2m, 50000m, 0m, Side.Buy));
            Check("L6 binance long +rate = -10",
                BinanceFundingCalculator.Calculate(2m, 50000m, 0.0001m, Side.Buy) == -10m,
                "value=" + BinanceFundingCalculator.Calculate(2m, 50000m, 0.0001m, Side.Buy));

            // MOEX: baseVolume=1000 (1 contract × lot 1000), swapRate=0.0144
            Check("M1 moex long +swap = -14.4",
                MoexFundingCalculator.Calculate(1000m, 0.0144m, Side.Buy) == -14.4m,
                "value=" + MoexFundingCalculator.Calculate(1000m, 0.0144m, Side.Buy));
            Check("M2 moex short +swap = +14.4",
                MoexFundingCalculator.Calculate(1000m, 0.0144m, Side.Sell) == 14.4m,
                "value=" + MoexFundingCalculator.Calculate(1000m, 0.0144m, Side.Sell));
            Check("M3 moex long -swap = +14.4",
                MoexFundingCalculator.Calculate(1000m, -0.0144m, Side.Buy) == 14.4m,
                "value=" + MoexFundingCalculator.Calculate(1000m, -0.0144m, Side.Buy));
            Check("M4 moex short -swap = -14.4",
                MoexFundingCalculator.Calculate(1000m, -0.0144m, Side.Sell) == -14.4m,
                "value=" + MoexFundingCalculator.Calculate(1000m, -0.0144m, Side.Sell));
            Check("M5 moex zero = 0",
                MoexFundingCalculator.Calculate(1000m, 0m, Side.Buy) == 0m,
                "value=" + MoexFundingCalculator.Calculate(1000m, 0m, Side.Buy));

            // Вариант А без лота (как дивиденды): ProfitPortfolioAbs синтетики *_funding == amount
            decimal settle = 88.59m;
            decimal swap = 0.04494m;
            decimal contracts = 2m;
            decimal moexClose = settle - swap;
            Check("V1 MOEX long OpenVolume × SwapRate / SettlePrice == amount",
                (moexClose - settle) * contracts == MoexFundingCalculator.Calculate(contracts, swap, Side.Buy)
                && Math.Abs(MoexFundingCalculator.Calculate(contracts, swap, Side.Buy) - (-2m * settle * (swap / settle))) < 1e-20m,
                "value=" + ((moexClose - settle) * contracts));
            Check("V2 MOEX short OpenVolume × SwapRate / SettlePrice == amount",
                (settle - moexClose) * contracts == MoexFundingCalculator.Calculate(contracts, swap, Side.Sell)
                && Math.Abs(MoexFundingCalculator.Calculate(contracts, swap, Side.Sell) - (2m * settle * (swap / settle))) < 1e-20m,
                "value=" + ((settle - moexClose) * contracts));

            decimal cryptoPrice = 50000m;
            decimal cryptoRate = 0.0001m;
            decimal cryptoClose = cryptoPrice * (1m - cryptoRate);
            Check("V3 Crypto long ProfitOperationAbs == amount",
                (cryptoClose - cryptoPrice) * 2m == BybitFundingCalculator.Calculate(2m, cryptoPrice, cryptoRate, Side.Buy),
                "value=" + ((cryptoClose - cryptoPrice) * 2m));
            Check("V4 Crypto short ProfitOperationAbs == amount",
                (cryptoPrice - cryptoClose) * 2m == BybitFundingCalculator.Calculate(2m, cryptoPrice, cryptoRate, Side.Sell),
                "value=" + ((cryptoPrice - cryptoClose) * 2m));
        }
    }
}
