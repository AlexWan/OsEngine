/*
 * Your rights to use code governed by this license https://github.com/AlexWan/OsEngine/blob/master/LICENSE
 * Ваши права на использование кода регулируются данной лицензией http://o-s-a.net/doc/license_simple_engine.pdf
 */

using System.IO;
using System.Linq;
using System.Text.Json;

namespace OsEngine.McpApi.TestStand.Tests
{
    /// <summary>
    /// Модуль 25 — WikiFunding: контракт wiki_funding_* (зеркало модуля 12 WikiDividends).
    /// Проверяет tools/list, структуру статуса базы, историю, список инструментов,
    /// валидацию параметров и live-скачивание MOEX (Range) с бэкапом/восстановлением JSON.
    /// </summary>
    public class WikiFundingTests
    {
        private const string Module = "WIKI_FUNDING";

        private const string MoexSecurity = "CNYRUBF";

        private const string UnknownSecurity = "ThisFundingDoesNotExist12345";

        private readonly TestContext _context;

        public WikiFundingTests(TestContext context)
        {
            _context = context ?? throw new ArgumentNullException(nameof(context));
        }

        public void RunAll()
        {
            _context.PrintModuleHeader(Module);

            TestToolsListContainsWikiFundingMethods();
            TestDatabaseStatusStructure();
            TestGetHistoryUnknownSecurity();
            TestGetHistoryEmptySecurityName();
            TestAvailableInstrumentsMoex();
            TestAvailableInstrumentsUnknownExchange();
            TestDownloadRangeWithoutDates();
            TestDownloadCancelIdle();
            TestDownloadMoexRangeLive();
            TestAutoUpdateConfig();
        }

        private void TestToolsListContainsWikiFundingMethods()
        {
            const string method = "tools/list";
            object request = new { };

            try
            {
                _context.PrintRequest(Module, method, request);
                string response = _context.Client.ToolsList();
                _context.PrintResponse(response);

                using (JsonDocument document = JsonDocument.Parse(response))
                {
                    JsonElement root = document.RootElement;

                    if (!root.TryGetProperty("Tools", out JsonElement tools) || tools.GetArrayLength() == 0)
                    {
                        _context.RecordFail(Module, method, "Tools array is empty or missing");
                        return;
                    }

                    string[] toolNames = tools.EnumerateArray()
                        .Select(t => t.GetProperty("name").GetString() ?? string.Empty)
                        .ToArray();

                    string[] expectedTools =
                    {
                        "wiki_funding_get_database_status",
                        "wiki_funding_get_history",
                        "wiki_funding_get_available_instruments",
                        "wiki_funding_download_start",
                        "wiki_funding_download_status",
                        "wiki_funding_download_cancel",
                        "wiki_funding_autoupdate_get_config",
                        "wiki_funding_autoupdate_set_config"
                    };

                    foreach (string expected in expectedTools)
                    {
                        if (!toolNames.Contains(expected))
                        {
                            _context.RecordFail(Module, method, $"{expected} tool is missing");
                            return;
                        }
                    }

                    _context.RecordPass(Module, method, "all wiki funding tools registered");
                }
            }
            catch (Exception error)
            {
                _context.PrintResponse("");
                _context.RecordFail(Module, method, error.Message);
            }
        }

        private void TestDatabaseStatusStructure()
        {
            const string method = "wiki_funding_get_database_status";
            object request = new { };

            try
            {
                _context.PrintRequest(Module, method, request);
                string response = _context.Client.ToolsCall(method, request);
                _context.PrintResponse(response);

                string resultJson = ExtractToolResult(response);

                using (JsonDocument document = JsonDocument.Parse(resultJson))
                {
                    JsonElement root = document.RootElement;

                    if (!root.TryGetProperty("exchanges", out JsonElement exchanges) || exchanges.ValueKind != JsonValueKind.Array)
                    {
                        _context.RecordFail(Module, method, "exchanges array missing");
                        return;
                    }

                    int count = exchanges.GetArrayLength();

                    if (count != 3)
                    {
                        _context.RecordFail(Module, method, $"expected 3 exchanges, got {count}");
                        return;
                    }

                    for (int i = 0; i < exchanges.GetArrayLength(); i++)
                    {
                        JsonElement entry = exchanges[i];

                        if (!entry.TryGetProperty("exchange", out JsonElement exchange)
                            || !entry.TryGetProperty("folder_path", out JsonElement folderPath)
                            || !entry.TryGetProperty("security_count", out JsonElement securityCount))
                        {
                            _context.RecordFail(Module, method, $"exchange #{i} missing fields");
                            return;
                        }
                    }

                    _context.RecordPass(Module, method, "3 exchanges with folder_path and security_count");
                }
            }
            catch (Exception error)
            {
                _context.PrintResponse("");
                _context.RecordFail(Module, method, error.Message);
            }
        }

