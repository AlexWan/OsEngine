/*
 * Your rights to use code governed by this license https://github.com/AlexWan/OsEngine/blob/master/LICENSE
 * Ваши права на использование кода регулируются данной лицензией http://o-s-a.net/doc/license_simple.pdf
*/

using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;

namespace OsEngine.McpApi.TestStand.Tests
{
    /// <summary>
    /// Tests for OsData MCP API tools.
    /// </summary>
    public class DataTests
    {
        private const string Module = "DATA";
        private const string TestSetName = "McpTestSet";
        private const string SettingsTestSetName = "McpSettingsTestSet";
        private const string TestServerType = "Finam";
        private const string MoexSetName = "McpReleaseSet";
        private const string MoexServerType = "MoexDataServer";
        private const string MoexTimeFrame = "Min30";
        private static readonly string[] MoexSecurities = new[] { "SBER", "VTBR", "GAZP", "LKOH" };

        private const string QscalpServerType = "QscalpMarketDepth";
        private const string QscalpHistorySetName = "McpMdHistorySet";
        private const string QscalpLiveSetName = "McpMdLiveSet";

        private readonly TestContext _context;

        public DataTests(TestContext context)
        {
            _context = context ?? throw new ArgumentNullException(nameof(context));
        }

        public void RunAll()
        {
            _context.PrintModuleHeader(Module);

            TestOpenMode();

            if (!WaitForOsDataMode())
            {
                return;
            }

            CleanupAutoSets();
            TestGetSets();
            TestCreateSet();
            TestDeleteSet();
            TestSetSettingsGetAndSet();
            TestMarketDepthHistory();
            TestSecuritiesGetAddRemove();
            TestSetOnOff();
            TestDownloadFlow();
            CleanupTempSets();
            TestPrepareMoexSetForTester();
            CleanupTempSets();
        }

        private void CleanupAutoSets()
        {
            DeleteSetsByPrefix("Mcp");
            DeleteSetsByPrefix("MoexIssTop");
            DeletePhysicalSetFolders("Mcp");
            DeletePhysicalSetFolders("MoexIssTop");
        }

        private void CleanupTempSets()
        {
            string[] tempSetNames = new[]
            {
                "McpTestSet",
                "McpSettingsTestSet",
                "McpSecuritiesTestSet",
                "McpOnOffTestSet",
                "McpDownloadFlowSet",
                "MoexIssTopToTestApi"
            };

            foreach (string name in tempSetNames)
            {
                DeleteSetSafe(name);
                DeletePhysicalSetFolder(name);
            }
        }

        private void DeleteSetsByPrefix(string prefix)
        {
            try
            {
                string response = _context.Client.ToolsCall("data_get_sets", new { });

                if (!IsSuccessResponse(response, out string text) || string.IsNullOrEmpty(text))
                {
                    return;
                }

                using (var document = JsonDocument.Parse(text))
                {
                    foreach (JsonElement item in document.RootElement.EnumerateArray())
                    {
                        string name = item.TryGetProperty("name", out JsonElement nameElement)
                            ? nameElement.GetString() ?? string.Empty
                            : string.Empty;

                        if (string.IsNullOrWhiteSpace(name))
                        {
                            continue;
                        }

                        string setName = name.StartsWith("Set_") ? name.Substring(4) : name;

                        if (setName.StartsWith(prefix))
                        {
                            DeleteSetSafe(setName);
                        }
                    }
                }
            }
            catch
            {
                // ignore cleanup errors
            }
        }

        private void DeleteSetSafe(string setName)
        {
            try
            {
                _context.Client.ToolsCall("data_set_off", new { name = setName });
            }
            catch
            {
                // ignore
            }

            try
            {
                _context.Client.ToolsCall("data_delete_set", new { name = setName });
            }
            catch
            {
                // ignore
            }

            DeletePhysicalSetFolder(setName);
        }

        private void DeletePhysicalSetFolder(string setName)
        {
            try
            {
                string dataDirectory = Path.Combine(
                    Path.GetDirectoryName(_context.OsEnginePath) ?? string.Empty,
                    "Data");

                string folderName = setName.StartsWith("Set_", StringComparison.InvariantCultureIgnoreCase)
                    ? setName
                    : "Set_" + setName;

                string folderPath = Path.Combine(dataDirectory, folderName);

                if (Directory.Exists(folderPath))
                {
                    Directory.Delete(folderPath, true);
                }
            }
            catch
            {
                // ignore cleanup errors
            }
        }

        private void DeletePhysicalSetFolders(string prefix)
        {
            try
            {
                string dataDirectory = Path.Combine(
                    Path.GetDirectoryName(_context.OsEnginePath) ?? string.Empty,
                    "Data");

                if (!Directory.Exists(dataDirectory))
                {
                    return;
                }

                string[] folders = Directory.GetDirectories(dataDirectory, "Set_" + prefix + "*");

                foreach (string folder in folders)
                {
                    try
                    {
                        Directory.Delete(folder, true);
                    }
                    catch
                    {
                        // ignore per-folder errors
                    }
                }
            }
            catch
            {
                // ignore cleanup errors
            }
        }

        private void TestOpenMode()
        {
            const string method = "terminal_open_mode";
            object request = new { mode = "data" };

            try
            {
                _context.PrintRequest(Module, method, request);
                string response = _context.Client.ToolsCall(method, request);
                _context.PrintResponse(response);

                if (!response.Contains("Opening mode data"))
                {
                    _context.RecordFail(Module, method, "response does not contain 'Opening mode data'");
                    return;
                }

                Thread.Sleep(3000);

                _context.RecordPass(Module, method, "operation accepted");
            }
            catch (Exception error)
            {
                _context.PrintResponse("");
                _context.RecordFail(Module, method, error.Message);
            }
        }

        private bool WaitForOsDataMode()
        {
            const string method = "data_get_sets";
            DateTime deadline = DateTime.Now.AddSeconds(30);

            while (DateTime.Now < deadline)
            {
                try
                {
                    string response = _context.Client.ToolsCall(method, new { });

                    using (var document = JsonDocument.Parse(response))
                    {
                        JsonElement result = document.RootElement;

                        if (result.TryGetProperty("IsError", out JsonElement isError) && !isError.GetBoolean()
                            && result.TryGetProperty("Content", out JsonElement content) && content.GetArrayLength() > 0)
                        {
                            string text = content[0].GetProperty("Text").GetString() ?? string.Empty;

                            using (var innerDocument = JsonDocument.Parse(text))
                            {
                                // пока режим не открыт, API возвращает объект {code, message} вместо массива сетов
                                if (innerDocument.RootElement.ValueKind == JsonValueKind.Array)
                                {
                                    return true;
                                }
                            }
                        }
                    }
                }
                catch
                {
                    // ignore and retry
                }

                Thread.Sleep(500);
            }

            _context.RecordFail(Module, method, "OsData mode is not available after open_mode");
            return false;
        }

