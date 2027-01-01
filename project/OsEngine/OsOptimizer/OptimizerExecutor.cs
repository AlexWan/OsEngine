/*
 * Your rights to use code governed by this license https://github.com/AlexWan/OsEngine/blob/master/LICENSE
 * Ваши права на использование кода регулируются данной лицензией http://o-s-a.net/doc/license_simple_engine.pdf
*/

using OsEngine.Entity;
using OsEngine.Indicators;
using OsEngine.Language;
using OsEngine.Logging;
using OsEngine.Market;
using OsEngine.Market.Connectors;
using OsEngine.Market.Servers.Optimizer;
using OsEngine.Market.Servers.Tester;
using OsEngine.OsOptimizer.OptimizerEntity;
using OsEngine.OsTrader.Panels;
using OsEngine.OsTrader.Panels.Tab;
using System;
using System.Collections.Generic;
using System.Threading;

namespace OsEngine.OsOptimizer
{
    public class OptimizerExecutor
    {
        #region Service

        public OptimizerExecutor(OptimizerMaster master)
        {
            _master = master;

            _asyncBotFactory = new AsyncBotFactory();
            _asyncBotFactory.LogMessageEvent += SendLogMessage;
        }

        private OptimizerMaster _master;

        private AsyncBotFactory _asyncBotFactory;

        /// <summary>
        /// Источники, уже пропущенные с предупреждением в этом прогоне (ключ = текст + имя источника).
        /// Конфигурация табов за прогон не меняется, поэтому повторный пропуск того же источника
        /// на следующей итерации — не событие, молчим. Сбрасывается в Start(); путь TestBot
        /// (:1357, одиночные тесты) сброс не делает — после первого теста молчит, принято осознанно.
        /// </summary>
        private HashSet<string> _skippedSourceWarnings = new HashSet<string>();

        public bool Start(List<bool> parametersOn, List<IIStrategyParameter> parameters)
        {
            if (parameters == null || parametersOn == null)
            {
                SendLogMessage(OsLocalization.Optimizer.Message44, LogMessageType.System);
                return false;
            }

            if (_primeThreadWorker != null)
            {
                SendLogMessage(OsLocalization.Optimizer.Message1, LogMessageType.System);
                return false;
            }
            _parametersOn = parametersOn;
            _parameters = parameters;

            // чистим кэш индикаторов при любом старте оптимизации, не только из UI
            AindicatorCacheServer.Clear();

            SendLogMessage(OsLocalization.Optimizer.Message2, LogMessageType.System);

            _needToStop = false;
            _servers = new List<OptimizerServer>();
            // Start recreates _servers. Servers that never reach a removal point (successful TestBot) must not survive here
            _serverLogHandlers.Clear();
            _countAllServersMax = 0;
            _countAllServersEndTest = 0;
            _serverNum = 1;
            _testBotsTime.Clear();
            // сброс до старта прайм-потона: доступ к набору закрыт гейтом _primeThreadWorker
            // (:47 от повторного Start, TestBot :1345 от одновременной работы) — потоки тут ещё не гонят
            _skippedSourceWarnings.Clear();
            _master.Storage.ResetEmptySourceWarnings();

            // Publication re-validates under the master leaf lock, the same lock ResetDataPeriods holds for the phase swap
            bool started = false;
            bool duplicate = false;
            bool phasesResetWhileStarting = false;

            lock (_master.FazesMutationLocker)
            {
                if (_primeThreadWorker != null)
                {
                    duplicate = true;
                }
                else
                {
                    List<OptimizerFaze> fazesAtStart = _master.Fazes;
                    if (fazesAtStart == null || fazesAtStart.Count == 0)
                    {
                        phasesResetWhileStarting = true;
                    }
                    else
                    {
                        _primeThreadWorker = new Thread(PrimeThreadWorkerPlace);
                        _primeThreadWorker.Name = "OptimizerExecutorThread";
                        _primeThreadWorker.IsBackground = true;
                        try
                        {
                            _primeThreadWorker.Start();
                            started = true;
                        }
                        catch
                        {
                            // A thread that never started would hold the slot and keep IsRunning true forever
                            _primeThreadWorker = null;
                            _needToStop = true;
                            throw;
                        }
                    }
                }
            }

            if (duplicate)
            {
                SendLogMessage(OsLocalization.Optimizer.Message1, LogMessageType.System);
                return false;
            }

            if (phasesResetWhileStarting)
            {
                SendLogMessage("Optimizer start refused: phases were reset while starting; rebuild phases and start again", LogMessageType.System);
                return false;
            }

            return started;
        }

        public void Stop()
        {
            _needToStop = true;
            _asyncBotFactory.NeedToStop = true;
            SendLogMessage(OsLocalization.Optimizer.Message3, LogMessageType.System);
        }

        private bool _needToStop;

        #endregion

        #region Optimization algorithm

        private void PrimeThreadWorkerPlace()
        {
            // readyFired=true строго перед каждым invoke — иначе бросок хендлера на штатном
            // invoke утонет в этом catch и даст второй invoke
            bool readyFired = false;

            try
            {
                ReportsToFazes = new List<OptimizerFazeReport>();

                int countBots = BotCountOneFaze(_parameters, _parametersOn);

                _countAllServersMax = countBots * (_master.IterationCount * 2);

                if (_master.LastInSample)
                {
                    _countAllServersMax = _countAllServersMax - countBots;
                }

                SendLogMessage(OsLocalization.Optimizer.Message4 + _countAllServersMax, LogMessageType.System);

                DateTime timeStart = DateTime.Now;

                // One snapshot per run so a later list replacement cannot shift loop indices mid-iteration
                List<OptimizerFaze> fazes = _master.Fazes;

                for (int i = 0; i < fazes.Count; i++)
                {
                    if (_needToStop)
                    {
                        readyFired = true;
                        TestReadyEvent?.Invoke(ReportsToFazes);
                        return;
                    }

                    if (fazes[i].TypeFaze == OptimizerFazeType.InSample)
                    {
                        OptimizerFazeReport report = new OptimizerFazeReport();
                        report.Faze = fazes[i];

                        ReportsToFazes.Add(report);

                        StartAsuncBotFactoryInSample(countBots, _master.StrategyName, _master.IsScript, "InSample");

                        StartOptimizeFazeInSample(fazes[i], report, _parameters, _parametersOn);

                        EndOfFazeFiltration(ReportsToFazes[ReportsToFazes.Count - 1]);
                    }
                    else
                    {

                        SendLogMessage("ReportsCount " + ReportsToFazes[ReportsToFazes.Count - 1].Reports.Count.ToString(), LogMessageType.System);

                        OptimizerFazeReport report = new OptimizerFazeReport();
                        report.Faze = fazes[i];

                        ReportsToFazes.Add(report);

                        StartAsuncBotFactoryOutOfSample(ReportsToFazes[ReportsToFazes.Count - 2], _master.StrategyName, _master.IsScript, "OutOfSample");

                        StartOptimizeFazeOutOfSample(report, ReportsToFazes[ReportsToFazes.Count - 2]);
                    }
                }

                GC.Collect();
                GC.WaitForPendingFinalizers();
                GC.Collect();

                TimeSpan time = DateTime.Now - timeStart;

                SendLogMessage(OsLocalization.Optimizer.Message7, LogMessageType.System);
                SendLogMessage("Total test time = " + time.ToString(), LogMessageType.System);

                readyFired = true;
                TestReadyEvent?.Invoke(ReportsToFazes);
            }
            catch (Exception ex)
            {
                SendLogMessage(ex.ToString(), LogMessageType.Error);
                if (!readyFired)
                {
                    // доставка частичных результатов по образцу выхода по Stop(); бросок хендлера
                    // из catch наружу не выпускаем
                    readyFired = true;
                    try { TestReadyEvent?.Invoke(ReportsToFazes); }
                    catch { }
                }
            }
            finally
            {
                // Single release point; ownership guard keeps a lagging release from clearing a newer run's slot
                if (ReferenceEquals(_primeThreadWorker, Thread.CurrentThread))
                {
                    _primeThreadWorker = null;
                }
            }

            return;
        }

        private void StartAsuncBotFactoryInSample(int botCount, string botType, bool isScript, string faze)
        {
            List<string> botNames = new List<string>();
            int startServerIndex = _serverNum;

            for (int i = 0; i < botCount; i++)
            {
                string botName = (startServerIndex + i) + " OpT " + faze;
                botNames.Add(botName);
            }

            _asyncBotFactory.CreateNewBots(botNames, botType, isScript, StartProgram.IsOsOptimizer);
        }

