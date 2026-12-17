/*
 * Your rights to use code governed by this license https://github.com/AlexWan/OsEngine/blob/master/LICENSE
 * Ваши права на использование кода регулируются данной лицензией http://o-s-a.net/doc/license_simple_engine.pdf
 */

using System.Threading;

namespace OsEngine.Market.FundingLayer.Sources
{
    /// <summary>
    /// Minimal synchronous HTTP GET transport for funding sources. Tests inject a fake.
    /// Минимальный синхронный HTTP GET для источников фандинга. Тесты подставляют фейк.
    /// </summary>
    public interface IFundingHttpTransport
    {
        string Get(string url, CancellationToken token);
    }
}