        private void TestGetSets()
        {
            const string method = "data_get_sets";
            object request = new { };

            try
            {
                _context.PrintRequest(Module, method, request);
                string response = _context.Client.ToolsCall(method, request);
                _context.PrintResponse(response);

                using (var document = JsonDocument.Parse(response))
                {
                    JsonElement result = document.RootElement;

                    if (!result.TryGetProperty("IsError", out JsonElement isError) || isError.GetBoolean())
                    {
                        _context.RecordFail(Module, method, "IsError is true");
                        return;
                    }

                    if (!result.TryGetProperty("Content", out JsonElement content) || content.GetArrayLength() == 0)
                    {
                        _context.RecordFail(Module, method, "Content is empty");
                        return;
                    }

                    string text = content[0].GetProperty("Text").GetString() ?? string.Empty;

                    using (var innerDocument = JsonDocument.Parse(text))
                    {
                        if (innerDocument.RootElement.ValueKind != JsonValueKind.Array)
                        {
                            _context.RecordFail(Module, method, "response is not an array");
                            return;
                        }

                        foreach (JsonElement item in innerDocument.RootElement.EnumerateArray())
                        {
                            if (!item.TryGetProperty("securities", out JsonElement securitiesElement)
                                || securitiesElement.ValueKind != JsonValueKind.Array)
                            {
                                _context.RecordFail(Module, method, "set item is missing 'securities' array");
                                return;
                            }

                            if (!item.TryGetProperty("securities_count", out JsonElement securitiesCountElement)
                                || securitiesCountElement.GetInt32() != securitiesElement.GetArrayLength())
                            {
                                _context.RecordFail(Module, method, "securities_count does not match securities array length");
                                return;
                            }
                        }

                        _context.RecordPass(Module, method, $"sets_count={innerDocument.RootElement.GetArrayLength()}");
                    }
                }
            }
            catch (Exception error)
            {
                _context.PrintResponse("");
                _context.RecordFail(Module, method, error.Message);
            }
        }

        private void TestCreateSet()
        {
            const string method = "data_create_set";

            try
            {
                string sourceName = EnsureFinamServerInstance();

                if (string.IsNullOrEmpty(sourceName))
                {
                    _context.RecordFail(Module, method, "failed to ensure Finam server instance");
                    return;
                }

                // Clean up a previously failed run
                _context.Client.ToolsCall("data_delete_set", new { name = TestSetName });

                object request = new
                {
                    name = TestSetName,
                    source = TestServerType,
                    source_name = sourceName,
                    timeframes = new[] { "Min30" },
                    date_from = "2024-01-01T00:00:00",
                    date_to = "2024-06-30T00:00:00"
                };

                _context.PrintRequest(Module, method, request);
                string response = _context.Client.ToolsCall(method, request);
                _context.PrintResponse(response);

                using (var document = JsonDocument.Parse(response))
                {
                    JsonElement result = document.RootElement;

                    if (!result.TryGetProperty("IsError", out JsonElement isError) || isError.GetBoolean())
                    {
                        _context.RecordFail(Module, method, "IsError is true");
                        return;
                    }

                    if (!result.TryGetProperty("Content", out JsonElement content) || content.GetArrayLength() == 0)
                    {
                        _context.RecordFail(Module, method, "Content is empty");
                        return;
                    }

                    string text = content[0].GetProperty("Text").GetString() ?? string.Empty;

                    using (var innerDocument = JsonDocument.Parse(text))
                    {
                        JsonElement root = innerDocument.RootElement;

                        if (!root.TryGetProperty("name", out JsonElement nameElement)
                            || nameElement.GetString() != "Set_" + TestSetName)
                        {
                            _context.RecordFail(Module, method, "created set name mismatch");
                            return;
                        }

                        if (!root.TryGetProperty("regime", out JsonElement regimeElement)
                            || regimeElement.GetString() != "Off")
                        {
                            _context.RecordFail(Module, method, "created set regime is not Off");
                            return;
                        }
                    }
                }

                _context.RecordPass(Module, method, "set created");
            }
            catch (Exception error)
            {
                _context.PrintResponse("");
                _context.RecordFail(Module, method, error.Message);
            }
        }

        private void TestDeleteSet()
        {
            const string method = "data_delete_set";
            object request = new { name = TestSetName };

            try
            {
                _context.PrintRequest(Module, method, request);
                string response = _context.Client.ToolsCall(method, request);
                _context.PrintResponse(response);

                using (var document = JsonDocument.Parse(response))
                {
                    JsonElement result = document.RootElement;

                    if (!result.TryGetProperty("IsError", out JsonElement isError) || isError.GetBoolean())
                    {
                        _context.RecordFail(Module, method, "IsError is true");
                        return;
                    }

                    if (!result.TryGetProperty("Content", out JsonElement content) || content.GetArrayLength() == 0)
                    {
                        _context.RecordFail(Module, method, "Content is empty");
                        return;
                    }

                    string text = content[0].GetProperty("Text").GetString() ?? string.Empty;

                    using (var innerDocument = JsonDocument.Parse(text))
                    {
                        JsonElement root = innerDocument.RootElement;

                        if (!root.TryGetProperty("name", out JsonElement nameElement)
                            || nameElement.GetString() != "Set_" + TestSetName)
                        {
                            _context.RecordFail(Module, method, "deleted set name mismatch");
                            return;
                        }

                        if (!root.TryGetProperty("deleted", out JsonElement deletedElement)
                            || !deletedElement.GetBoolean())
                        {
                            _context.RecordFail(Module, method, "deleted flag is false");
                            return;
                        }
                    }
                }

                // Verify the set is gone
                string setsResponse = _context.Client.ToolsCall("data_get_sets", new { });

                using (var document = JsonDocument.Parse(setsResponse))
                {
                    string text = document.RootElement.GetProperty("Content")[0].GetProperty("Text").GetString() ?? string.Empty;

                    using (var innerDocument = JsonDocument.Parse(text))
                    {
                        foreach (JsonElement item in innerDocument.RootElement.EnumerateArray())
                        {
                            string name = item.GetProperty("name").GetString() ?? string.Empty;

                            if (name == "Set_" + TestSetName)
                            {
                                _context.RecordFail(Module, method, "set still exists after delete");
                                return;
                            }
                        }
                    }
                }

                _context.RecordPass(Module, method, "set deleted");
            }
            catch (Exception error)
            {
                _context.PrintResponse("");
                _context.RecordFail(Module, method, error.Message);
            }
        }