        private void StartAsuncBotFactoryOutOfSample(OptimizerFazeReport reportFiltered, string botType, bool isScript, string faze)
        {
            List<string> botNames = new List<string>();

            for (int i = 0; i < reportFiltered.Reports.Count; i++)
            {
                if (reportFiltered.Reports[i] == null)
                {
                    reportFiltered.Reports.RemoveAt(i);
                    i--;
                    continue;
                }

                string botName = reportFiltered.Reports[i].BotName.Replace(" InSample", "") + " OutOfSample";
                botNames.Add(botName);
            }

            _asyncBotFactory.CreateNewBots(botNames, botType, isScript, StartProgram.IsOsOptimizer);
        }

        private volatile Thread _primeThreadWorker;

        /// <summary>
        /// идёт ли сейчас оптимизация
        /// </summary>
        public bool IsRunning
        {
            get
            {
                return _primeThreadWorker != null;
            }
        }

        public int BotCountOneFaze(List<IIStrategyParameter> parameters, List<bool> parametersOn)
        {
            // Пересчёт мутирует живые параметры (сброс в Start, ReloadParam) — под локом мастера,
            // чтобы не перемешиваться с геттерами и вторым параллельным подсчётом (BUG-0341)
            lock (_master.ParametersLock)
            {
                return BotCountOneFazeLocked(parameters, parametersOn);
            }
        }

        private int BotCountOneFazeLocked(List<IIStrategyParameter> parameters, List<bool> parametersOn)
        {
            List<IIStrategyParameter> allParam = parameters;

            for (int i = 0; i < allParam.Count; i++)
            {
                if (allParam[i].Type == StrategyParameterType.Int)
                {
                    ((StrategyParameterInt)allParam[i]).ValueInt = ((StrategyParameterInt)allParam[i]).ValueIntStart;
                }
                if (allParam[i].Type == StrategyParameterType.Decimal)
                {
                    ((StrategyParameterDecimal)allParam[i]).ValueDecimal = ((StrategyParameterDecimal)allParam[i]).ValueDecimalStart;
                }
                if (allParam[i].Type == StrategyParameterType.DecimalCheckBox)
                {
                    ((StrategyParameterDecimalCheckBox)allParam[i]).ValueDecimal = ((StrategyParameterDecimalCheckBox)allParam[i]).ValueDecimalStart;
                }
            }

            List<bool> allOptimezedParam = parametersOn;


            // 1 consider how many passes we need to do in the first phase/
            // 1 считаем сколько проходов нам нужно сделать в первой фазе

            List<IIStrategyParameter> optimizedParamToCheckCount = new List<IIStrategyParameter>();

            for (int i = 0; i < allParam.Count; i++)
            {
                if (allOptimezedParam[i])
                {
                    optimizedParamToCheckCount.Add(allParam[i]);
                    ReloadParam(allParam[i]);
                }
            }

            optimizedParamToCheckCount = CopyParameters(optimizedParamToCheckCount);

            int countBots = 0;

            bool isStart = true;

            while (true)
            {
                if (countBots > 5000000)
                {
                    SendLogMessage("Iteration count > 5000000. Warning!!!", LogMessageType.Error);
                    return countBots;
                }

                bool isAndOfFaze = false; // all parameters passed/все параметры пройдены

                for (int i2 = 0; i2 < optimizedParamToCheckCount.Count + 1; i2++)
                {
                    if (i2 == optimizedParamToCheckCount.Count)
                    {
                        isAndOfFaze = true;
                        break;
                    }

                    if (isStart)
                    {
                        countBots++;
                        isStart = false;
                        break;
                    }

                    if (optimizedParamToCheckCount[i2].Type == StrategyParameterType.Int)
                    {
                        StrategyParameterInt parameter = (StrategyParameterInt)optimizedParamToCheckCount[i2];

                        if (parameter.ValueInt < parameter.ValueIntStop)
                        {
                            // the current index can increment the value
                            // по текущему индексу можно приращивать значение
                            if (parameter.StepType == StrategyParameterStepType.Absolute)
                            {
                                parameter.ValueInt = parameter.ValueInt + parameter.ValueIntStep;
                            }
                            else if (parameter.StepType == StrategyParameterStepType.Percent)
                            {
                                int newValue = parameter.ValueInt + Math.Abs(Convert.ToInt32(parameter.ValueInt * Convert.ToDecimal(parameter.ValueIntStep) / 100));

                                if (newValue == parameter.ValueInt)
                                {
                                    newValue = parameter.ValueInt + 1;
                                }

                                if (newValue > parameter.ValueIntStop)
                                {
                                    newValue = parameter.ValueIntStop;
                                }

                                parameter.ValueInt = newValue;
                            }

                            if (i2 > 0)
                            {
                                for (int i3 = 0; i3 < i2; i3++)
                                {
                                    // reset all previous parameters to zero
                                    // сбрасываем все предыдущие параметры в ноль
                                    ReloadParam(optimizedParamToCheckCount[i3]);
                                }
                            }
                            countBots++;
                            break;
                        }
                    }
                    else if (optimizedParamToCheckCount[i2].Type == StrategyParameterType.Decimal
                        )
                    {
                        StrategyParameterDecimal parameter = (StrategyParameterDecimal)optimizedParamToCheckCount[i2];

                        if (parameter.ValueDecimal < parameter.ValueDecimalStop)
                        {
                            // at the current index you can increment the value
                            // по текущему индексу можно приращивать значение
                            if (parameter.StepType == StrategyParameterStepType.Absolute)
                            {
                                parameter.ValueDecimal = parameter.ValueDecimal + parameter.ValueDecimalStep;
                            }
                            else if (parameter.StepType == StrategyParameterStepType.Percent)
                            {
                                decimal newValue = parameter.ValueDecimal + Math.Abs(parameter.ValueDecimal * (parameter.ValueDecimalStep / 100));

                                newValue = Math.Round(newValue, 6);

                                if (newValue > parameter.ValueDecimalStop)
                                {
                                    newValue = parameter.ValueDecimalStop;
                                }

                                parameter.ValueDecimal = newValue;
                            }

                            if (i2 > 0)
                            {
                                for (int i3 = 0; i3 < i2; i3++)
                                {
                                    // reset all previous parameters to zero
                                    // сбрасываем все предыдущие параметры в ноль
                                    ReloadParam(optimizedParamToCheckCount[i3]);
                                }
                            }

                            countBots++;
                            break;
                        }
                    }
                    else if (optimizedParamToCheckCount[i2].Type == StrategyParameterType.DecimalCheckBox
                        )
                    {
                        StrategyParameterDecimalCheckBox parameter = (StrategyParameterDecimalCheckBox)optimizedParamToCheckCount[i2];

                        if (parameter.ValueDecimal < parameter.ValueDecimalStop)
                        {
                            // at the current index you can increment the value
                            // по текущему индексу можно приращивать значение

                            if (parameter.StepType == StrategyParameterStepType.Absolute)
                            {
                                parameter.ValueDecimal = Math.Abs(parameter.ValueDecimal + parameter.ValueDecimalStep);
                            }
                            else if (parameter.StepType == StrategyParameterStepType.Percent)
                            {
                                decimal newValue = parameter.ValueDecimal + Math.Abs(parameter.ValueDecimal * (parameter.ValueDecimalStep / 100));

                                newValue = Math.Round(newValue, 6);

                                if (newValue > parameter.ValueDecimalStop)
                                {
                                    newValue = parameter.ValueDecimalStop;
                                }

                                parameter.ValueDecimal = newValue;
                            }

                            if (i2 > 0)
                            {
                                for (int i3 = 0; i3 < i2; i3++)
                                {
                                    // reset all previous parameters to zero
                                    // сбрасываем все предыдущие параметры в ноль
                                    ReloadParam(optimizedParamToCheckCount[i3]);
                                }
                            }
                            countBots++;
                            break;
                        }
                    }
                }

                if (isAndOfFaze)
                {
                    break;
                }
            }

            return countBots;
        }

        public List<OptimizerFazeReport> ReportsToFazes = new List<OptimizerFazeReport>();