        private void TestGetHistoryUnknownSecurity()
        {
            const string method = "wiki_funding_get_history";
            object request = new { security_name = UnknownSecurity, exchange = "MOEX" };

            try
            {
                _context.PrintRequest(Module, method, request);
                string response = _context.Client.ToolsCall(method, request);
                _context.PrintResponse(response);

                string resultJson = ExtractToolResult(response);

                using (JsonDocument document = JsonDocument.Parse(resultJson))
                {
                    JsonElement root = document.RootElement;

                    if (!root.TryGetProperty("count", out JsonElement count) || count.GetInt32() != 0)
                    {
                        _context.RecordFail(Module, method, "expected count=0 for unknown security");
                        return;
                    }

                    _context.RecordPass(Module, method, "unknown security returned count=0");
                }
            }
            catch (Exception error)
            {
                _context.PrintResponse("");
                _context.RecordFail(Module, method, error.Message);
            }
        }

        private void TestGetHistoryEmptySecurityName()
        {
            const string method = "wiki_funding_get_history";
            object request = new { security_name = "", exchange = "MOEX" };

            try
            {
                _context.PrintRequest(Module, method, request);
                string response = _context.Client.ToolsCall(method, request);
                _context.PrintResponse(response);

                using (JsonDocument document = JsonDocument.Parse(response))
                {
                    JsonElement root = document.RootElement;

                    if (!root.TryGetProperty("IsError", out JsonElement isError) || isError.ValueKind != JsonValueKind.True)
                    {
                        _context.RecordFail(Module, method, "expected IsError=true for empty security_name");
                        return;
                    }

                    _context.RecordPass(Module, method, "empty security_name returned error");
                }
            }
            catch (Exception error)
            {
                _context.PrintResponse("");
                _context.RecordFail(Module, method, error.Message);
            }
        }

        private void TestAvailableInstrumentsMoex()
        {
            const string method = "wiki_funding_get_available_instruments";
            object request = new { exchange = "MOEX" };

            try
            {
                _context.PrintRequest(Module, method, request);
                string response = _context.Client.ToolsCall(method, request);
                _context.PrintResponse(response);

                using (JsonDocument wrapper = JsonDocument.Parse(response))
                {
                    JsonElement root = wrapper.RootElement;

                    if (root.TryGetProperty("IsError", out JsonElement isError) && isError.ValueKind == JsonValueKind.True)
                    {
                        _context.RecordFail(Module, method, "MOEX instruments request failed: " + ExtractToolResult(response));
                        return;
                    }
                }

                string resultJson = ExtractToolResult(response);

                using (JsonDocument document = JsonDocument.Parse(resultJson))
                {
                    JsonElement root = document.RootElement;

                    if (!root.TryGetProperty("instruments", out JsonElement instruments) || instruments.ValueKind != JsonValueKind.Array)
                    {
                        _context.RecordFail(Module, method, "instruments array missing");
                        return;
                    }

                    if (instruments.GetArrayLength() == 0)
                    {
                        _context.RecordFail(Module, method, "MOEX instruments list is empty");
                        return;
                    }

                    _context.RecordPass(Module, method, $"count={instruments.GetArrayLength()}");
                }
            }
            catch (Exception error)
            {
                _context.PrintResponse("");
                _context.RecordFail(Module, method, error.Message);
            }
        }

