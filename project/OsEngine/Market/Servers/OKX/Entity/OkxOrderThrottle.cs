/*
 *Your rights to use the code are governed by this license https://github.com/AlexWan/OsEngine/blob/master/LICENSE
 *Ваши права на использование кода регулируются данной лицензией http://o-s-a.net/doc/license_simple_engine.pdf
*/

using System;
using System.Collections.Generic;
using OsEngine.Entity;

namespace OsEngine.Market.Servers.OKX.Entity
{
    /// <summary>
    /// Queue of new orders under a per-instrument limit (lead trader: 4 orders per 2 seconds for each instrument).
    /// Market orders overtake waiting limit orders: a stop must not wait for grid levels.
    /// Time is given in milliseconds of a monotonic clock. Thread-safe.
    /// </summary>
    public class OkxOrderThrottle
    {
        private class Item
        {
            public Order Order;
            public int Retries;
        }

        private class Lane
        {
            public List<Item> Waiting = new List<Item>();
            public List<long> Sent = new List<long>();
            public long BlockedUntil;
        }

        private readonly int _limit;
        private readonly long _windowMs;
        private readonly int _maxRetries;
        private readonly Dictionary<string, Lane> _lanes = new Dictionary<string, Lane>();
        private readonly object _locker = new object();

        private Item _inWork;

        public OkxOrderThrottle(int limit, long windowMs, int maxRetries)
        {
            _limit = limit;
            _windowMs = windowMs;
            _maxRetries = maxRetries;
        }

        public void Enqueue(Order order)
        {
            lock (_locker)
            {
                GetLane(order).Waiting.Add(new Item { Order = order });
            }
        }

        /// <summary>
        /// The next order that may be sent now. If there is none: null and the time to wait (-1 - the queue is empty)
        /// </summary>
        public Order TryTake(long now, out long waitMs)
        {
            waitMs = -1;

            lock (_locker)
            {
                Lane ready = null;
                int readyIndex = 0;

                foreach (Lane lane in _lanes.Values)
                {
                    if (lane.Waiting.Count == 0)
                    {
                        continue;
                    }

                    lane.Sent.RemoveAll(t => now - t >= _windowMs);

                    long wait = Math.Max(0, lane.BlockedUntil - now);

                    if (lane.Sent.Count >= _limit)
                    {
                        wait = Math.Max(wait, lane.Sent[lane.Sent.Count - _limit] + _windowMs - now);
                    }

                    if (wait > 0)
                    {
                        waitMs = waitMs == -1 ? wait : Math.Min(waitMs, wait);
                        continue;
                    }

                    int market = lane.Waiting.FindIndex(i => i.Order.TypeOrder == OrderPriceType.Market);

                    if (ready == null || market >= 0)
                    {
                        ready = lane;
                        readyIndex = Math.Max(0, market);
                    }

                    if (market >= 0)
                    {
                        break;
                    }
                }

                if (ready == null)
                {
                    return null;
                }

                _inWork = ready.Waiting[readyIndex];
                ready.Waiting.RemoveAt(readyIndex);
                waitMs = 0;

                return _inWork.Order;
            }
        }

        /// <summary>
        /// The request is finished. The time of the answer is counted, not of the departure:
        /// the exchange got the order earlier, so its window is never shorter than ours
        /// </summary>
        public void SetSent(Order order, long now)
        {
            lock (_locker)
            {
                GetLane(order).Sent.Add(now);

                if (_inWork != null && _inWork.Order == order)
                {
                    _inWork = null;
                }
            }
        }

        /// <summary>
        /// The exchange rejected the order by the rate limit: it was not placed, so it goes back to the head of the queue.
        /// false - attempts are over or the order did not come from this queue
        /// </summary>
        public bool TryReturn(Order order, long now)
        {
            lock (_locker)
            {
                if (_inWork == null
                    || _inWork.Order != order
                    || _inWork.Retries >= _maxRetries)
                {
                    return false;
                }

                _inWork.Retries++;

                Lane lane = GetLane(order);
                lane.Waiting.Insert(0, _inWork);
                lane.BlockedUntil = now + _windowMs;

                return true;
            }
        }

        public bool Contains(Order order)
        {
            lock (_locker)
            {
                return _lanes.TryGetValue(order.SecurityNameCode, out Lane lane)
                    && lane.Waiting.Exists(i => i.Order.NumberUser == order.NumberUser);
            }
        }

        /// <summary>
        /// Removes and returns all waiting orders
        /// </summary>
        public List<Order> TakeAll()
        {
            List<Order> result = new List<Order>();

            lock (_locker)
            {
                foreach (Lane lane in _lanes.Values)
                {
                    lane.Waiting.ForEach(i => result.Add(i.Order));
                    lane.Waiting.Clear();
                }
            }

            return result;
        }

        private Lane GetLane(Order order)
        {
            if (_lanes.TryGetValue(order.SecurityNameCode, out Lane lane) == false)
            {
                lane = new Lane();
                _lanes.Add(order.SecurityNameCode, lane);
            }

            return lane;
        }
    }
}