        private void StartOptimizeFazeInSample(OptimizerFaze faze, OptimizerFazeReport report,
            List<IIStrategyParameter> allParameters, List<bool> parametersToOptimization)
        {
            ReloadAllParam(allParameters);

            // 2 проходим первую фазу, когда нужно обойти все варианты

            List<IIStrategyParameter> optimizedParametersStart = new List<IIStrategyParameter>();

            for (int i = 0; i < allParameters.Count; i++)
            {
                if (parametersToOptimization[i])
                {
                    optimizedParametersStart.Add(allParameters[i]);
                }
            }

            List<IIStrategyParameter> optimizeParamCurrent = CopyParameters(optimizedParametersStart);

            ReloadAllParam(optimizeParamCurrent);

            bool isStart = true;

            while (true)
            {
                if (Volatile.Read(ref _needToStop))
                {
                    CompleteStopDrain();
                    return;
                }

                bool isAndOfFaze = false; // all parameters passed/все параметры пройдены

                for (int i2 = 0; i2 < optimizeParamCurrent.Count + 1; i2++)
                {
                    if (i2 == optimizeParamCurrent.Count)
                    {
                        isAndOfFaze = true;
                        break;
                    }

                    if (isStart)
                    {
                        isStart = false;
                        break;
                    }

                    if (optimizeParamCurrent[i2].Type == StrategyParameterType.Int)
                    {
                        StrategyParameterInt parameter = (StrategyParameterInt)optimizeParamCurrent[i2];

                        if (parameter.ValueInt < parameter.ValueIntStop)
                        {
                            // at the current index you can increment the value
                            // по текущему индексу можно приращивать значение
                            if (parameter.StepType == StrategyParameterStepType.Absolute)
                            {
                                parameter.ValueInt = parameter.ValueInt + parameter.ValueIntStep;
                            }
                            else if (parameter.StepType == StrategyParameterStepType.Percent)
                            {
                                int newValue = parameter.ValueInt + Math.Abs(Convert.ToInt32(parameter.ValueInt * Convert.ToDecimal(parameter.ValueIntStep) / 100));

                                if (newValue == parameter.ValueInt)
                                {
                                    newValue = parameter.ValueInt + 1;
                                }

                                if (newValue > parameter.ValueIntStop)
                                {
                                    newValue = parameter.ValueIntStop;
                                }

                                parameter.ValueInt = newValue;
                            }

                            if (i2 > 0)
                            {
                                for (int i3 = 0; i3 < i2; i3++)
                                {
                                    // reset all previous parameters to zero
                                    // сбрасываем все предыдущие параметры в ноль
                                    ReloadParam(optimizeParamCurrent[i3]);
                                }
                            }

                            break;
                        }
                    }
                    else if (optimizeParamCurrent[i2].Type == StrategyParameterType.Decimal
                        )
                    {
                        StrategyParameterDecimal parameter = (StrategyParameterDecimal)optimizeParamCurrent[i2];

                        if (parameter.ValueDecimal < parameter.ValueDecimalStop)
                        {
                            // at the current index you can increment the value
                            // по текущему индексу можно приращивать значение
                            if (parameter.StepType == StrategyParameterStepType.Absolute)
                            {
                                parameter.ValueDecimal = parameter.ValueDecimal + parameter.ValueDecimalStep;
                            }
                            else if (parameter.StepType == StrategyParameterStepType.Percent)
                            {
                                decimal newValue = parameter.ValueDecimal + Math.Abs(parameter.ValueDecimal * (parameter.ValueDecimalStep / 100));

                                newValue = Math.Round(newValue, 6);

                                if (newValue > parameter.ValueDecimalStop)
                                {
                                    newValue = parameter.ValueDecimalStop;
                                }

                                parameter.ValueDecimal = newValue;
                            }

                            if (i2 > 0)
                            {
                                for (int i3 = 0; i3 < i2; i3++)
                                {
                                    // reset all previous parameters to zero
                                    // сбрасываем все предыдущие параметры в ноль
                                    ReloadParam(optimizeParamCurrent[i3]);
                                }
                            }
                            break;
                        }
                    }
                    else if (optimizeParamCurrent[i2].Type == StrategyParameterType.DecimalCheckBox
                        )
                    {
                        StrategyParameterDecimalCheckBox parameter = (StrategyParameterDecimalCheckBox)optimizeParamCurrent[i2];

                        if (parameter.ValueDecimal < parameter.ValueDecimalStop)
                        {
                            // at the current index you can increment the value
                            // по текущему индексу можно приращивать значение

                            if (parameter.StepType == StrategyParameterStepType.Absolute)
                            {
                                parameter.ValueDecimal = parameter.ValueDecimal + parameter.ValueDecimalStep;
                            }
                            else if (parameter.StepType == StrategyParameterStepType.Percent)
                            {
                                decimal newValue = parameter.ValueDecimal + Math.Abs(parameter.ValueDecimal * (parameter.ValueDecimalStep / 100));

                                newValue = Math.Round(newValue, 6);

                                if (newValue > parameter.ValueDecimalStop)
                                {
                                    newValue = parameter.ValueDecimalStop;
                                }

                                parameter.ValueDecimal = newValue;
                            }

                            if (i2 > 0)
                            {
                                for (int i3 = 0; i3 < i2; i3++)
                                {
                                    // reset all previous parameters to zero
                                    // сбрасываем все предыдущие параметры в ноль
                                    ReloadParam(optimizeParamCurrent[i3]);
                                }
                            }
                            break;
                        }
                    }
                }

                if (isAndOfFaze)
                {
                    break;
                }

                while (_servers.Count >= _master.ThreadsCount
                    && !Volatile.Read(ref _needToStop))
                {
                    Thread.Sleep(1);
                }

                if (_needToStop)
                {
                    CompleteStopDrain();
                    return;
                }

                while (_botsInTest.Count >= _master.ThreadsCount
                    && !Volatile.Read(ref _needToStop))
                {
                    Thread.Sleep(1);
                }

                if (Volatile.Read(ref _needToStop))
                {
                    CompleteStopDrain();
                    return;
                }

                //SendLogMessage("BotInSample" ,LogMessageType.System);
                // (startServerIndex + i) + " OpT " + faze;
                StartNewBot(_parameters, optimizeParamCurrent, report, " OpT InSample");
            }

            while (true)
            {
                Thread.Sleep(50);

                if (_servers.Count == 0)
                {
                    break;
                }

                if (Volatile.Read(ref _needToStop))
                {
                    CompleteStopDrain();
                    return;
                }
            }

            SendLogMessage(OsLocalization.Optimizer.Message5, LogMessageType.System);
        }

        private void StartOptimizeFazeOutOfSample(OptimizerFazeReport report, OptimizerFazeReport reportInSample)
        {
            SendLogMessage(OsLocalization.Optimizer.Message6, LogMessageType.System);

            for (int i = 0; i < reportInSample.Reports.Count; i++)
            {
                if (Volatile.Read(ref _needToStop))
                {
                    CompleteStopDrain();
                    return;
                }

                while (_servers.Count >= _master.ThreadsCount
                    && !Volatile.Read(ref _needToStop))
                {
                    Thread.Sleep(1);
                }

                if (_needToStop)
                {
                    CompleteStopDrain();
                    return;
                }

                while (_botsInTest.Count >= _master.ThreadsCount
                    && !Volatile.Read(ref _needToStop))
                {
                    Thread.Sleep(1);
                }

                if (Volatile.Read(ref _needToStop))
                {
                    CompleteStopDrain();
                    return;
                }

                // SendLogMessage("Bot Out of Sample", LogMessageType.System);
                StartNewBot(reportInSample.Reports[i].GetParameters(), null, report,
                    reportInSample.Reports[i].BotName.Replace(" InSample", "") + " OutOfSample");
            }

            while (true)
            {
                Thread.Sleep(1);

                if (_servers.Count == 0)// && _botsInTest.Count == 0)
                {
                    break;
                }

                if (Volatile.Read(ref _needToStop))
                {
                    CompleteStopDrain();
                    return;
                }
            }
        }

        private List<bool> _parametersOn;

        public List<IIStrategyParameter> _parameters;

        private void ReloadAllParam(List<IIStrategyParameter> parameters)
        {
            for (int i = 0; i < parameters.Count; i++)
            {
                ReloadParam(parameters[i]);
            }
        }

        private void ReloadParam(IIStrategyParameter parameters)
        {
            if (parameters.Type == StrategyParameterType.Int)
            {
                ((StrategyParameterInt)parameters).ValueInt = ((StrategyParameterInt)parameters).ValueIntStart;
            }

            if (parameters.Type == StrategyParameterType.Decimal)
            {
                ((StrategyParameterDecimal)parameters).ValueDecimal = ((StrategyParameterDecimal)parameters).ValueDecimalStart;
            }

            if (parameters.Type == StrategyParameterType.DecimalCheckBox)
            {
                ((StrategyParameterDecimalCheckBox)parameters).ValueDecimal = ((StrategyParameterDecimalCheckBox)parameters).ValueDecimalStart;
            }
        }