        private void TestAvailableInstrumentsUnknownExchange()
        {
            const string method = "wiki_funding_get_available_instruments";
            object request = new { exchange = "UnknownExchange" };

            try
            {
                _context.PrintRequest(Module, method, request);
                string response = _context.Client.ToolsCall(method, request);
                _context.PrintResponse(response);

                using (JsonDocument document = JsonDocument.Parse(response))
                {
                    JsonElement root = document.RootElement;

                    if (!root.TryGetProperty("IsError", out JsonElement isError) || isError.ValueKind != JsonValueKind.True)
                    {
                        _context.RecordFail(Module, method, "expected IsError=true for unknown exchange");
                        return;
                    }

                    _context.RecordPass(Module, method, "unknown exchange returned error");
                }
            }
            catch (Exception error)
            {
                _context.PrintResponse("");
                _context.RecordFail(Module, method, error.Message);
            }
        }

        private void TestDownloadRangeWithoutDates()
        {
            const string method = "wiki_funding_download_start";
            object request = new { exchange = "MOEX", securities = new[] { MoexSecurity }, mode = "Range" };

            try
            {
                _context.PrintRequest(Module, method, request);
                string response = _context.Client.ToolsCall(method, request);
                _context.PrintResponse(response);

                using (JsonDocument document = JsonDocument.Parse(response))
                {
                    JsonElement root = document.RootElement;

                    if (!root.TryGetProperty("IsError", out JsonElement isError) || isError.ValueKind != JsonValueKind.True)
                    {
                        _context.RecordFail(Module, method, "expected IsError=true for Range without dates");
                        return;
                    }

                    _context.RecordPass(Module, method, "Range without dates returned error");
                }
            }
            catch (Exception error)
            {
                _context.PrintResponse("");
                _context.RecordFail(Module, method, error.Message);
            }
        }

        private void TestDownloadCancelIdle()
        {
            const string method = "wiki_funding_download_cancel";
            object request = new { };

            try
            {
                _context.PrintRequest(Module, method, request);
                string response = _context.Client.ToolsCall(method, request);
                _context.PrintResponse(response);

                string resultJson = ExtractToolResult(response);

                using (JsonDocument document = JsonDocument.Parse(resultJson))
                {
                    JsonElement root = document.RootElement;

                    if (!root.TryGetProperty("was_running", out JsonElement wasRunning)
                        || wasRunning.ValueKind != JsonValueKind.False)
                    {
                        _context.RecordFail(Module, method, "expected was_running=false when idle");
                        return;
                    }

                    _context.RecordPass(Module, method, "cancel when idle returned was_running=false");
                }
            }
            catch (Exception error)
            {
                _context.PrintResponse("");
                _context.RecordFail(Module, method, error.Message);
            }
        }

        private void TestDownloadMoexRangeLive()
        {
            const string method = "wiki_funding_download_start";
            const string statusMethod = "wiki_funding_download_status";

            string osEngineBin = Path.GetDirectoryName(_context.OsEnginePath) ?? string.Empty;
            string fundingBase = Path.Combine(osEngineBin, "Wiki", "Funding");
            string moexDir = Path.Combine(fundingBase, "MoexDataServer");
            string filePath = Path.Combine(moexDir, MoexSecurity + ".json");

            string backup = null;

            if (File.Exists(filePath))
            {
                backup = File.ReadAllText(filePath);
            }

            try
            {
                DateTime to = DateTime.UtcNow;
                DateTime from = to.AddDays(-7);

                object request = new
                {
                    exchange = "MOEX",
                    securities = new[] { MoexSecurity },
                    mode = "Range",
                    date_from = from.ToString("o"),
                    date_to = to.ToString("o")
                };

                _context.PrintRequest(Module, method, request);
                string started = _context.Client.ToolsCall(method, request);
                _context.PrintResponse(started);

                bool finished = false;
                int inserted = 0;
                int total = 0;

                for (int i = 0; i < 60; i++)
                {
                    string status = _context.Client.ToolsCall(statusMethod, new { });
                    string statusResult = ExtractToolResult(status);

                    using (JsonDocument document = JsonDocument.Parse(statusResult))
                    {
                        JsonElement root = document.RootElement;

                        if (root.TryGetProperty("is_running", out JsonElement isRunning)
                            && isRunning.ValueKind == JsonValueKind.False)
                        {
                            finished = true;

                            if (root.TryGetProperty("inserted", out JsonElement insertedElement))
                            {
                                inserted = insertedElement.GetInt32();
                            }

                            if (root.TryGetProperty("total", out JsonElement totalElement))
                            {
                                total = totalElement.GetInt32();
                            }

                            break;
                        }
                    }

                    Thread.Sleep(1000);
                }

                if (!finished)
                {
                    _context.RecordFail(Module, method, "download did not finish within 60 seconds");
                    return;
                }

                _context.RecordPass(Module, method, $"finished, total={total}, inserted={inserted}");
            }
            catch (Exception error)
            {
                _context.PrintResponse("");
                _context.RecordFail(Module, method, error.Message);
            }
            finally
            {
                if (backup != null)
                {
                    Directory.CreateDirectory(moexDir);
                    File.WriteAllText(filePath, backup);
                }
                else if (File.Exists(filePath))
                {
                    File.Delete(filePath);
                }
            }
        }

