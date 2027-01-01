/*
 * Your rights to use code governed by this license https://github.com/AlexWan/OsEngine/blob/master/LICENSE
 * Ваши права на использование кода регулируются данной лицензией http://o-s-a.net/doc/license_simple_engine.pdf
*/

using System.Collections.Generic;
using System.Threading;
using OsEngine.Entity;
using OsEngine.OsTrader.Panels;
using OsEngine.Robots;
using System;
using OsEngine.Logging;

namespace OsEngine.OsOptimizer.OptimizerEntity
{
    public class AsyncBotFactory
    {
        public AsyncBotFactory()
        {
            for (int i = 0; i < 10; i++)
            {
                _botsToStart.Add(new List<string>());
                Thread worker = new Thread(WorkerArea);
                worker.Name = i.ToString();
                worker.Start();
            }
        }

        private readonly object _botLocker = new object();

        public enum BotCreateFailure
        {
            None,
            Timeout,
            Aborted,
            RegistrationFailed
        }

        /// Why the last GetBot refusal happened. Consumer thread writes and reads it around one GetBot call.
        public BotCreateFailure LastCreateFailure { get; private set; }

        // Cap mirrors the robot connect wait in OptimizerExecutor; a test lowers it to keep the wait short.
        public int BotCreateTimeoutSeconds { get; set; } = 2000;

        public volatile bool NeedToStop;

        // Names whose registration failed; under _botLocker, cleared per CreateNewBots batch.
        private readonly Dictionary<string, string> _failedBotNames = new Dictionary<string, string>();

        public BotPanel GetBot(string botType, string botName)
        {
            LastCreateFailure = BotCreateFailure.None;
            DateTime deadline = DateTime.Now.AddSeconds(BotCreateTimeoutSeconds);

            while (true)
            {
                if (MainWindow.ProccesIsWorked == false || NeedToStop == true)
                {
                    LastCreateFailure = BotCreateFailure.Aborted;
                    SendLogMessage("AsyncBotFactory. Bot " + botName + " of type " + botType +
                        " was not created. Reason: aborted", LogMessageType.Error);
                    return null;
                }

                BotPanel bot = null;
                bool registrationFailed = false;

                lock (_botLocker)
                {
                    if (_failedBotNames.ContainsKey(botName))
                    {
                        registrationFailed = true;
                    }
                    else
                    {
                        for (int i = 0; i < _bots.Count; i++)
                        {
                            if (_bots[i] == null)
                            {
                                continue;
                            }

                            if (_bots[i].NameStrategyUniq == botName &&
                                (botType == _bots[i].GetNameStrategyType() || botType == _bots[i].FileName))
                            {
                                bot = _bots[i];
                                _bots.RemoveAt(i);
                                break;
                            }
                        }
                    }
                }

                if (bot != null)
                {
                    return bot;
                }

                // Load logged the refusal cause once already; repeating it here would duplicate the line.
                if (registrationFailed)
                {
                    LastCreateFailure = BotCreateFailure.RegistrationFailed;
                    return null;
                }

                if (DateTime.Now > deadline)
                {
                    LastCreateFailure = BotCreateFailure.Timeout;
                    SendLogMessage("AsyncBotFactory. Bot " + botName + " of type " + botType +
                        " was not created. Reason: timed out after " + BotCreateTimeoutSeconds + " s", LogMessageType.Error);
                    return null;
                }

                Thread.Sleep(1);
            }
        }

        public void CreateNewBots(List<string> botsName, string botType, bool isScript, StartProgram startProgram)
        {
            _botType = botType;
            _isActivate = false;

            // Phase names repeat ("N OpT InSample"); a mark from the previous batch must not refuse the new one
            lock (_botLocker)
            {
                _failedBotNames.Clear();
                NeedToStop = false;
            }

            for (int i = 0; i < _botsToStart.Count; i++)
            {
                List<string> names = _botsToStart[i];

                for (int i2 = i; i2 < botsName.Count; i2 += _botsToStart.Count)
                {
                    names.Add(botsName[i2]);
                }
            }

            _isScript = isScript;
            _startProgram = startProgram;
            _isActivate = true;
        }

        private bool _isActivate;

        private List<List<string>> _botsToStart = new List<List<string>>();

        public List<BotPanel> _bots = new List<BotPanel>();

        private string _botType;

        private bool _isScript;

        private StartProgram _startProgram;

        private void WorkerArea()
        {
            int num = Convert.ToInt32(Thread.CurrentThread.Name);

            while (true)
            {
                try
                {
                    Thread.Sleep(10);
                    if (MainWindow.ProccesIsWorked == false)
                    {
                        return;
                    }

                    if (_isActivate == false)
                    {
                        continue;
                    }

                    if (_botsToStart[num].Count != 0)
                    {
                        Load(_botsToStart[num]);
                    }
                }
                catch (Exception e)
                {
                    SendLogMessage("Optimizer critical error. \n Can`t create bot. Error: " + e.ToString(), LogMessageType.Error);
                    Thread.Sleep(1000);
                }
            }
        }

        private void Load(List<string> names)
        {
            while (names.Count != 0)
            {
                string botName = names[0];

                BotPanel bot = null;
                string failureReason = "registration failed";

                try
                {
                    bot = BotFactory.GetStrategyForName(_botType, botName, _startProgram, _isScript);
                }
                catch (Exception error)
                {
                    bot = null;
                    failureReason = "registration error: " + error.Message;
                }

                // The name leaves the queue on both arms: a throw must not strand it for a retry loop
                lock (_botLocker)
                {
                    names.RemoveAt(0);

                    if (bot == null)
                    {
                        if (_failedBotNames.ContainsKey(botName) == false)
                        {
                            _failedBotNames[botName] = failureReason;
                            SendLogMessage("AsyncBotFactory. Bot " + botName + " of type " + _botType +
                                " was not created. Reason: " + failureReason, LogMessageType.Error);
                        }
                    }
                    else
                    {
                        _bots.Add(bot);
                    }
                }
            }
        }

        public void SendLogMessage(string message, LogMessageType type)
        {
            if (LogMessageEvent != null)
            {
                LogMessageEvent(message, type);
            }
        }

        public event Action<string, LogMessageType> LogMessageEvent;
    }
}