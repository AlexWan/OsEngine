/*
 *Your rights to use the code are governed by this license https://github.com/AlexWan/OsEngine/blob/master/LICENSE
 *Ваши права на использование кода регулируются данной лицензией http://o-s-a.net/doc/license_simple_engine.pdf
*/

using OsEngine.Candles.Factory;
using OsEngine.Entity;
using OsEngine.Language;
using System;
using System.Collections.Generic;

namespace OsEngine.Candles.Series
{
    [Candle("TimeShiftCandle")]
    public class TimeShiftCandle : ACandlesSeriesRealization
    {
        public CandlesParameterString TimeFrameParameter;

        public CandlesParameterInt SecondsShift;

        public override void OnStateChange(CandleSeriesState state)
        {
            if (state == CandleSeriesState.Configure)
            {
                List<string> allTimeFrames = new List<string>();

                allTimeFrames.Add(TimeFrame.Sec1.ToString());
                allTimeFrames.Add(TimeFrame.Sec2.ToString());
                allTimeFrames.Add(TimeFrame.Sec5.ToString());
                allTimeFrames.Add(TimeFrame.Sec10.ToString());
                allTimeFrames.Add(TimeFrame.Sec15.ToString());
                allTimeFrames.Add(TimeFrame.Sec20.ToString());
                allTimeFrames.Add(TimeFrame.Sec30.ToString());
                allTimeFrames.Add(TimeFrame.Min1.ToString());
                allTimeFrames.Add(TimeFrame.Min2.ToString());
                allTimeFrames.Add(TimeFrame.Min3.ToString());
                allTimeFrames.Add(TimeFrame.Min5.ToString());
                allTimeFrames.Add(TimeFrame.Min10.ToString());
                allTimeFrames.Add(TimeFrame.Min15.ToString());
                allTimeFrames.Add(TimeFrame.Min20.ToString());
                allTimeFrames.Add(TimeFrame.Min30.ToString());
                allTimeFrames.Add(TimeFrame.Min45.ToString());
                allTimeFrames.Add(TimeFrame.Hour1.ToString());
                allTimeFrames.Add(TimeFrame.Hour2.ToString());
                allTimeFrames.Add(TimeFrame.Hour4.ToString());
                allTimeFrames.Add(TimeFrame.Day.ToString());

                TimeFrameParameter
                    = CreateParameterStringCollection("TimeFrame",
                    OsLocalization.Market.Label10, TimeFrame.Min30.ToString(), allTimeFrames);

                SecondsShift = CreateParameterInt("SecondsShift", OsLocalization.Market.Label123, -3);

                TimeFrame = TimeFrame.Min30;
                CreateCandlesTimes();
            }
            else if (state == CandleSeriesState.ParametersChange)
            {
                TimeFrame newTf;

                if (TryReadEnumName(TimeFrameParameter.ValueString, out newTf) == false)
                {
                    LogUnreadableTimeFrame(TimeFrameParameter.ValueString);
                }
                else
                {
                    TimeFrame = newTf;
                }

                if (CandlesAll != null)
                {
                    CandlesAll.Clear();
                }
            }
        }