        private void TestSetSettingsGetAndSet()
        {
            const string createMethod = "data_create_set";
            const string getMethod = "data_set_settings_get";
            const string setMethod = "data_set_settings_set";
            const string deleteMethod = "data_delete_set";

            try
            {
                string sourceName = EnsureFinamServerInstance();

                if (string.IsNullOrEmpty(sourceName))
                {
                    _context.RecordFail(Module, getMethod, "failed to ensure Finam server instance");
                    return;
                }

                // Clean up a previously failed run
                _context.Client.ToolsCall(deleteMethod, new { name = SettingsTestSetName });

                // Create a dedicated set for settings tests
                object createRequest = new
                {
                    name = SettingsTestSetName,
                    source = TestServerType,
                    source_name = sourceName,
                    timeframes = new[] { "Min30" },
                    date_from = "2024-01-01T00:00:00",
                    date_to = "2024-12-31T00:00:00"
                };

                _context.Client.ToolsCall(createMethod, createRequest);

                // Get settings
                object getRequest = new { name = SettingsTestSetName };
                _context.PrintRequest(Module, getMethod, getRequest);
                string getResponse = _context.Client.ToolsCall(getMethod, getRequest);
                _context.PrintResponse(getResponse);

                string initialDateTo;
                int initialMarketDepthDepth;

                using (var document = JsonDocument.Parse(getResponse))
                {
                    JsonElement result = document.RootElement;

                    if (!result.TryGetProperty("IsError", out JsonElement isError) || isError.GetBoolean())
                    {
                        _context.RecordFail(Module, getMethod, "IsError is true");
                        return;
                    }

                    if (!result.TryGetProperty("Content", out JsonElement content) || content.GetArrayLength() == 0)
                    {
                        _context.RecordFail(Module, getMethod, "Content is empty");
                        return;
                    }

                    string text = content[0].GetProperty("Text").GetString() ?? string.Empty;

                    using (var innerDocument = JsonDocument.Parse(text))
                    {
                        JsonElement root = innerDocument.RootElement;

                        if (!root.TryGetProperty("name", out JsonElement nameElement)
                            || nameElement.GetString() != "Set_" + SettingsTestSetName)
                        {
                            _context.RecordFail(Module, getMethod, "set name mismatch");
                            return;
                        }

                        if (!root.TryGetProperty("date_to", out JsonElement dateToElement))
                        {
                            _context.RecordFail(Module, getMethod, "date_to missing");
                            return;
                        }

                        initialDateTo = dateToElement.GetString() ?? string.Empty;

                        if (!root.TryGetProperty("market_depth_depth", out JsonElement depthElement))
                        {
                            _context.RecordFail(Module, getMethod, "market_depth_depth missing");
                            return;
                        }

                        initialMarketDepthDepth = depthElement.GetInt32();
                    }
                }

                _context.RecordPass(Module, getMethod, "settings received");

                // Update settings
                object setRequest = new
                {
                    name = SettingsTestSetName,
                    settings = new
                    {
                        date_to = "2025-06-30T00:00:00",
                        timeframes = new[] { "Min30" },
                        market_depth_depth = 10
                    }
                };

                _context.PrintRequest(Module, setMethod, setRequest);
                string setResponse = _context.Client.ToolsCall(setMethod, setRequest);
                _context.PrintResponse(setResponse);

                using (var document = JsonDocument.Parse(setResponse))
                {
                    JsonElement result = document.RootElement;

                    if (!result.TryGetProperty("IsError", out JsonElement isError) || isError.GetBoolean())
                    {
                        _context.RecordFail(Module, setMethod, "IsError is true");
                        return;
                    }

                    if (!result.TryGetProperty("Content", out JsonElement content) || content.GetArrayLength() == 0)
                    {
                        _context.RecordFail(Module, setMethod, "Content is empty");
                        return;
                    }

                    string text = content[0].GetProperty("Text").GetString() ?? string.Empty;

                    using (var innerDocument = JsonDocument.Parse(text))
                    {
                        JsonElement root = innerDocument.RootElement;

                        if (!root.TryGetProperty("updated", out JsonElement updatedElement)
                            || !updatedElement.GetBoolean())
                        {
                            _context.RecordFail(Module, setMethod, "updated flag is false");
                            return;
                        }
                    }
                }

                // Verify settings were updated
                string verifyResponse = _context.Client.ToolsCall(getMethod, getRequest);

                using (var document = JsonDocument.Parse(verifyResponse))
                {
                    string text = document.RootElement.GetProperty("Content")[0].GetProperty("Text").GetString() ?? string.Empty;

                    using (var innerDocument = JsonDocument.Parse(text))
                    {
                        JsonElement root = innerDocument.RootElement;

                        string dateTo = root.GetProperty("date_to").GetString() ?? string.Empty;

                        if (dateTo == initialDateTo)
                        {
                            _context.RecordFail(Module, setMethod, "date_to was not changed");
                            return;
                        }

                        if (dateTo != "2025-06-30T00:00:00")
                        {
                            _context.RecordFail(Module, setMethod, $"date_to has unexpected value: {dateTo}");
                            return;
                        }

                        int marketDepthDepth = root.GetProperty("market_depth_depth").GetInt32();

                        if (marketDepthDepth == initialMarketDepthDepth)
                        {
                            _context.RecordFail(Module, setMethod, "market_depth_depth was not changed");
                            return;
                        }

                        if (marketDepthDepth != 10)
                        {
                            _context.RecordFail(Module, setMethod, $"market_depth_depth has unexpected value: {marketDepthDepth}");
                            return;
                        }

                        if (!root.TryGetProperty("timeframes", out JsonElement timeframesElement)
                            || timeframesElement.GetArrayLength() != 1)
                        {
                            _context.RecordFail(Module, setMethod, "timeframes were not updated");
                            return;
                        }
                    }
                }

                _context.RecordPass(Module, setMethod, "settings updated and verified");

                // Delete the dedicated set
                _context.Client.ToolsCall(deleteMethod, new { name = SettingsTestSetName });
            }
            catch (Exception error)
            {
                _context.PrintResponse("");
                _context.RecordFail(Module, getMethod, error.Message);

                // Attempt cleanup
                try
                {
                    _context.Client.ToolsCall(deleteMethod, new { name = SettingsTestSetName });
                }
                catch
                {
                    // ignored
                }
            }
        }