        private List<IIStrategyParameter> CopyParameters(List<IIStrategyParameter> parametersToCopy)
        {
            List<IIStrategyParameter> newParameters = new List<IIStrategyParameter>();

            for (int i = 0; i < parametersToCopy.Count; i++)
            {
                IIStrategyParameter newParam = null;

                if (parametersToCopy[i].Type == StrategyParameterType.Bool)
                {
                    newParam = new StrategyParameterBool(parametersToCopy[i].Name, ((StrategyParameterBool)parametersToCopy[i]).ValueBool);
                }
                else if (parametersToCopy[i].Type == StrategyParameterType.String)
                {
                    newParam = new StrategyParameterString(parametersToCopy[i].Name, ((StrategyParameterString)parametersToCopy[i]).ValueString,
                        ((StrategyParameterString)parametersToCopy[i]).ValuesString);
                }
                else if (parametersToCopy[i].Type == StrategyParameterType.Int)
                {
                    StrategyParameterInt source = (StrategyParameterInt)parametersToCopy[i];

                    // the constructor throws on start > stop, so clamp the stop up to the start
                    int stop = source.ValueIntStart > source.ValueIntStop ? source.ValueIntStart : source.ValueIntStop;

                    newParam = new StrategyParameterInt(source.Name, source.ValueIntDefolt,
                        source.ValueIntStart, stop, source.ValueIntStep);
                    ((StrategyParameterInt)newParam).ValueInt = source.ValueIntStart;
                    ((StrategyParameterInt)newParam).StepType = source.StepType;
                }
                else if (parametersToCopy[i].Type == StrategyParameterType.Decimal)
                {
                    StrategyParameterDecimal source = (StrategyParameterDecimal)parametersToCopy[i];

                    // the constructor throws on start > stop, so clamp the stop up to the start
                    decimal stop = source.ValueDecimalStart > source.ValueDecimalStop ? source.ValueDecimalStart : source.ValueDecimalStop;

                    newParam = new StrategyParameterDecimal(source.Name, source.ValueDecimalDefolt,
                        source.ValueDecimalStart, stop, source.ValueDecimalStep);
                    ((StrategyParameterDecimal)newParam).ValueDecimal = source.ValueDecimalStart;
                    ((StrategyParameterDecimal)newParam).StepType = source.StepType;
                }
                else if (parametersToCopy[i].Type == StrategyParameterType.DecimalCheckBox)
                {
                    StrategyParameterDecimalCheckBox source = (StrategyParameterDecimalCheckBox)parametersToCopy[i];

                    // the constructor throws on start > stop, so clamp the stop up to the start
                    decimal stop = source.ValueDecimalStart > source.ValueDecimalStop ? source.ValueDecimalStart : source.ValueDecimalStop;

                    newParam = new StrategyParameterDecimalCheckBox(source.Name, source.ValueDecimalDefolt,
                        source.ValueDecimalStart, stop, source.ValueDecimalStep,
                        Convert.ToBoolean(source.CheckState));
                    ((StrategyParameterDecimalCheckBox)newParam).ValueDecimal = source.ValueDecimalStart;
                    ((StrategyParameterDecimalCheckBox)newParam).StepType = source.StepType;
                }

                newParameters.Add(newParam);

            }
            return newParameters;
        }

        private void EndOfFazeFiltration(OptimizerFazeReport bots)
        {
            try
            {
                if (bots.Reports == null ||
                    bots.Reports.Count == 0)
                {
                    return;
                }

                OptimizerFazeReport botsFiltered = new OptimizerFazeReport();

                int startCount = bots.Reports.Count;

                for (int i = 0; i < bots.Reports.Count; i++)
                {
                    if (_master.IsAcceptedByFilter(bots.Reports[i]))
                    {
                        botsFiltered.Reports.Add(bots.Reports[i]);
                    }
                }

                if (botsFiltered.Reports.Count == 0)
                {
                    /* SendLogMessage(OsLocalization.Optimizer.Message8, LogMessageType.System);
                     MessageBox.Show(OsLocalization.Optimizer.Message8);
                     NeedToMoveUiToEvent(NeedToMoveUiTo.TabsAndTimeFrames);*/
                }
                else if (startCount != botsFiltered.Reports.Count)
                {
                    SendLogMessage(OsLocalization.Optimizer.Message9 + (startCount - botsFiltered.Reports.Count), LogMessageType.System);
                }

                bots.Reports = botsFiltered.Reports;
            }
            catch (Exception ex)
            {
                SendLogMessage(ex.ToString(), LogMessageType.Error);
            }
        }

        private void StartNewBot(List<IIStrategyParameter> parameters, List<IIStrategyParameter> parametersOptimized,
            OptimizerFazeReport report, string botName)
        {
            OptimizerServer server = CreateNewServer(report, true);

            // TestingStart on zero registered storages throws, so skip the phase like TestBot does
            if (server.NoDataSecuritiesCount > 0 && server.RegisteredSecuritiesCount == 0)
            {
                SendLogMessage("Optimizer. Test skipped. No data for robot data sources in this phase",
                    LogMessageType.System);
                RemoveFailedServer(server);
                return;
            }

            try
            {
                decimal num = Convert.ToDecimal(botName.Substring(0, 1));
            }
            catch
            {
                botName = server.NumberServer + botName;
            }

            BotPanel bot = CreateNewBot(botName, parameters, parametersOptimized, server, StartProgram.IsOsOptimizer);

            if (bot == null)
            {
                SendLogMessage("Critical Optimizer Error. Robot cannot be created", LogMessageType.Error);
                RemoveFailedServer(server);
                return;
            }

            // wait for the robot to connect to its data server
            // ждём пока робот подключиться к своему серверу данных

            DateTime timeStartWaiting = DateTime.Now;

            while (IsBotReadyOrDataSkipped(bot, server) == false)
            {
                Thread.Sleep(1);

                bool timedOut = timeStartWaiting.AddSeconds(2000) < DateTime.Now;

                if (timedOut)
                {
                    string diag = "";

                    if (bot.TabsScreener != null && bot.TabsScreener.Count > 0)
                    {
                        BotTabScreener scr = bot.TabsScreener[0];
                        diag = $" Screener Tabs={scr.Tabs.Count}, NeedToReloadTabs={scr.NeedToReloadTabs}, Securities={scr.SecuritiesNames.Count}";
                    }

                    SendLogMessage(
                        OsLocalization.Optimizer.Message10 +
                        $" Robot {botName}. Server #{server.NumberServer}." + diag,
                        LogMessageType.Error);
                }

                if (timedOut || Volatile.Read(ref _needToStop))
                {
                    // One exit branch keeps panel destroy and server removal paired for both timeout and stop
                    try
                    {
                        bot.Clear();
                        bot.Delete();
                    }
                    catch (Exception ex)
                    {
                        SendLogMessage($"StartNewBot. Robot {botName}. Bot delete failed: {ex.Message}", LogMessageType.Error);
                    }

                    RemoveFailedServer(server);
                    return;
                }
            }

            lock (_serverRemoveLocker)
            {
                _botsInTest.Add(bot);
            }

            server.TestingStart();
        }

        // The connect-wait releases tabs that data preparation registered as no-data in this phase
        private bool IsBotReadyOrDataSkipped(BotPanel bot, OptimizerServer server)
        {
            if (bot.IsConnected)
            {
                return true;
            }

            List<BotTabSimple> simpleTabs = bot.TabsSimple;
            List<BotTabScreener> screenerTabs = bot.TabsScreener;
            List<BotTabIndex> indexTabs = bot.TabsIndex;

            if (simpleTabs == null || screenerTabs == null || indexTabs == null)
            {
                return false;
            }

            for (int i = 0; i < simpleTabs.Count; i++)
            {
                if (simpleTabs[i] == null || SimpleTabReadyOrSkipped(simpleTabs[i], server) == false)
                {
                    return false;
                }
            }

            for (int i = 0; i < indexTabs.Count; i++)
            {
                BotTabIndex index = indexTabs[i];

                if (index == null || index.IsConnected)
                {
                    continue;
                }

                if (index.Tabs == null)
                {
                    return false;
                }

                for (int i2 = 0; i2 < index.Tabs.Count; i2++)
                {
                    ConnectorCandles candleTab = index.Tabs[i2];

                    if (candleTab == null || candleTab.IsConnected)
                    {
                        continue;
                    }

                    if (string.IsNullOrEmpty(candleTab.SecurityName) == false &&
                        server.IsNoDataSecurity(candleTab.SecurityName, candleTab.TimeFrame))
                    {
                        continue;
                    }

                    return false;
                }
            }

            for (int i = 0; i < screenerTabs.Count; i++)
            {
                BotTabScreener screener = screenerTabs[i];

                if (screener == null || screener.IsConnected)
                {
                    continue;
                }

                // The screener worker mutates Tabs live, so external readers must take an atomic snapshot
                List<BotTabSimple> subTabs = new List<BotTabSimple>();
                screener.CopyTabsInto(subTabs);

                if (subTabs.Count > 0)
                {
                    for (int i2 = 0; i2 < subTabs.Count; i2++)
                    {
                        if (subTabs[i2] == null || SimpleTabReadyOrSkipped(subTabs[i2], server) == false)
                        {
                            return false;
                        }
                    }

                    continue;
                }

                // Sub-tabs are built later, so the configured names are the only evidence of a planned skip
                ActivatedSecurity[] names = screener.SecuritiesNames == null
                    ? new ActivatedSecurity[0]
                    : screener.SecuritiesNames.ToArray();

                if (names.Length == 0)
                {
                    continue;
                }

                for (int i2 = 0; i2 < names.Length; i2++)
                {
                    if (string.IsNullOrEmpty(names[i2].SecurityName) == false &&
                        server.IsNoDataSecurityAnyTimeFrame(names[i2].SecurityName))
                    {
                        continue;
                    }

                    return false;
                }
            }

            return true;
        }