        public TimeFrame TimeFrame
        {
            get { return _timeFrame; }
            set
            {
                try
                {
                    if (value != _timeFrame)
                    {

                        _timeFrame = value;
                        if (value == TimeFrame.Sec1)
                        {
                            _timeFrameSpan = new TimeSpan(0, 0, 0, 1);
                        }
                        else if (value == TimeFrame.Sec2)
                        {
                            _timeFrameSpan = new TimeSpan(0, 0, 0, 2);
                        }
                        else if (value == TimeFrame.Sec5)
                        {
                            _timeFrameSpan = new TimeSpan(0, 0, 0, 5);
                        }
                        else if (value == TimeFrame.Sec10)
                        {
                            _timeFrameSpan = new TimeSpan(0, 0, 0, 10);
                        }
                        else if (value == TimeFrame.Sec15)
                        {
                            _timeFrameSpan = new TimeSpan(0, 0, 0, 15);
                        }
                        else if (value == TimeFrame.Sec20)
                        {
                            _timeFrameSpan = new TimeSpan(0, 0, 0, 20);
                        }
                        else if (value == TimeFrame.Sec30)
                        {
                            _timeFrameSpan = new TimeSpan(0, 0, 0, 30);
                        }
                        else if (value == TimeFrame.Min1)
                        {
                            _timeFrameSpan = new TimeSpan(0, 0, 1, 0);
                        }
                        else if (value == TimeFrame.Min2)
                        {
                            _timeFrameSpan = new TimeSpan(0, 0, 2, 0);
                        }
                        else if (value == TimeFrame.Min3)
                        {
                            _timeFrameSpan = new TimeSpan(0, 0, 3, 0);
                        }
                        else if (value == TimeFrame.Min5)
                        {
                            _timeFrameSpan = new TimeSpan(0, 0, 5, 0);
                        }
                        else if (value == TimeFrame.Min10)
                        {
                            _timeFrameSpan = new TimeSpan(0, 0, 10, 0);
                        }
                        else if (value == TimeFrame.Min15)
                        {
                            _timeFrameSpan = new TimeSpan(0, 0, 15, 0);
                        }
                        else if (value == TimeFrame.Min20)
                        {
                            _timeFrameSpan = new TimeSpan(0, 0, 20, 0);
                        }
                        else if (value == TimeFrame.Min30)
                        {
                            _timeFrameSpan = new TimeSpan(0, 0, 30, 0);
                        }
                        else if (value == TimeFrame.Min45)
                        {
                            _timeFrameSpan = new TimeSpan(0, 0, 45, 0);
                        }
                        else if (value == TimeFrame.Hour1)
                        {
                            _timeFrameSpan = new TimeSpan(0, 1, 0, 0);
                        }
                        else if (value == TimeFrame.Hour2)
                        {
                            _timeFrameSpan = new TimeSpan(0, 2, 0, 0);
                        }
                        else if (value == TimeFrame.Hour4)
                        {
                            _timeFrameSpan = new TimeSpan(0, 4, 0, 0);
                        }
                        else if (value == TimeFrame.Day)
                        {
                            _timeFrameSpan = new TimeSpan(0, 24, 0, 0);
                        }

                        CreateCandlesTimes();
                    }
                }
                catch
                {
                    // ignore
                }
            }
        }
        private TimeFrame _timeFrame;

        public TimeSpan TimeFrameSpan
        {
            get { return _timeFrameSpan; }
        }
        private TimeSpan _timeFrameSpan;

        List<DateTime> _timesStartCandles = new List<DateTime>();

        private void CreateCandlesTimes()
        {
            _timesStartCandles = new List<DateTime>();

            DateTime firstCandleTime = new DateTime(2022, 1, 1, 0, 0, 0);

            _timesStartCandles.Add(firstCandleTime);

            DateTime nextCandleTime = firstCandleTime.Add(_timeFrameSpan);

            while (true)
            {
                if(nextCandleTime.Day != firstCandleTime.Day)
                {
                    break;
                }

                _timesStartCandles.Add(nextCandleTime);
                nextCandleTime = nextCandleTime.Add(_timeFrameSpan);
            }

            for(int i = 0;i < _timesStartCandles.Count;i++)
            {
                _timesStartCandles[i] = _timesStartCandles[i].AddSeconds(SecondsShift.ValueInt);
            }
        }

        // Начало свечи, в которую попадает время. Сетка повторяется каждые сутки со сдвигом SecondsShift, поэтому интервал,
        // которому принадлежит время, может начинаться в предыдущих или в следующих сутках (сдвиг > 0: [00:00, сдвиг) — хвост
        // последней свечи прошлых суток; сдвиг < 0: интервал через полночь). Берём ближайший старт не позже времени.
        private DateTime GetCandleStartTime(DateTime time)
        {
            if (_timesStartCandles.Count == 0)
            {
                return time;
            }

            // сетка равномерная: старт i-й свечи суток = сдвиг + i * таймфрейм (счёт от полуночи)
            TimeSpan shift = _timesStartCandles[0] - new DateTime(2022, 1, 1, 0, 0, 0);

            DateTime best = time;
            bool found = false;

            for (int d = -1; d <= 1; d++)
            {
                DateTime dayStart = time.Date.AddDays(d) + shift;

                if (dayStart > time)
                {
                    continue;
                }

                long index = (time - dayStart).Ticks / _timeFrameSpan.Ticks;

                if (index >= _timesStartCandles.Count)
                {
                    index = _timesStartCandles.Count - 1;
                }

                DateTime start = dayStart.AddTicks(index * _timeFrameSpan.Ticks);

                if (found == false || start > best)
                {
                    best = start;
                    found = true;
                }
            }

            return best;
        }