        private void TestSecuritiesGetAddRemove()
        {
            const string createMethod = "data_create_set";
            const string deleteMethod = "data_delete_set";
            const string getMethod = "data_set_securities_get";
            const string addMethod = "data_set_securities_add";
            const string removeMethod = "data_set_securities_remove";
            const string setName = "McpSecuritiesTestSet";
            const string serverType = "MoexDataServer";
            const string securityName = "SBER";

            try
            {
                // Activate and connect the server so securities are available.
                _context.Client.ToolsCall("server_management_activate", new { type = serverType });
                _context.Client.ToolsCall("server_instance_connect", new { type = serverType });

                bool securitiesReady = false;
                DateTime waitStart = DateTime.Now;

                while ((DateTime.Now - waitStart).TotalSeconds < 120)
                {
                    string securitiesResponse = _context.Client.ToolsCall("server_instance_get_securities", new { type = serverType });

                    if (IsSuccessResponse(securitiesResponse, out string securitiesText)
                        && !string.IsNullOrEmpty(securitiesText))
                    {
                        using (var securitiesDocument = JsonDocument.Parse(securitiesText))
                        {
                            if (securitiesDocument.RootElement.TryGetProperty("count", out JsonElement countElement)
                                && countElement.GetInt32() > 0)
                            {
                                securitiesReady = true;
                                break;
                            }
                        }
                    }

                    Thread.Sleep(2000);
                }

                if (!securitiesReady)
                {
                    _context.RecordFail(Module, addMethod, $"server '{serverType}' did not provide securities within 120 seconds");
                    return;
                }

                // Clean up a previously failed run.
                _context.Client.ToolsCall(deleteMethod, new { name = setName });

                // Create a dedicated set for securities tests.
                object createRequest = new
                {
                    name = setName,
                    source = serverType,
                    source_name = serverType,
                    timeframes = new[] { "Min1" },
                    date_from = "2024-01-01T00:00:00",
                    date_to = "2024-12-31T00:00:00"
                };

                _context.Client.ToolsCall(createMethod, createRequest);

                // Get empty list.
                object getRequest = new { name = setName };
                _context.PrintRequest(Module, getMethod, getRequest);
                string getResponse = _context.Client.ToolsCall(getMethod, getRequest);
                _context.PrintResponse(getResponse);

                if (!IsSuccessResponse(getResponse, out string emptyText) ||
                    string.IsNullOrEmpty(emptyText))
                {
                    _context.RecordFail(Module, getMethod, "failed to get empty securities list");
                    return;
                }

                using (var emptyDocument = JsonDocument.Parse(emptyText))
                {
                    if (emptyDocument.RootElement.ValueKind != JsonValueKind.Array ||
                        emptyDocument.RootElement.GetArrayLength() != 0)
                    {
                        _context.RecordFail(Module, getMethod, "securities list is not empty");
                        return;
                    }
                }

                _context.RecordPass(Module, getMethod, "empty list received");

                // Add a security.
                object addRequest = new
                {
                    name = setName,
                    securities = new[] { new { name = securityName } }
                };

                _context.PrintRequest(Module, addMethod, addRequest);
                string addResponse = _context.Client.ToolsCall(addMethod, addRequest);
                _context.PrintResponse(addResponse);

                if (!IsSuccessResponse(addResponse, out string addText) ||
                    string.IsNullOrEmpty(addText))
                {
                    _context.RecordFail(Module, addMethod, "add request failed");
                    return;
                }

                using (var addDocument = JsonDocument.Parse(addText))
                {
                    if (!addDocument.RootElement.TryGetProperty("added_count", out JsonElement addedCountElement)
                        || addedCountElement.GetInt32() != 1)
                    {
                        _context.RecordFail(Module, addMethod, "added_count is not 1");
                        return;
                    }
                }

                _context.RecordPass(Module, addMethod, "security added");

                // Verify the security is in the list.
                getResponse = _context.Client.ToolsCall(getMethod, getRequest);
                _context.PrintResponse(getResponse);

                if (!IsSuccessResponse(getResponse, out string listText) ||
                    string.IsNullOrEmpty(listText))
                {
                    _context.RecordFail(Module, getMethod, "failed to get securities list after add");
                    return;
                }

                bool found = false;

                using (var listDocument = JsonDocument.Parse(listText))
                {
                    foreach (JsonElement item in listDocument.RootElement.EnumerateArray())
                    {
                        if (item.TryGetProperty("name", out JsonElement nameElement)
                            && nameElement.GetString() == securityName)
                        {
                            found = true;
                            break;
                        }
                    }
                }

                if (!found)
                {
                    _context.RecordFail(Module, getMethod, $"security '{securityName}' not found after add");
                    return;
                }

                _context.RecordPass(Module, getMethod, "security found in list");

                // Remove the security.
                object removeRequest = new
                {
                    name = setName,
                    securities = new[] { securityName }
                };

                _context.PrintRequest(Module, removeMethod, removeRequest);
                string removeResponse = _context.Client.ToolsCall(removeMethod, removeRequest);
                _context.PrintResponse(removeResponse);

                if (!IsSuccessResponse(removeResponse, out string removeText) ||
                    string.IsNullOrEmpty(removeText))
                {
                    _context.RecordFail(Module, removeMethod, "remove request failed");
                    return;
                }

                using (var removeDocument = JsonDocument.Parse(removeText))
                {
                    if (!removeDocument.RootElement.TryGetProperty("removed_count", out JsonElement removedCountElement)
                        || removedCountElement.GetInt32() != 1)
                    {
                        _context.RecordFail(Module, removeMethod, "removed_count is not 1");
                        return;
                    }
                }

                _context.RecordPass(Module, removeMethod, "security removed");

                // Clean up.
                _context.Client.ToolsCall(deleteMethod, new { name = setName });
            }
            catch (Exception error)
            {
                _context.PrintResponse("");
                _context.RecordFail(Module, getMethod, error.Message);

                // Attempt cleanup.
                try
                {
                    _context.Client.ToolsCall(deleteMethod, new { name = setName });
                }
                catch
                {
                    // ignored
                }
            }
        }