        private void TestAutoUpdateConfig()
        {
            const string getMethod = "wiki_funding_autoupdate_get_config";
            const string setMethod = "wiki_funding_autoupdate_set_config";

            try
            {
                _context.PrintRequest(Module, getMethod, new { });
                string getResponse = _context.Client.ToolsCall(getMethod, new { });
                _context.PrintResponse(getResponse);

                string getJson = ExtractToolResult(getResponse);
                bool originalEnabled = false;
                int originalInterval = 60;

                using (JsonDocument document = JsonDocument.Parse(getJson))
                {
                    JsonElement root = document.RootElement;

                    string[] exchanges = { "moex", "bybit", "binance" };

                    foreach (string exchange in exchanges)
                    {
                        if (!root.TryGetProperty(exchange, out JsonElement section)
                            || !section.TryGetProperty("enabled", out _)
                            || !section.TryGetProperty("interval_minutes", out _)
                            || !section.TryGetProperty("is_running", out _))
                        {
                            _context.RecordFail(Module, getMethod, $"config section '{exchange}' fields missing");
                            return;
                        }
                    }

                    JsonElement moex = root.GetProperty("moex");

                    if (moex.TryGetProperty("enabled", out JsonElement enabledElement)
                        && (enabledElement.ValueKind == JsonValueKind.True || enabledElement.ValueKind == JsonValueKind.False))
                    {
                        originalEnabled = enabledElement.GetBoolean();
                    }

                    if (moex.TryGetProperty("interval_minutes", out JsonElement intervalElement)
                        && intervalElement.ValueKind == JsonValueKind.Number)
                    {
                        originalInterval = intervalElement.GetInt32();
                    }
                }

                string setResponse = _context.Client.ToolsCall(setMethod, new { exchange = "MOEX", interval_minutes = 30 });
                string setJson = ExtractToolResult(setResponse);

                bool applied = false;

                using (JsonDocument document = JsonDocument.Parse(setJson))
                {
                    JsonElement root = document.RootElement;

                    if (root.TryGetProperty("moex", out JsonElement moex))
                    {
                        applied = moex.TryGetProperty("interval_minutes", out JsonElement intervalElement)
                            && intervalElement.ValueKind == JsonValueKind.Number
                            && intervalElement.GetInt32() == 30;
                    }
                }

                _context.Client.ToolsCall(setMethod, new { exchange = "MOEX", enabled = originalEnabled, interval_minutes = originalInterval });

                if (applied)
                {
                    _context.RecordPass(Module, getMethod, "auto-update config per-exchange round-trip");
                }
                else
                {
                    _context.RecordFail(Module, getMethod, "interval_minutes not applied for MOEX");
                }
            }
            catch (Exception error)
            {
                _context.PrintResponse("");
                _context.RecordFail(Module, getMethod, error.Message);
            }
        }

        private string ExtractToolResult(string response)
        {
            using (JsonDocument document = JsonDocument.Parse(response))
            {
                JsonElement root = document.RootElement;

                if (root.TryGetProperty("Content", out JsonElement content)
                    && content.GetArrayLength() > 0)
                {
                    JsonElement first = content[0];

                    if (first.TryGetProperty("Text", out JsonElement text)
                        && text.ValueKind == JsonValueKind.String)
                    {
                        return text.GetString() ?? string.Empty;
                    }
                }

                return response;
            }
        }
    }
}
