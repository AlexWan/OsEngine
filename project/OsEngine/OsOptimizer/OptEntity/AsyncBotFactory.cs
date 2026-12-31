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

        public BotPanel GetBot(string botType, string botName)
        {
            BotPanel bot = null;

            while (true)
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
                        lock (_botLocker)
                        {
                            bot = _bots[i];
                            _bots.RemoveAt(i);
                        }

                        return bot;
                    }
                }
                Thread.Sleep(1);
            }
        }

        public void CreateNewBots(List<string> botsName, string botType, bool isScript, StartProgram startProgram)
        {
            _botType = botType;
            _isActivate = false;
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

                BotPanel bot = BotFactory.GetStrategyForName(_botType, names[0], _startProgram, _isScript);

                if (bot == null)
                {
                    SendLogMessage("AsyncBotFactory. Bot creation failed. Bot: " + names[0] + ", type: " + _botType + ", script: " + _isScript + ", source: " + _startProgram, LogMessageType.Error);
                }

                try
                {
                    names.RemoveAt(0);
                }
                catch (Exception e)
                {
                    SendLogMessage("AsyncBotFactory. Can`t remove the bot name from the start queue, the name will be loaded again. Error: " + e.Message, LogMessageType.Error);
                }

                lock (_botLocker)
                {
                    _bots.Add(bot);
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