        public override void UpDateCandle(DateTime time, decimal price, decimal volume, bool canPushUp, Side side)
        {
            if (CandlesAll != null
                        && CandlesAll.Count > 0
                        && CandlesAll[CandlesAll.Count - 1] != null
                        &&
                        CandlesAll[CandlesAll.Count - 1].TimeStart > time)
            {
                // если пришли старые данные
                return;
            }

            if (CandlesAll == null ||
                CandlesAll.Count == 0)
            {
                // пришла первая сделка
                CandlesAll = new List<Candle>();

                DateTime timeNextCandle = GetCandleStartTime(time);

                Candle candle = new Candle()
                {
                    Close = price,
                    High = price,
                    Low = price,
                    Open = price,
                    State = CandleState.Started,
                    TimeStart = timeNextCandle,
                    Volume = volume
                };

                if (CandlesAll.Count > 0)
                {
                    candle.OpenInterest = CandlesAll[^1].OpenInterest;
                }

                CandlesAll.Add(candle);

                if (canPushUp)
                {
                    UpdateChangeCandle();
                }

                return;
            }

            if (
                  CandlesAll != null
                  && CandlesAll[CandlesAll.Count - 1].TimeStart.Add(TimeFrameSpan) <= time
               )
            {
                // если пришли данные из новой свечки

                // Последняя свеча может быть не на сетке сдвига: история с биржи после переподключения приходит с ровным временем
                // (19:15:00). При сдвиге > 0 первая сделка в [19:30:00, 19:30:00 + сдвиг) попадает в интервал сетки 19:15:00 + сдвиг -
                // это тот же период, вторая свеча за него стала бы дублем (роботы получали шаг ряда в секунды). Такую сделку
                // дописываем в последнюю свечу, пока старт по сетке не уйдёт дальше полубара от её начала.
                DateTime gridStart = GetCandleStartTime(time);

                if (gridStart < CandlesAll[CandlesAll.Count - 1].TimeStart.AddTicks(TimeFrameSpan.Ticks / 2))
                {
                    Candle last = CandlesAll[CandlesAll.Count - 1];

                    if (last.State == CandleState.Finished)
                    {
                        last.State = CandleState.Started;
                    }

                    last.Volume += volume;
                    last.Close = price;

                    if (last.High < price)
                    {
                        last.High = price;
                    }

                    if (last.Low > price)
                    {
                        last.Low = price;
                    }

                    if (canPushUp)
                    {
                        UpdateChangeCandle();
                    }

                    return;
                }

                if (CandlesAll[CandlesAll.Count - 1].State != CandleState.Finished)
                {
                    // если последнюю свечку ещё не закрыли и не отправили
                    CandlesAll[CandlesAll.Count - 1].State = CandleState.Finished;

                    if (canPushUp)
                    {
                        UpdateFinishCandle();
                    }
                }

                DateTime timeNextCandle = GetCandleStartTime(time);

                Candle newCandle = new Candle()
                {
                    Close = price,
                    High = price,
                    Low = price,
                    Open = price,
                    State = CandleState.Started,
                    TimeStart = timeNextCandle,
                    Volume = volume
                };

                if (CandlesAll.Count > 0)
                {
                    newCandle.OpenInterest = CandlesAll[^1].OpenInterest;
                }

                CandlesAll.Add(newCandle);

                if (canPushUp)
                {
                    UpdateChangeCandle();
                }

                return;
            }

            if (CandlesAll != null &&
                CandlesAll[CandlesAll.Count - 1].TimeStart <= time &&
                CandlesAll[CandlesAll.Count - 1].TimeStart.Add(TimeFrameSpan) > time)
            {
                // если пришли данные внутри свечи

                if (CandlesAll[CandlesAll.Count - 1].State == CandleState.Finished)
                {
                    CandlesAll[CandlesAll.Count - 1].State = CandleState.Started;
                }

                CandlesAll[CandlesAll.Count - 1].Volume += volume;
                CandlesAll[CandlesAll.Count - 1].Close = price;

                if (CandlesAll[CandlesAll.Count - 1].High < price)
                {
                    CandlesAll[CandlesAll.Count - 1].High = price;
                }

                if (CandlesAll[CandlesAll.Count - 1].Low > price)
                {
                    CandlesAll[CandlesAll.Count - 1].Low = price;
                }

                if (canPushUp)
                {
                    UpdateChangeCandle();
                }
            }
        }
    }
}