        private void TestSetOnOff()
        {
            const string createMethod = "data_create_set";
            const string deleteMethod = "data_delete_set";
            const string getMethod = "data_set_settings_get";
            const string onMethod = "data_set_on";
            const string offMethod = "data_set_off";
            const string setName = "McpOnOffTestSet";
            const string serverType = "MoexDataServer";

            try
            {
                // Clean up a previously failed run.
                _context.Client.ToolsCall(deleteMethod, new { name = setName });

                // Activate the server so the set can be created.
                _context.Client.ToolsCall("server_management_activate", new { type = serverType });

                // Create a dedicated set.
                object createRequest = new
                {
                    name = setName,
                    source = serverType,
                    source_name = serverType,
                    timeframes = new[] { "Min1" },
                    date_from = "2024-01-01T00:00:00",
                    date_to = "2024-12-31T00:00:00"
                };

                _context.Client.ToolsCall(createMethod, createRequest);

                object getRequest = new { name = setName };

                // Verify initial regime is Off.
                string getResponse = _context.Client.ToolsCall(getMethod, getRequest);

                if (!IsSuccessResponse(getResponse, out string settingsText) ||
                    string.IsNullOrEmpty(settingsText))
                {
                    _context.RecordFail(Module, getMethod, "failed to get initial set settings");
                    return;
                }

                using (var settingsDocument = JsonDocument.Parse(settingsText))
                {
                    if (!settingsDocument.RootElement.TryGetProperty("regime", out JsonElement regimeElement)
                        || regimeElement.GetString() != "Off")
                    {
                        _context.RecordFail(Module, getMethod, "initial regime is not Off");
                        return;
                    }
                }

                // Turn the set on.
                object onRequest = new { name = setName };
                _context.PrintRequest(Module, onMethod, onRequest);
                string onResponse = _context.Client.ToolsCall(onMethod, onRequest);
                _context.PrintResponse(onResponse);

                if (!IsSuccessResponse(onResponse, out string onText) ||
                    string.IsNullOrEmpty(onText))
                {
                    _context.RecordFail(Module, onMethod, "turn on request failed");
                    return;
                }

                using (var onDocument = JsonDocument.Parse(onText))
                {
                    if (!onDocument.RootElement.TryGetProperty("regime", out JsonElement regimeElement)
                        || regimeElement.GetString() != "On")
                    {
                        _context.RecordFail(Module, onMethod, "regime is not On after turn on");
                        return;
                    }
                }

                _context.RecordPass(Module, onMethod, "set turned on");

                // Turn the set off.
                object offRequest = new { name = setName };
                _context.PrintRequest(Module, offMethod, offRequest);
                string offResponse = _context.Client.ToolsCall(offMethod, offRequest);
                _context.PrintResponse(offResponse);

                if (!IsSuccessResponse(offResponse, out string offText) ||
                    string.IsNullOrEmpty(offText))
                {
                    _context.RecordFail(Module, offMethod, "turn off request failed");
                    return;
                }

                using (var offDocument = JsonDocument.Parse(offText))
                {
                    if (!offDocument.RootElement.TryGetProperty("regime", out JsonElement regimeElement)
                        || regimeElement.GetString() != "Off")
                    {
                        _context.RecordFail(Module, offMethod, "regime is not Off after turn off");
                        return;
                    }
                }

                _context.RecordPass(Module, offMethod, "set turned off");

                // Verify via settings get.
                getResponse = _context.Client.ToolsCall(getMethod, getRequest);

                if (IsSuccessResponse(getResponse, out string finalSettingsText)
                    && !string.IsNullOrEmpty(finalSettingsText))
                {
                    using (var finalDocument = JsonDocument.Parse(finalSettingsText))
                    {
                        if (finalDocument.RootElement.TryGetProperty("regime", out JsonElement regimeElement)
                            && regimeElement.GetString() != "Off")
                        {
                            _context.RecordFail(Module, offMethod, "settings still show regime not Off");
                            return;
                        }
                    }
                }

                // Clean up.
                _context.Client.ToolsCall(deleteMethod, new { name = setName });
            }
            catch (Exception error)
            {
                _context.PrintResponse("");
                _context.RecordFail(Module, onMethod, error.Message);

                // Attempt cleanup.
                try
                {
                    _context.Client.ToolsCall(deleteMethod, new { name = setName });
                }
                catch
                {
                    // ignored
                }
            }
        }

        private void TestDownloadFlow()
        {
            const string createMethod = "data_create_set";
            const string deleteMethod = "data_delete_set";
            const string addMethod = "data_set_securities_add";
            const string onMethod = "data_set_on";
            const string offMethod = "data_set_off";
            const string setStatusMethod = "data_get_set_status";
            const string securityStatusMethod = "data_get_security_status";
            const string setName = "McpDownloadFlowSet";
            const string serverType = "MoexDataServer";
            const string securityName = "SBER";
            const string timeFrame = "Min30";

            try
            {
                // Activate and connect the server so securities are available.
                _context.Client.ToolsCall("server_management_activate", new { type = serverType });
                _context.Client.ToolsCall("server_instance_connect", new { type = serverType });

                bool securitiesReady = false;
                DateTime waitStart = DateTime.Now;

                while ((DateTime.Now - waitStart).TotalSeconds < 120)
                {
                    string securitiesResponse = _context.Client.ToolsCall("server_instance_get_securities", new { type = serverType });

                    if (IsSuccessResponse(securitiesResponse, out string securitiesText)
                        && !string.IsNullOrEmpty(securitiesText))
                    {
                        using (var securitiesDocument = JsonDocument.Parse(securitiesText))
                        {
                            if (securitiesDocument.RootElement.TryGetProperty("count", out JsonElement countElement)
                                && countElement.GetInt32() > 0)
                            {
                                securitiesReady = true;
                                break;
                            }
                        }
                    }

                    Thread.Sleep(2000);
                }

                if (!securitiesReady)
                {
                    _context.RecordFail(Module, setStatusMethod, $"server '{serverType}' did not provide securities within 120 seconds");
                    return;
                }

                // Clean up a previously failed run.
                try { _context.Client.ToolsCall(offMethod, new { name = setName }); } catch { }
                try { _context.Client.ToolsCall(deleteMethod, new { name = setName }); } catch { }

                // Create a dedicated set with a short date range.
                object createRequest = new
                {
                    name = setName,
                    source = serverType,
                    source_name = serverType,
                    timeframes = new[] { timeFrame },
                    date_from = "2024-01-01T00:00:00",
                    date_to = "2024-01-31T00:00:00"
                };

                _context.Client.ToolsCall(createMethod, createRequest);

                // Add the security.
                object addRequest = new
                {
                    name = setName,
                    securities = new[] { new { name = securityName } }
                };

                _context.PrintRequest(Module, addMethod, addRequest);
                string addResponse = _context.Client.ToolsCall(addMethod, addRequest);
                _context.PrintResponse(addResponse);

                if (!IsSuccessResponse(addResponse, out string addText) ||
                    string.IsNullOrEmpty(addText))
                {
                    _context.RecordFail(Module, addMethod, "failed to add security for download flow test");
                    return;
                }

                using (var addDocument = JsonDocument.Parse(addText))
                {
                    if (!addDocument.RootElement.TryGetProperty("added_count", out JsonElement addedCountElement)
                        || addedCountElement.GetInt32() != 1)
                    {
                        _context.RecordFail(Module, addMethod, "added_count is not 1");
                        return;
                    }
                }

                _context.RecordPass(Module, addMethod, "security added for download flow test");

                // Turn the set on.
                object onRequest = new { name = setName };
                _context.PrintRequest(Module, onMethod, onRequest);
                string onResponse = _context.Client.ToolsCall(onMethod, onRequest);
                _context.PrintResponse(onResponse);

                if (!IsSuccessResponse(onResponse, out string onText) ||
                    string.IsNullOrEmpty(onText))
                {
                    _context.RecordFail(Module, onMethod, "failed to turn set on for download flow test");
                    return;
                }

                _context.RecordPass(Module, onMethod, "set turned on for download flow test");

                // Wait until data starts loading or finishes.
                bool downloadStarted = false;
                waitStart = DateTime.Now;
                string lastSetStatus = string.Empty;
                string lastSetStatusText = string.Empty;
                string lastSecurityStatusText = string.Empty;
                decimal lastSetPercent = 0;
                int lastObjectsCount = 0;

                while ((DateTime.Now - waitStart).TotalSeconds < 120)
                {
                    string setStatusResponse = _context.Client.ToolsCall(setStatusMethod, new { name = setName });
                    string securityStatusResponse = _context.Client.ToolsCall(securityStatusMethod, new
                    {
                        name = setName,
                        security = securityName,
                        timeframe = timeFrame
                    });

                    if (IsSuccessResponse(setStatusResponse, out string setStatusText)
                        && !string.IsNullOrEmpty(setStatusText))
                    {
                        lastSetStatusText = setStatusText;

                        using (var setStatusDocument = JsonDocument.Parse(setStatusText))
                        {
                            if (setStatusDocument.RootElement.TryGetProperty("status", out JsonElement statusElement))
                            {
                                lastSetStatus = statusElement.GetString() ?? string.Empty;
                            }

                            if (setStatusDocument.RootElement.TryGetProperty("percent_load", out JsonElement percentElement))
                            {
                                lastSetPercent = percentElement.GetDecimal();
                            }
                        }
                    }

                    if (IsSuccessResponse(securityStatusResponse, out string securityStatusText)
                        && !string.IsNullOrEmpty(securityStatusText))
                    {
                        lastSecurityStatusText = securityStatusText;

                        using (var securityStatusDocument = JsonDocument.Parse(securityStatusText))
                        {
                            if (securityStatusDocument.RootElement.TryGetProperty("objects_count", out JsonElement objectsElement))
                            {
                                lastObjectsCount = objectsElement.GetInt32();
                            }
                        }
                    }

                    if (lastSetStatus == "Load")
                    {
                        downloadStarted = true;
                        break;
                    }

                    Thread.Sleep(5000);
                }

                if (!downloadStarted)
                {
                    _context.RecordFail(Module, setStatusMethod, $"download did not finish within 120 seconds. Last status: {lastSetStatus}, percent: {lastSetPercent}, objects: {lastObjectsCount}");
                    return;
                }

                _context.PrintRequest(Module, setStatusMethod, new { name = setName });
                _context.PrintResponse($"status={lastSetStatus}, percent_load={lastSetPercent}, objects_count={lastObjectsCount}");

                if (lastObjectsCount <= 0)
                {
                    _context.RecordFail(Module, securityStatusMethod, "objects_count is 0 after download finished");
                    return;
                }

                _context.RecordPass(Module, setStatusMethod, $"download finished: status={lastSetStatus}, percent={lastSetPercent}, objects={lastObjectsCount}");

                if (!ValidateSetStatusPayload(lastSetStatusText, out string setFieldsError))
                {
                    _context.RecordFail(Module, setStatusMethod, "download status fields: " + setFieldsError);
                }
                else
                {
                    _context.RecordPass(Module, setStatusMethod, "download status fields: finished, incomplete_loaders present");
                }

                if (!ValidateSecurityStatusPayload(lastSecurityStatusText, out string piecesError))
                {
                    _context.RecordFail(Module, securityStatusMethod, "pieces field: " + piecesError);
                }
                else
                {
                    _context.RecordPass(Module, securityStatusMethod, "pieces field present and consistent");
                }

                // Turn the set off and clean up.
                _context.Client.ToolsCall(offMethod, new { name = setName });
                _context.Client.ToolsCall(deleteMethod, new { name = setName });
            }
            catch (Exception error)
            {
                _context.PrintResponse("");
                _context.RecordFail(Module, setStatusMethod, error.Message);

                // Attempt cleanup.
                try
                {
                    _context.Client.ToolsCall(offMethod, new { name = setName });
                    _context.Client.ToolsCall(deleteMethod, new { name = setName });
                }
                catch
                {
                    // ignored
                }
            }
        }