        private bool SimpleTabReadyOrSkipped(BotTabSimple simple, OptimizerServer server)
        {
            if (simple.IsConnected)
            {
                return true;
            }

            if (simple.Connector == null || string.IsNullOrEmpty(simple.Connector.SecurityName))
            {
                return false;
            }

            return server.IsNoDataSecurity(simple.Connector.SecurityName, simple.Connector.TimeFrame);
        }

        /// <summary>
        /// Remove a server abandoned by StartNewBot/TestBot on failure (timeout or robot create error)
        /// </summary>
        private void RemoveFailedServer(OptimizerServer server)
        {
            lock (_serverRemoveLocker)
            {
                server.TestingEndEvent -= server_TestingEndEvent;
                server.TestingProgressChangeEvent -= server_TestingProgressChangeEvent;

                Action<string, LogMessageType> serverLogHandler;
                if (_serverLogHandlers.TryGetValue(server, out serverLogHandler))
                {
                    server.LogMessageEvent -= serverLogHandler;
                    _serverLogHandlers.Remove(server);
                }

                _servers.Remove(server);
            }

            ServerMaster.RemoveOptimizerServer(server);
        }

        // Drain _servers to zero after the stop flag is set
        // TestingEndEvent alone cannot end the drain: a silent or pre-TestingStart server never raises it
        private void CompleteStopDrain()
        {
            while (true)
            {
                Thread.Sleep(200);

                List<OptimizerServer> snapshot;

                lock (_serverRemoveLocker)
                {
                    snapshot = new List<OptimizerServer>(_servers);
                }

                if (snapshot.Count == 0)
                {
                    return;
                }

                for (int i = 0; i < snapshot.Count; i++)
                {
                    OptimizerServer server = snapshot[i];

                    if (server.TestStarted == false)
                    {
                        // Before TestingStart no watchdog exists, only removal ends the drain
                        RemoveFailedServer(server);
                        continue;
                    }

                    if (server.WatchdogTimeoutSeconds > 0
                        && (TestingWatchdog.UtcNowProvider() - server.LastTestProgressUtc).TotalSeconds >= server.WatchdogTimeoutSeconds
                        && server.TryCompleteHangedTest() == false
                        && server.TestingEndRaised)
                    {
                        // Only a raised end is terminal; an in-flight force or diagnosis waits for the watchdog itself
                        ReleaseDrainedStartedServer(server);
                    }
                }
            }
        }

        // Gates count slots in _botsInTest and Start does not reset it, so a drained bot must be freed here
        private void ReleaseDrainedStartedServer(OptimizerServer server)
        {
            BotPanel bot = null;

            lock (_serverRemoveLocker)
            {
                for (int i = _botsInTest.Count - 1; i >= 0; i--)
                {
                    BotPanel curBot = _botsInTest[i];

                    bool matched = curBot != null
                        && ((curBot.TabsSimple != null && curBot.TabsSimple.Count > 0
                                && curBot.TabsSimple[0].Connector != null
                                && curBot.TabsSimple[0].Connector.ServerUid == server.NumberServer)
                            || (curBot.TabsScreener != null && curBot.TabsScreener.Count > 0
                                && curBot.TabsScreener[0].ServerUid == server.NumberServer));

                    if (matched)
                    {
                        bot = curBot;
                        _botsInTest.RemoveAt(i);
                        break;
                    }
                }
            }

            RemoveFailedServer(server);

            if (bot != null)
            {
                try
                {
                    bot.Clear();
                    bot.Delete();
                }
                catch (Exception ex)
                {
                    SendLogMessage($"Stop drain. Server {server.NumberServer}. Bot delete failed: {ex.Message}", LogMessageType.Error);
                }
            }
        }

        private List<BotPanel> _botsInTest = new List<BotPanel>();

        private OptimizerServer CreateNewServer(OptimizerFazeReport report, bool needToDelete)
        {
            // 1. Create a new server for optimization. And one thread respectively
            // 1. создаём новый сервер для оптимизации. И один поток соответственно
            OptimizerServer server = ServerMaster.CreateNextOptimizerServer(_master.Storage, _serverNum,
                _master.StartDeposit);

            server.OrderExecutionType = _master.OrderExecutionType;
            server.MarketSlippageSteps = _master.MarketSlippageSteps;
            server.SlippageToSimpleOrder = _master.SlippageToSimpleOrder;
            server.SlippageToStopOrder = _master.SlippageToStopOrder;
            server.ClearingTimes = _master.ClearingTimes;
            server.NonTradePeriods = _master.NonTradePeriods;
            // FEATURE-0089: настройка принадлежит оптимизатору, поэтому проброска здесь,
            // а не в конструкторе сервера (его создаёт ServerMaster без знания о мастере)
            server.WatchdogTimeoutSeconds = _master.HangingTestTimeoutSeconds;

            int serverNumber = server.NumberServer;
            Action<string, LogMessageType> serverLogHandler = (message, type) =>
            {
                ServerLogMessageEvent?.Invoke(message, type, serverNumber);
            };

            // Same lock as _servers: removal paths hold it and must see the bridge paired with the server
            lock (_serverRemoveLocker)
            {
                _serverNum++;
                _servers.Add(server);
                _serverLogHandlers[server] = serverLogHandler;
                server.LogMessageEvent += serverLogHandler;
            }

            if (needToDelete)
            {
                server.TestingEndEvent += server_TestingEndEvent;
            }

            server.TypeTesterData = _master.Storage.TypeTesterData;
            server.TestingProgressChangeEvent += server_TestingProgressChangeEvent;

            if (_master.BotToTest == null)
            {
                SendLogMessage("Optimizer. Bot to test is null. Data sources skipped", LogMessageType.Error);
                return server;
            }

            List<IIBotTab> sources = _master.BotToTest.GetTabs();

            if (sources == null)
            {
                SendLogMessage("Optimizer. Data sources list is null. Sources skipped", LogMessageType.Error);
                return server;
            }

            for (int i = 0; i < sources.Count; i++)
            {
                try
                {
                    if (sources[i] == null)
                    {
                        SendSkippedSourceOnce("Optimizer. Bot tab is null. Source skipped", "tab[" + i + "]");
                        continue;
                    }

                    if (sources[i].TabType == BotTabType.Simple)
                    {// BotTabSimple
                        BotTabSimple simple = (BotTabSimple)sources[i];

                        if (simple.Connector == null)
                        {
                            SendSkippedSourceOnce("Optimizer. Bot tab without connector. Source skipped", simple.TabName);
                            continue;
                        }

                        Security secToStart =
                        _master.Storage.Securities.Find(s => s.Name == simple.Connector.SecurityName);

                        if (secToStart == null)
                        {
                            server.RegisterNoDataSecurity(simple.Connector.SecurityName, simple.Connector.TimeFrame);
                            SendSkippedSourceOnce("Optimizer. Security not found in storage. Source skipped",
                                string.IsNullOrEmpty(simple.Connector.SecurityName) ? simple.TabName : simple.Connector.SecurityName);
                            continue;
                        }

                        server.GetDataToSecurity(secToStart, simple.Connector.TimeFrame, report.Faze.TimeStart,
                            report.Faze.TimeEnd);
                    }
                    else if (sources[i].TabType == BotTabType.Index)
                    {// BotTabIndex
                        BotTabIndex index = (BotTabIndex)sources[i];

                        for (int i2 = 0; i2 < index.Tabs.Count; i2++)
                        {
                            if (index.Tabs[i2] == null)
                            {
                                SendSkippedSourceOnce("Optimizer. Index tab is null. Source skipped", "Index:" + i2);
                                continue;
                            }

                            Security secToStart =
                              _master.Storage.Securities.Find(s => s.Name == index.Tabs[i2].SecurityName);

                            if (secToStart == null)
                            {
                                server.RegisterNoDataSecurity(index.Tabs[i2].SecurityName, index.Tabs[i2].TimeFrame);
                                SendSkippedSourceOnce("Optimizer. Security not found in storage. Source skipped",
                                    string.IsNullOrEmpty(index.Tabs[i2].SecurityName) ? "Index:" + i2 : index.Tabs[i2].SecurityName);
                                continue;
                            }

                            server.GetDataToSecurity(secToStart, index.Tabs[i2].TimeFrame, report.Faze.TimeStart,
                                report.Faze.TimeEnd);
                        }
                    }
                    else if (sources[i].TabType == BotTabType.Screener)
                    {// BotTabScreener
                        BotTabScreener screener = (BotTabScreener)sources[i];

                        for (int i2 = 0; i2 < screener.Tabs.Count; i2++)
                        {
                            if (screener.Tabs[i2] == null)
                            {
                                SendSkippedSourceOnce("Optimizer. Screener tab is null. Source skipped", "Screener:" + i2);
                                continue;
                            }

                            if (screener.Tabs[i2].Connector == null)
                            {
                                SendSkippedSourceOnce("Optimizer. Screener tab without connector. Source skipped", "Screener:" + i2);
                                continue;
                            }

                            Security secToStart =
                              _master.Storage.Securities.Find(s => s.Name == screener.Tabs[i2].Connector.SecurityName);

                            if (secToStart == null)
                            {
                                server.RegisterNoDataSecurity(screener.Tabs[i2].Connector.SecurityName, screener.Tabs[i2].Connector.TimeFrame);
                                SendSkippedSourceOnce("Optimizer. Security not found in storage. Source skipped",
                                    string.IsNullOrEmpty(screener.Tabs[i2].Connector.SecurityName) ? "Screener:" + i2 : screener.Tabs[i2].Connector.SecurityName);
                                continue;
                            }

                            server.GetDataToSecurity(secToStart, screener.Tabs[i2].Connector.TimeFrame, report.Faze.TimeStart,
                                report.Faze.TimeEnd);
                        }
                    }
                }
                catch (Exception ex)
                {
                    SendLogMessage("Optimizer. Error while preparing server data: " + ex.ToString(), LogMessageType.Error);
                }
            }

            return server;
        }

