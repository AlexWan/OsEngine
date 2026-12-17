/*
 * Your rights to use code governed by this license https://github.com/AlexWan/OsEngine/blob/master/LICENSE
 * Ваши права на использование кода регулируются данной лицензией http://o-s-a.net/doc/license_simple_engine.pdf
 */

using System;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace OsEngine.Market.FundingLayer.Sources
{
    /// <summary>
    /// Real HTTP GET transport based on HttpClient. Synchronous — for background download threads only.
    /// Реальный HTTP GET на HttpClient. Синхронный — только для фоновых потоков скачивания.
    /// </summary>
    public class FundingHttpTransport : IFundingHttpTransport
    {
        private readonly HttpClient _client;

        public FundingHttpTransport()
        {
            _client = new HttpClient();
            _client.Timeout = TimeSpan.FromSeconds(60);
        }

        public string Get(string url, CancellationToken token)
        {
            Task<string> task = _client.GetStringAsync(url, token);
            return task.GetAwaiter().GetResult();
        }
    }
}