        private void TestPrepareMoexSetForTester()
        {
            const string method = "data_prepare_moex_set_for_tester";
            const string createMethod = "data_create_set";
            const string addMethod = "data_set_securities_add";
            const string onMethod = "data_set_on";
            const string offMethod = "data_set_off";
            const string setStatusMethod = "data_get_set_status";
            const string securityStatusMethod = "data_get_security_status";
            const string deleteMethod = "data_delete_set";

            try
            {
                // Activate and connect the MOEX server.
                _context.Client.ToolsCall("server_management_activate", new { type = MoexServerType });
                _context.Client.ToolsCall("server_instance_connect", new { type = MoexServerType });

                bool securitiesReady = false;
                DateTime waitStart = DateTime.Now;

                while ((DateTime.Now - waitStart).TotalSeconds < 120)
                {
                    string response = _context.Client.ToolsCall("server_instance_get_securities", new { type = MoexServerType });

                    if (IsSuccessResponse(response, out string text) && !string.IsNullOrEmpty(text))
                    {
                        using (var document = JsonDocument.Parse(text))
                        {
                            if (document.RootElement.TryGetProperty("count", out JsonElement countElement)
                                && countElement.GetInt32() > 0)
                            {
                                securitiesReady = true;
                                break;
                            }
                        }
                    }

                    Thread.Sleep(2000);
                }

                if (!securitiesReady)
                {
                    _context.RecordFail(Module, method, $"server '{MoexServerType}' did not provide securities within 120 seconds");
                    return;
                }

                // Remove a stale set from a previous run.
                try
                {
                    _context.Client.ToolsCall(offMethod, new { name = MoexSetName });
                }
                catch
                {
                    // ignored
                }

                try
                {
                    _context.Client.ToolsCall(deleteMethod, new { name = MoexSetName });
                }
                catch
                {
                    // ignored
                }

                DeletePhysicalSetFolder(MoexSetName);

                // Create the set.
                object createRequest = new
                {
                    name = MoexSetName,
                    source = MoexServerType,
                    source_name = MoexServerType,
                    timeframes = new[] { MoexTimeFrame },
                    date_from = "2024-01-01T00:00:00",
                    date_to = "2024-06-30T00:00:00"
                };

                _context.PrintRequest(Module, createMethod, createRequest);
                string createResponse = _context.Client.ToolsCall(createMethod, createRequest);
                _context.PrintResponse(createResponse);

                if (!IsSuccessResponse(createResponse, out _))
                {
                    _context.RecordFail(Module, method, "failed to create MOEX set for tester");
                    return;
                }

                // Add securities.
                object[] securitiesArray = MoexSecurities.Select(s => new { name = s }).ToArray();

                object addRequest = new
                {
                    name = MoexSetName,
                    securities = securitiesArray
                };

                _context.PrintRequest(Module, addMethod, addRequest);
                string addResponse = _context.Client.ToolsCall(addMethod, addRequest);
                _context.PrintResponse(addResponse);

                if (!IsSuccessResponse(addResponse, out string addText) || string.IsNullOrEmpty(addText))
                {
                    _context.RecordFail(Module, method, "failed to add securities to MOEX set");
                    return;
                }

                using (var addDocument = JsonDocument.Parse(addText))
                {
                    if (!addDocument.RootElement.TryGetProperty("added_count", out JsonElement addedCountElement)
                        || addedCountElement.GetInt32() != MoexSecurities.Length)
                    {
                        _context.RecordFail(Module, method, $"unexpected added_count: {addedCountElement}");
                        return;
                    }
                }

                // Turn the set on.
                object onRequest = new { name = MoexSetName };
                _context.PrintRequest(Module, onMethod, onRequest);
                string onResponse = _context.Client.ToolsCall(onMethod, onRequest);
                _context.PrintResponse(onResponse);

                if (!IsSuccessResponse(onResponse, out _))
                {
                    _context.RecordFail(Module, method, "failed to turn MOEX set on");
                    return;
                }

                // Wait until all securities are fully loaded.
                DateTime deadline = DateTime.Now.AddSeconds(900);

                while (DateTime.Now < deadline)
                {
                    string setStatusResponse = _context.Client.ToolsCall(setStatusMethod, new { name = MoexSetName });

                    if (IsSuccessResponse(setStatusResponse, out string setStatusText) && !string.IsNullOrEmpty(setStatusText))
                    {
                        using (var setStatusDocument = JsonDocument.Parse(setStatusText))
                        {
                            string status = setStatusDocument.RootElement.TryGetProperty("status", out JsonElement statusElement)
                                ? statusElement.GetString() ?? string.Empty
                                : string.Empty;

                            decimal percent = setStatusDocument.RootElement.TryGetProperty("percent_load", out JsonElement percentElement)
                                ? percentElement.GetDecimal()
                                : 0m;

                            if (status == "Load" && percent >= 100m)
                            {
                                bool allLoaded = true;

                                foreach (string security in MoexSecurities)
                                {
                                    string securityStatusResponse = _context.Client.ToolsCall(securityStatusMethod, new
                                    {
                                        name = MoexSetName,
                                        security = security,
                                        timeframe = MoexTimeFrame
                                    });

                                    if (!IsSuccessResponse(securityStatusResponse, out string securityStatusText)
                                        || string.IsNullOrEmpty(securityStatusText))
                                    {
                                        allLoaded = false;
                                        break;
                                    }

                                    using (var securityStatusDocument = JsonDocument.Parse(securityStatusText))
                                    {
                                        string securityStatus = securityStatusDocument.RootElement.TryGetProperty("status", out JsonElement securityStatusElement)
                                            ? securityStatusElement.GetString() ?? string.Empty
                                            : string.Empty;

                                        int objectsCount = securityStatusDocument.RootElement.TryGetProperty("objects_count", out JsonElement objectsElement)
                                            ? objectsElement.GetInt32()
                                            : 0;

                                        if (securityStatus != "Load" || objectsCount <= 0)
                                        {
                                            allLoaded = false;
                                            break;
                                        }
                                    }
                                }

                                if (allLoaded)
                                {
                                    _context.RecordPass(Module, method, $"set={MoexSetName}, securities={MoexSecurities.Length}");
                                    return;
                                }
                            }
                        }
                    }

                    Thread.Sleep(5000);
                }

                _context.RecordFail(Module, method, "MOEX set did not finish loading within 900 seconds");
            }
            catch (Exception error)
            {
                _context.PrintResponse("");
                _context.RecordFail(Module, method, $"TestPrepareMoexSetForTester failed: {error.Message}");
            }
        }