        /// <summary>
        /// Пропуск источника — штатный путь, уже подтверждённый пользователем до старта
        /// (CheckReadyData / CheckReadyDataHeadless). Озвучиваем однократно за прогон и уровнем
        /// System: на каждой итерации конфигурация табов та же, повторный Error — только шум.
        /// </summary>
        private void SendSkippedSourceOnce(string message, string sourceKey)
        {
            string key = message + "|" + sourceKey;

            if (_skippedSourceWarnings.Add(key) == false)
            {
                return;
            }

            SendLogMessage(message, LogMessageType.System);
        }

        private BotPanel CreateNewBot(string botName,
            List<IIStrategyParameter> parameters,
            List<IIStrategyParameter> parametersOptimized,
            OptimizerServer server, StartProgram regime)
        {
            BotPanel bot = null;

            try
            {
                bot = _asyncBotFactory.GetBot(_master.StrategyName, botName);

                if (bot == null)
                {
                    return null;
                }

                if (bot.Parameters.Count != parameters.Count)
                {
                    SendLogMessage("Optimizer. Bot parameter count mismatch. Bot: " + botName + ", expected " + parameters.Count + ", got " + bot.Parameters.Count, LogMessageType.Error);
                    return null;
                }
            }
            catch (Exception ex)
            {
                SendLogMessage(ex.ToString(), LogMessageType.Error);
                return null;
            }

            try
            {
                server.MyRobot = bot;

                for (int i = 0; i < parameters.Count; i++)
                {
                    IIStrategyParameter par = null;

                    if (parametersOptimized != null)
                    {
                        par = parametersOptimized.Find(p => p.Name == parameters[i].Name);
                    }
                    bool isInOptimizeParameters = true;

                    if (par == null)
                    {
                        isInOptimizeParameters = false;
                        par = parameters[i];
                    }

                    if (par == null)
                    {
                        continue;
                    }

                    if (par.Type == StrategyParameterType.Bool)
                    {
                        ((StrategyParameterBool)bot.Parameters[i]).ValueBool = ((StrategyParameterBool)par).ValueBool;
                    }
                    else if (par.Type == StrategyParameterType.String)
                    {
                        ((StrategyParameterString)bot.Parameters[i]).ValueString = ((StrategyParameterString)par).ValueString;
                    }
                    else if (par.Type == StrategyParameterType.TimeOfDay)
                    {
                        ((StrategyParameterTimeOfDay)bot.Parameters[i]).Value = ((StrategyParameterTimeOfDay)par).Value;
                    }
                    else if (par.Type == StrategyParameterType.CheckBox)
                    {
                        ((StrategyParameterCheckBox)bot.Parameters[i]).CheckState = ((StrategyParameterCheckBox)par).CheckState;
                    }

                    if (isInOptimizeParameters == true
                        || parametersOptimized == null)
                    {
                        if (par.Type == StrategyParameterType.Int)
                        {
                            ((StrategyParameterInt)bot.Parameters[i]).ValueInt = ((StrategyParameterInt)par).ValueInt;
                        }
                        else if (par.Type == StrategyParameterType.Decimal)
                        {
                            ((StrategyParameterDecimal)bot.Parameters[i]).ValueDecimal = ((StrategyParameterDecimal)par).ValueDecimal;
                        }
                        else if (par.Type == StrategyParameterType.DecimalCheckBox)
                        {
                            ((StrategyParameterDecimalCheckBox)bot.Parameters[i]).ValueDecimal = ((StrategyParameterDecimalCheckBox)par).ValueDecimal;
                            ((StrategyParameterDecimalCheckBox)bot.Parameters[i]).CheckState = ((StrategyParameterDecimalCheckBox)par).CheckState;
                        }
                    }
                    else //if (isInOptimizeParameters == false)
                    {
                        if (par.Type == StrategyParameterType.Int)
                        {
                            ((StrategyParameterInt)bot.Parameters[i]).ValueInt = ((StrategyParameterInt)par).ValueIntDefolt;
                        }
                        else if (par.Type == StrategyParameterType.Decimal)
                        {
                            ((StrategyParameterDecimal)bot.Parameters[i]).ValueDecimal = ((StrategyParameterDecimal)par).ValueDecimalDefolt;
                        }
                        else if (par.Type == StrategyParameterType.DecimalCheckBox)
                        {
                            ((StrategyParameterDecimalCheckBox)bot.Parameters[i]).ValueDecimal = ((StrategyParameterDecimalCheckBox)par).ValueDecimalDefolt;
                            ((StrategyParameterDecimalCheckBox)bot.Parameters[i]).CheckState = ((StrategyParameterDecimalCheckBox)par).CheckState;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                SendLogMessage(ex.ToString(), LogMessageType.Error);
                return null;
            }

            try
            {
                // настраиваем источники

                List<IIBotTab> sourcesFrom = _master.BotToTest.GetTabs();
                List<IIBotTab> sourcesTo = bot.GetTabs();

                for (int i = 0; i < sourcesFrom.Count; i++)
                {
                    if (sourcesFrom[i].TabType == BotTabType.Simple)
                    {// BotTabSimple
                        BotTabSimple simpleFrom = (BotTabSimple)sourcesFrom[i];
                        BotTabSimple simpleTo = (BotTabSimple)sourcesTo[i];
                        CopySettingsInBotTabSimpleSource(simpleFrom, simpleTo, server);
                    }
                    else if (sourcesFrom[i].TabType == BotTabType.Index)
                    {// BotTabIndex
                        BotTabIndex indexFrom = (BotTabIndex)sourcesFrom[i];
                        BotTabIndex indexTo = (BotTabIndex)sourcesTo[i];

                        for (int i2 = 0; i2 < indexFrom.Tabs.Count; i2++)
                        {
                            indexTo.CreateNewSecurityConnector();

                            ConnectorCandles indexConnectorFrom = indexFrom.Tabs[i2];
                            ConnectorCandles indexConnectorTo = indexTo.Tabs[i2];

                            CopySettingsInConnectorCandlesSource(indexConnectorFrom, indexConnectorTo, server);
                        }

                        indexTo.AutoFormulaBuilder.DayOfWeekToRebuildIndex = indexFrom.AutoFormulaBuilder.DayOfWeekToRebuildIndex;
                        indexTo.AutoFormulaBuilder.DaysLookBackInBuilding = indexFrom.AutoFormulaBuilder.DaysLookBackInBuilding;
                        indexTo.AutoFormulaBuilder.HourInDayToRebuildIndex = indexFrom.AutoFormulaBuilder.HourInDayToRebuildIndex;
                        indexTo.AutoFormulaBuilder.IndexMultType = indexFrom.AutoFormulaBuilder.IndexMultType;
                        indexTo.AutoFormulaBuilder.IndexSecCount = indexFrom.AutoFormulaBuilder.IndexSecCount;
                        indexTo.AutoFormulaBuilder.IndexSortType = indexFrom.AutoFormulaBuilder.IndexSortType;
                        indexTo.AutoFormulaBuilder.Regime = indexFrom.AutoFormulaBuilder.Regime;
                        indexTo.AutoFormulaBuilder.WriteLogMessageOnRebuild = false;
                        indexTo.UserFormula = indexFrom.UserFormula;
                    }
                    else if (sourcesFrom[i].TabType == BotTabType.Screener)
                    {// BotTabScreener
                        BotTabScreener screenerFrom = (BotTabScreener)sourcesFrom[i];
                        BotTabScreener screenerTo = (BotTabScreener)sourcesTo[i];

                        CopySettingsInScreenerSource(screenerFrom, screenerTo, server);
                        screenerTo.TryLoadTabs();
                        screenerTo.NeedToReloadTabs = true;
                        screenerTo.TryReLoadTabs();
                        screenerTo.ReloadIndicatorsOnTabs();

                        // в оптимизаторе перезагрузка вкладок скринера однократная: если вкладки не
                        // создались при включённых бумагах — робот не подключится никогда, ждём 2000 с зря
                        if (screenerTo.Tabs.Count == 0
                            && screenerTo.SecuritiesNames.Exists(s => s.IsOn))
                        {
                            SendLogMessage($"Optimizer cannot create screener tabs. Robot {botName}. Tabs=0, active securities={screenerTo.SecuritiesNames.Count}", LogMessageType.Error);
                            return null;
                        }

                    }
                }

                return bot;
            }
            catch (Exception ex)
            {
                SendLogMessage(ex.ToString(), LogMessageType.Error);
                return null;
            }
        }

        private void CopySettingsInScreenerSource(BotTabScreener from, BotTabScreener to, OptimizerServer server)
        {
            to.ServerType = ServerType.Optimizer;
            to.PortfolioName = server.Portfolios[0].Number;
            to.TimeFrame = from.TimeFrame;
            to.ServerUid = server.NumberServer;

            to.SecuritiesClass = from.SecuritiesClass;
            to.CandleCreateMethodType = from.CandleCreateMethodType;
            to.CandleMarketDataType = from.CandleMarketDataType;
            to.CommissionType = _master.CommissionType;
            to.CommissionValue = _master.CommissionValue;
            to.SaveTradesInCandles = from.SaveTradesInCandles;
            to.CandleSeriesRealization.SetSaveString(from.CandleSeriesRealization.GetSaveString());

            for (int i = 0; i < from.SecuritiesNames.Count; i++)
            {
                ActivatedSecurity sec = from.SecuritiesNames[i];
                to.SecuritiesNames.Add(sec);
            }
        }

        private void CopySettingsInConnectorCandlesSource(ConnectorCandles from, ConnectorCandles to, OptimizerServer server)
        {
            to.ServerType = ServerType.Optimizer;
            to.PortfolioName = server.Portfolios[0].Number;
            to.SecurityName = from.SecurityName;
            to.SecurityClass = from.SecurityClass;
            to.ServerUid = server.NumberServer;
            to.CandleCreateMethodType = from.CandleCreateMethodType;
            to.TimeFrame = from.TimeFrame;

            to.TimeFrameBuilder.CandleSeriesRealization.SetSaveString(
                 from.TimeFrameBuilder.CandleSeriesRealization.GetSaveString());

            if (server.TypeTesterData == TesterDataType.Candle)
            {
                to.CandleMarketDataType = CandleMarketDataType.Tick;
            }
            else if (server.TypeTesterData == TesterDataType.MarketDepthAllCandleState ||
                     server.TypeTesterData == TesterDataType.MarketDepthOnlyReadyCandle)
            {
                to.CandleMarketDataType = CandleMarketDataType.MarketDepth;
            }
        }

        private void CopySettingsInBotTabSimpleSource(BotTabSimple from, BotTabSimple to, OptimizerServer server)
        {
            to.Connector.ServerType = ServerType.Optimizer;
            to.Connector.PortfolioName = server.Portfolios[0].Number;
            to.Connector.SecurityName = from.Connector.SecurityName;
            to.Connector.TimeFrame = from.Connector.TimeFrame;

            to.Connector.CandleCreateMethodType = from.Connector.CandleCreateMethodType;

            to.Connector.TimeFrameBuilder.CandleSeriesRealization.SetSaveString(
                from.Connector.TimeFrameBuilder.CandleSeriesRealization.GetSaveString());

            to.Connector.ServerUid = server.NumberServer;
            to.CommissionType = _master.CommissionType;
            to.CommissionValue = _master.CommissionValue;

            if (server.TypeTesterData == TesterDataType.Candle
                || server.TypeTesterData == TesterDataType.TickAllCandleState
                || server.TypeTesterData == TesterDataType.TickOnlyReadyCandle)
            {
                to.Connector.CandleMarketDataType = CandleMarketDataType.Tick;
            }
            else if (server.TypeTesterData == TesterDataType.MarketDepthAllCandleState ||
                     server.TypeTesterData == TesterDataType.MarketDepthOnlyReadyCandle)
            {
                to.Connector.CandleMarketDataType =
                    CandleMarketDataType.MarketDepth;
            }

            to.ManualPositionSupport.DoubleExitIsOn = _master.ManualControl.DoubleExitIsOn;
            to.ManualPositionSupport.DoubleExitSlippage = _master.ManualControl.DoubleExitSlippage;

            to.ManualPositionSupport.ProfitDistance = _master.ManualControl.ProfitDistance;
            to.ManualPositionSupport.ProfitIsOn = _master.ManualControl.ProfitIsOn;
            to.ManualPositionSupport.ProfitSlippage = _master.ManualControl.ProfitSlippage;

            to.ManualPositionSupport.SecondToCloseIsOn = _master.ManualControl.SecondToCloseIsOn;
            to.ManualPositionSupport.SecondToClose = _master.ManualControl.SecondToClose;

            to.ManualPositionSupport.SecondToOpenIsOn = _master.ManualControl.SecondToOpenIsOn;
            to.ManualPositionSupport.SecondToOpen = _master.ManualControl.SecondToOpen;

            to.ManualPositionSupport.SetbackToCloseIsOn = _master.ManualControl.SetbackToCloseIsOn;
            to.ManualPositionSupport.SetbackToClosePosition = _master.ManualControl.SetbackToClosePosition;

            to.ManualPositionSupport.SetbackToOpenIsOn = _master.ManualControl.SetbackToOpenIsOn;
            to.ManualPositionSupport.SetbackToOpenPosition = _master.ManualControl.SetbackToOpenPosition;

            to.ManualPositionSupport.StopDistance = _master.ManualControl.StopDistance;
            to.ManualPositionSupport.StopIsOn = _master.ManualControl.StopIsOn;
            to.ManualPositionSupport.StopSlippage = _master.ManualControl.StopSlippage;

            to.ManualPositionSupport.ProfitDistance = _master.ManualControl.ProfitDistance;
            to.ManualPositionSupport.ProfitIsOn = _master.ManualControl.ProfitIsOn;
            to.ManualPositionSupport.ProfitSlippage = _master.ManualControl.ProfitSlippage;

            to.ManualPositionSupport.TypeDoubleExitOrder = _master.ManualControl.TypeDoubleExitOrder;
            to.ManualPositionSupport.ValuesType = _master.ManualControl.ValuesType;

            to.ManualPositionSupport.OrderTypeTime = _master.ManualControl.OrderTypeTime;
        }

        public event Action<int, int> PrimeProgressChangeEvent;

        public event Action<NeedToMoveUiTo> NeedToMoveUiToEvent { add { } remove { } }

        #endregion

        #region Single bot test

        // Explains why TestBot returned null; the UI dialog text is chosen from it
        public enum TestBotNullReason
        {
            None,
            PrimeRunning,
            SingleTestRunning,
            NoDataSources,
            RobotMismatch,
            ConnectTimeout,
            BotCreateTimeout
        }

        // Set by the component reporting the failure. TestBot resets it on entry, so the UI never reads a stale cause
        public TestBotNullReason LastTestBotNullReason { get; set; }

        public BotPanel TestBot(OptimizerFazeReport reportFaze,
            OptimizerReport reportToBot, StartProgram startProgram, AwaitObject awaitObj)
        {
            LastTestBotNullReason = TestBotNullReason.None;

            if (_primeThreadWorker != null)
            {
                LastTestBotNullReason = TestBotNullReason.PrimeRunning;
                return null;
            }

            DateTime startTime = DateTime.Now;

            string botName = NumberGen.GetNumberDeal(StartProgram.IsOsOptimizer).ToString();

            List<string> names = new List<string> { botName };
            _asyncBotFactory.CreateNewBots(names, _master.StrategyName, _master.IsScript, startProgram);

            OptimizerServer server = CreateNewServer(reportFaze, false);

            // Every configured source was skipped for this phase, so there is nothing to replay
            if (server.NoDataSecuritiesCount > 0 && server.RegisteredSecuritiesCount == 0)
            {
                LastTestBotNullReason = TestBotNullReason.NoDataSources;
                SendLogMessage("Optimizer. Test skipped. No data for robot data sources in this phase",
                    LogMessageType.System);
                awaitObj.Dispose();
                RemoveFailedServer(server);
                return null;
            }

            List<IIStrategyParameter> parametrs = reportToBot.GetParameters();

            BotPanel bot = CreateNewBot(botName,
                parametrs, parametrs, server, startProgram);

            if (bot == null)
            {
                bool notCreated = _asyncBotFactory.LastCreateFailure != AsyncBotFactory.BotCreateFailure.None;
                LastTestBotNullReason = notCreated ? TestBotNullReason.BotCreateTimeout : TestBotNullReason.RobotMismatch;
                SendLogMessage(notCreated
                    ? "Test over with error. Robot was not created"
                    : "Test over with error. A different robot is selected in the optimizer", LogMessageType.Error);
                awaitObj.Dispose();
                RemoveFailedServer(server);
                return null;
            }

            DateTime timeStartWaiting = DateTime.Now;

            while (IsBotReadyOrDataSkipped(bot, server) == false)
            {
                Thread.Sleep(10);

                if (timeStartWaiting.AddSeconds(20) < DateTime.Now)
                {

                    LastTestBotNullReason = TestBotNullReason.ConnectTimeout;
                    SendLogMessage(
                        OsLocalization.Optimizer.Message10,
                        LogMessageType.Error);
                    awaitObj.Dispose();
                    RemoveFailedServer(server);
                    return null;
                }
            }

            server.TestingStart();

            int countSameTime = 0;
            DateTime timeServerLast = DateTime.MinValue;

            timeStartWaiting = DateTime.Now;

            while (bot.TimeServer < reportFaze.Faze.TimeEnd)
            {

                Thread.Sleep(1000);
                if (timeStartWaiting.AddSeconds(300) < DateTime.Now)
                {
                    break;
                }

                if (timeServerLast == bot.TimeServer)
                {
                    countSameTime++;

                    if (countSameTime >= 5)
                    { // пять раз подряд время сервера не меняется. Тест окончен
                        break;
                    }
                }
                else
                {
                    timeServerLast = bot.TimeServer;
                    countSameTime = 0;
                }
            }

            if (startTime.AddSeconds(3) > DateTime.Now)
            {
                Thread.Sleep(3000);
            }

            awaitObj.Dispose();

            return bot;
        }

        #endregion

        #region Server performing optimization

        private List<OptimizerServer> _servers = new List<OptimizerServer>();

        private int _serverNum = 1;

        private int _countAllServersMax;

        private int _countAllServersEndTest;

        private object _serverRemoveLocker = new object();

        private Dictionary<OptimizerServer, Action<string, LogMessageType>> _serverLogHandlers = new Dictionary<OptimizerServer, Action<string, LogMessageType>>();

        private List<TimeSpan> _testBotsTime = new List<TimeSpan>();

        private void server_TestingEndEvent(int serverNum, TimeSpan testTime)
        {
            try
            {
                TestingProgressChangeEvent?.Invoke(100, 100, serverNum);
                _countAllServersEndTest++;
                PrimeProgressChangeEvent?.Invoke(_countAllServersEndTest, _countAllServersMax);

                BotPanel bot = null;
                OptimizerServer server = null;

                lock (_serverRemoveLocker)
                {
                    for (int i = 0; i < _botsInTest.Count; i++)
                    {
                        BotPanel curBot = _botsInTest[i];

                        if (curBot != null
                            && curBot.TabsSimple != null
                            && curBot.TabsSimple.Count > 0
                            && curBot.TabsSimple[0].Connector != null
                            && curBot.TabsSimple[0].Connector.ServerUid == serverNum)
                        {
                            bot = curBot;
                            _botsInTest.RemoveAt(i);
                            break;
                        }
                        else if (curBot != null
                            && curBot.TabsScreener != null
                            && curBot.TabsScreener.Count > 0
                            && curBot.TabsScreener[0].ServerUid == serverNum)
                        {
                            bot = curBot;
                            _botsInTest.RemoveAt(i);
                            break;
                        }
                    }

                    if (bot != null)
                    {
                        try
                        {
                            ReportsToFazes[ReportsToFazes.Count - 1].Load(bot);
                        }
                        catch (Exception ex)
                        {
                            SendLogMessage($"TestingEndEvent. Server {serverNum}. Report load failed: {ex}", LogMessageType.Error);
                        }
                    }
                    else
                    {
                        SendLogMessage($"TestingEndEvent. Server {serverNum}. Bot not found in _botsInTest ({_botsInTest.Count} left)", LogMessageType.Error);
                    }

                    for (int i = 0; i < _servers.Count; i++)
                    {
                        if (_servers[i].NumberServer == serverNum)
                        {
                            _servers[i].TestingEndEvent -= server_TestingEndEvent;
                            _servers[i].TestingProgressChangeEvent -= server_TestingProgressChangeEvent;

                            Action<string, LogMessageType> serverLogHandler;
                            if (_serverLogHandlers.TryGetValue(_servers[i], out serverLogHandler))
                            {
                                _servers[i].LogMessageEvent -= serverLogHandler;
                                _serverLogHandlers.Remove(_servers[i]);
                            }

                            server = _servers[i];
                            _servers.RemoveAt(i);
                            break;
                        }
                    }

                    _testBotsTime.Add(testTime);

                    if (_testBotsTime.Count % 20 == 0)
                    {
                        TimeSpan allTime = TimeSpan.Zero;

                        for (int i = 0; i < _testBotsTime.Count; i++)
                        {
                            allTime = TimeSpan.FromMilliseconds(allTime.TotalMilliseconds + _testBotsTime[i].TotalMilliseconds + 1000);
                        }

                        decimal secondsOnOneTest = Convert.ToDecimal(allTime.TotalSeconds / _testBotsTime.Count);

                        decimal secondsToEndAllTests = (_countAllServersMax - _testBotsTime.Count) * secondsOnOneTest;

                        decimal secondsToEndDivideThreads = secondsToEndAllTests / _master.ThreadsCount;

                        TimeSpan timeToEnd = TimeSpan.FromSeconds(Convert.ToInt32(secondsToEndDivideThreads));

                        if (TimeToEndChangeEvent != null
                            && timeToEnd.TotalSeconds != 0)
                        {
                            TimeToEndChangeEvent(timeToEnd);
                        }
                    }
                }

                if (bot != null)
                {
                    try
                    {
                        // грузим индикаторы робота в кэш сервер
                        AindicatorCacheServer.TrySetIndicatorValuesInCache(bot);
                    }
                    catch (Exception ex)
                    {
                        SendLogMessage($"TestingEndEvent. Server {serverNum}. Indicator cache failed: {ex.Message}", LogMessageType.Error);
                    }
                }

                if (bot != null)
                {
                    try
                    {
                        // уничтожаем робота
                        bot.Clear();
                        bot.Delete();
                    }
                    catch (Exception ex)
                    {
                        SendLogMessage($"TestingEndEvent. Server {serverNum}. Bot delete failed: {ex.Message}", LogMessageType.Error);
                    }
                }

                if (server != null)
                {
                    ServerMaster.RemoveOptimizerServer(server);
                }
            }
            catch (Exception ex)
            {
                SendLogMessage($"TestingEndEvent. Server {serverNum} FAILED: {ex}", LogMessageType.Error);
            }
        }

        public event Action<TimeSpan> TimeToEndChangeEvent;

        public event Action<List<OptimizerFazeReport>> TestReadyEvent;

        private void server_TestingProgressChangeEvent(int curVal, int maxVal, int numServer)
        {
            if (TestingProgressChangeEvent != null)
            {
                TestingProgressChangeEvent(curVal, maxVal, numServer);
            }
        }

        public event Action<int, int, int> TestingProgressChangeEvent;

        #endregion

        #region Log

        private void SendLogMessage(string message, LogMessageType type)
        {
            if (LogMessageEvent != null)
            {
                LogMessageEvent(message, type);
            }
        }

        public event Action<string, LogMessageType> LogMessageEvent;

        // Relayed server-side messages. The last argument is NumberServer of the emitting OptimizerServer
        public event Action<string, LogMessageType, int> ServerLogMessageEvent;

        #endregion
    }
}