        private void TestMarketDepthHistory()
        {
            const string createMethod = "data_create_set";
            const string getMethod = "data_set_settings_get";

            // QscalpMarketDepth is the only connector with market depth history
            // (DataFeedTfMarketDepthCanLoad=false, DataFeedTfMarketDepthHistoryCanLoad=true).
            // Static permission, so no live subscription is required.

            try
            {
                _context.Client.ToolsCall("server_management_activate", new { type = QscalpServerType });
            }
            catch
            {
                // ignore - fall back to the default instance name
            }

            // positive: "MarketDepthHistory" must be accepted and round-trip in settings

            DeleteSetSafe(QscalpHistorySetName);

            object historyRequest = new
            {
                name = QscalpHistorySetName,
                source = QscalpServerType,
                source_name = QscalpServerType,
                timeframes = new[] { "MarketDepthHistory" },
                date_from = "2026-09-01T00:00:00",
                date_to = "2026-09-02T00:00:00"
            };

            _context.PrintRequest(Module, "MarketDepthHistory create", historyRequest);
            string historyCreateResponse = _context.Client.ToolsCall(createMethod, historyRequest);
            _context.PrintResponse(historyCreateResponse);

            using (var document = JsonDocument.Parse(historyCreateResponse))
            {
                JsonElement result = document.RootElement;

                if (result.TryGetProperty("IsError", out JsonElement isError) && isError.GetBoolean())
                {
                    _context.RecordFail(Module, "MarketDepthHistory create", "IsError is true");
                    return;
                }

                string text = result.GetProperty("Content")[0].GetProperty("Text").GetString() ?? string.Empty;

                using (var innerDocument = JsonDocument.Parse(text))
                {
                    JsonElement root = innerDocument.RootElement;

                    if (root.TryGetProperty("code", out _))
                    {
                        _context.RecordFail(Module, "MarketDepthHistory create", "create returned error: " + text);
                        return;
                    }

                    if (!root.TryGetProperty("timeframes", out JsonElement timeframesElement)
                        || !ContainsString(timeframesElement, "MarketDepthHistory"))
                    {
                        _context.RecordFail(Module, "MarketDepthHistory create", "timeframes does not contain MarketDepthHistory");
                        return;
                    }
                }
            }

            _context.RecordPass(Module, "MarketDepthHistory create", "set with MarketDepthHistory created");

            _context.PrintRequest(Module, "MarketDepthHistory settings get", new { name = QscalpHistorySetName });
            string historyGetResponse = _context.Client.ToolsCall(getMethod, new { name = QscalpHistorySetName });
            _context.PrintResponse(historyGetResponse);

            using (var document = JsonDocument.Parse(historyGetResponse))
            {
                JsonElement result = document.RootElement;

                if (!result.TryGetProperty("IsError", out JsonElement isError) || isError.GetBoolean())
                {
                    _context.RecordFail(Module, "MarketDepthHistory settings get", "IsError is true");
                    return;
                }

                string text = result.GetProperty("Content")[0].GetProperty("Text").GetString() ?? string.Empty;

                using (var innerDocument = JsonDocument.Parse(text))
                {
                    if (!innerDocument.RootElement.TryGetProperty("timeframes", out JsonElement timeframesElement)
                        || !ContainsString(timeframesElement, "MarketDepthHistory"))
                    {
                        _context.RecordFail(Module, "MarketDepthHistory settings get", "settings timeframes does not contain MarketDepthHistory");
                        return;
                    }
                }
            }

            _context.RecordPass(Module, "MarketDepthHistory settings get", "MarketDepthHistory round-trips in settings");

            // negative: live "MarketDepth" must be rejected for a history-only server

            DeleteSetSafe(QscalpLiveSetName);

            object liveRequest = new
            {
                name = QscalpLiveSetName,
                source = QscalpServerType,
                source_name = QscalpServerType,
                timeframes = new[] { "MarketDepth" },
                date_from = "2026-09-01T00:00:00",
                date_to = "2026-09-02T00:00:00"
            };

            _context.PrintRequest(Module, "MarketDepth live reject", liveRequest);
            string liveCreateResponse = _context.Client.ToolsCall(createMethod, liveRequest);
            _context.PrintResponse(liveCreateResponse);

            using (var document = JsonDocument.Parse(liveCreateResponse))
            {
                JsonElement result = document.RootElement;

                string text = result.TryGetProperty("Content", out JsonElement content) && content.GetArrayLength() > 0
                    ? content[0].GetProperty("Text").GetString() ?? string.Empty
                    : string.Empty;

                bool rejected = false;

                if (!string.IsNullOrEmpty(text))
                {
                    using (var innerDocument = JsonDocument.Parse(text))
                    {
                        if (innerDocument.RootElement.TryGetProperty("code", out _))
                        {
                            rejected = true;
                        }
                    }
                }

                if (!rejected)
                {
                    _context.RecordFail(Module, "MarketDepth live reject", "live MarketDepth was not rejected for QscalpMarketDepth");
                    return;
                }
            }

            _context.RecordPass(Module, "MarketDepth live reject", "live MarketDepth correctly rejected for QscalpMarketDepth");

            DeleteSetSafe(QscalpHistorySetName);
            DeleteSetSafe(QscalpLiveSetName);
        }

        private bool ContainsString(JsonElement arrayElement, string value)
        {
            if (arrayElement.ValueKind != JsonValueKind.Array)
            {
                return false;
            }

            foreach (JsonElement item in arrayElement.EnumerateArray())
            {
                if (item.ValueKind == JsonValueKind.String && item.GetString() == value)
                {
                    return true;
                }
            }

            return false;
        }

        private bool IsSuccessResponse(string response, out string text)
        {
            text = string.Empty;

            try
            {
                using (var document = JsonDocument.Parse(response))
                {
                    JsonElement result = document.RootElement;

                    if (!result.TryGetProperty("IsError", out JsonElement isError) || isError.GetBoolean())
                    {
                        return false;
                    }

                    if (!result.TryGetProperty("Content", out JsonElement content) || content.GetArrayLength() == 0)
                    {
                        return false;
                    }

                    text = content[0].GetProperty("Text").GetString() ?? string.Empty;
                    return true;
                }
            }
            catch
            {
                return false;
            }
        }

        private bool ValidateSetStatusPayload(string setStatusText, out string error)
        {
            error = string.Empty;

            try
            {
                using (JsonDocument document = JsonDocument.Parse(setStatusText))
                {
                    JsonElement root = document.RootElement;

                    if (!root.TryGetProperty("finished", out JsonElement finished)
                        || (finished.ValueKind != JsonValueKind.True && finished.ValueKind != JsonValueKind.False))
                    {
                        error = "'finished' is missing or not a boolean";
                        return false;
                    }

                    if (finished.ValueKind != JsonValueKind.True)
                    {
                        error = "'finished' is false after download reported Load";
                        return false;
                    }

                    if (!root.TryGetProperty("incomplete_loaders", out JsonElement incomplete)
                        || incomplete.ValueKind != JsonValueKind.Array)
                    {
                        error = "'incomplete_loaders' is missing or not an array";
                        return false;
                    }

                    foreach (JsonElement loader in incomplete.EnumerateArray())
                    {
                        if (loader.ValueKind != JsonValueKind.Object
                            || !loader.TryGetProperty("security", out JsonElement security)
                            || security.ValueKind != JsonValueKind.String
                            || !loader.TryGetProperty("timeframe", out JsonElement timeframe)
                            || timeframe.ValueKind != JsonValueKind.String
                            || !loader.TryGetProperty("status", out JsonElement status)
                            || status.ValueKind != JsonValueKind.String
                            || !loader.TryGetProperty("pieces", out JsonElement loaderPieces))
                        {
                            error = "'incomplete_loaders' item is missing security/timeframe/status/pieces";
                            return false;
                        }

                        if (!ValidatePieceProgress(loaderPieces, out error))
                        {
                            return false;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                error = "invalid JSON: " + ex.Message;
                return false;
            }

            return true;
        }

        private bool ValidateSecurityStatusPayload(string securityStatusText, out string error)
        {
            error = string.Empty;

            try
            {
                using (JsonDocument document = JsonDocument.Parse(securityStatusText))
                {
                    JsonElement root = document.RootElement;

                    if (!root.TryGetProperty("pieces", out JsonElement pieces))
                    {
                        error = "'pieces' is missing";
                        return false;
                    }

                    return ValidatePieceProgress(pieces, out error);
                }
            }
            catch (Exception ex)
            {
                error = "invalid JSON: " + ex.Message;
                return false;
            }
        }

        private bool ValidatePieceProgress(JsonElement pieces, out string error)
        {
            error = string.Empty;

            if (pieces.ValueKind != JsonValueKind.Object)
            {
                error = "'pieces' is not an object";
                return false;
            }

            if (!pieces.TryGetProperty("total", out JsonElement totalElement)
                || !pieces.TryGetProperty("loaded", out JsonElement loadedElement)
                || !pieces.TryGetProperty("missing", out JsonElement missingElement)
                || !totalElement.TryGetInt32(out int total)
                || !loadedElement.TryGetInt32(out int loaded)
                || !missingElement.TryGetInt32(out int missing))
            {
                error = "'pieces' is missing integer counters total/loaded/missing";
                return false;
            }

            if (total < 0 || loaded < 0 || missing < 0 || loaded + missing != total)
            {
                error = $"'pieces' counters are inconsistent: total={total}, loaded={loaded}, missing={missing}";
                return false;
            }

            if (!pieces.TryGetProperty("first_missing", out JsonElement firstMissing)
                || firstMissing.ValueKind != JsonValueKind.Array)
            {
                error = "'pieces.first_missing' is missing or not an array";
                return false;
            }

            int firstMissingCount = firstMissing.GetArrayLength();

            if (firstMissingCount > 10 || firstMissingCount > missing)
            {
                error = $"'pieces.first_missing' length {firstMissingCount} exceeds limit or missing count {missing}";
                return false;
            }

            foreach (JsonElement item in firstMissing.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object
                    || !item.TryGetProperty("start", out _)
                    || !item.TryGetProperty("end", out _)
                    || !item.TryGetProperty("attempts", out _)
                    || !item.TryGetProperty("status", out _))
                {
                    error = "'pieces.first_missing' item is missing start/end/attempts/status";
                    return false;
                }
            }

            return true;
        }

        private string EnsureFinamServerInstance()
        {
            try
            {
                // Activate the default Finam server instance (instance 0).
                // server_management_activate creates the server if it does not exist.
                string activateResponse = _context.Client.ToolsCall("server_management_activate",
                    new { type = TestServerType });

                using (var document = JsonDocument.Parse(activateResponse))
                {
                    JsonElement result = document.RootElement;

                    if (!result.GetProperty("IsError").GetBoolean())
                    {
                        string text = result.GetProperty("Content")[0].GetProperty("Text").GetString() ?? string.Empty;

                        using (var innerDocument = JsonDocument.Parse(text))
                        {
                            foreach (JsonElement item in innerDocument.RootElement.EnumerateArray())
                            {
                                string name = item.GetProperty("name").GetString() ?? string.Empty;

                                if (!string.IsNullOrEmpty(name))
                                {
                                    return name;
                                }
                            }
                        }
                    }
                }
            }
            catch
            {
                // ignored - fall back to the default instance name
            }

            // Assume the default instance exists
            return TestServerType;
        }
    }
}
