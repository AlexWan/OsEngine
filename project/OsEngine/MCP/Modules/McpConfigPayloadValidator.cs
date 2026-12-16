/*
 * Your rights to use code governed by this license https://github.com/AlexWan/OsEngine/blob/master/LICENSE
 * Ваши права на использование кода регулируются данной лицензией http://o-s-a.net/doc/license_simple_engine.pdf
*/

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using OsEngine.Logging;
using OsEngine.MCP.Json;

namespace OsEngine.MCP.Modules
{
    /// <summary>
    /// Rejects set_config payloads with unknown, wrongly-typed or null top-level fields before any field is applied.
    /// Field tables are derived from the actual InputSchema of the tools, so the schema stays the single source of truth.
    /// </summary>
    public static class McpConfigPayloadValidator
    {
        #region Fields

        private static readonly string[] FamilyTools = new string[]
        {
            "bot_set_config_tab_simple",
            "bot_set_config_tab_screener",
            "bot_set_config_tab_index",
            "bot_set_config_tab_pair",
            "tester_data_set_config",
            "tester_execution_set_config",
            "tester_portfolio_set_config",
            "tester_charges_set_config",
            "optimizer_data_set_config",
            "optimizer_dividends_set_config",
            "optimizer_bot_tab_set_config"
        };

        // Handlers accept bot_id as a name or as a numeric index; the schema word "string" alone is narrower than the accepted form.
        private static readonly Dictionary<string, string> KindOverrides = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            { "bot_set_config_tab_simple.bot_id", "string|integer" },
            { "bot_set_config_tab_screener.bot_id", "string|integer" },
            { "bot_set_config_tab_index.bot_id", "string|integer" },
            { "bot_set_config_tab_pair.bot_id", "string|integer" }
        };

        // SetExecutionConfig treats an explicit JSON null on order_execution_type as "leave unchanged"; every other null is a payload error.
        private static readonly HashSet<string> NullAllowed = new HashSet<string>(StringComparer.Ordinal)
        {
            "tester_execution_set_config.order_execution_type"
        };

        // ExecutionAndPublication: the first calls from concurrent tool threads must build the schema tables exactly once.
        private static readonly Lazy<Dictionary<string, Dictionary<string, string>>> Tables =
            new Lazy<Dictionary<string, Dictionary<string, string>>>(BuildTables, LazyThreadSafetyMode.ExecutionAndPublication);

        private const int MaxReportedIssues = 10;
        private const int MaxReportedNameLength = 64;

        #endregion

        #region Public methods

        /// <summary>
        /// Validates top-level payload properties against the tool's InputSchema plus code-confirmed overlays.
        /// On any problem logs one rejection line and throws ArgumentException naming the tool and the offending fields; no payload value is echoed.
        /// </summary>
        public static void Validate(JsonElement parameters, string toolName, Action<string, LogMessageType> log)
        {
            if (!Tables.Value.TryGetValue(toolName, out Dictionary<string, string> fields))
            {
                throw new ArgumentException(toolName + ": tool is unknown to the set_config payload validator");
            }

            List<string> unknownProblems = new List<string>();
            List<string> typeProblems = new List<string>();

            foreach (JsonProperty property in parameters.EnumerateObject())
            {
                if (!fields.TryGetValue(property.Name, out string declaredType))
                {
                    unknownProblems.Add("Unknown property '" + SanitizeName(property.Name) + "'");
                    continue;
                }

                if (property.Value.ValueKind == JsonValueKind.Null && NullAllowed.Contains(toolName + "." + property.Name))
                {
                    continue;
                }

                if (KindOverrides.TryGetValue(toolName + "." + property.Name, out string allowedKinds))
                {
                    if (!KindMatchesKinds(allowedKinds, property.Value))
                    {
                        typeProblems.Add("Property '" + SanitizeName(property.Name) + "' must be " + allowedKinds
                            + ", got " + KindWord(property.Value));
                    }

                    continue;
                }

                if (!KindMatchesSchemaType(declaredType, property.Value))
                {
                    typeProblems.Add("Property '" + SanitizeName(property.Name) + "' must be " + declaredType
                        + ", got " + KindWord(property.Value));
                }
            }

            if (unknownProblems.Count == 0 && typeProblems.Count == 0)
            {
                return;
            }

            List<string> problems = new List<string>(unknownProblems);
            problems.AddRange(typeProblems);

            string message = toolName + ": invalid payload: " + string.Join("; ", problems.Take(MaxReportedIssues));
            if (problems.Count > MaxReportedIssues)
            {
                message += " (+" + (problems.Count - MaxReportedIssues) + " more)";
            }

            log?.Invoke("Rejected " + message, LogMessageType.Error);
            throw new ArgumentException(message);
        }

        #endregion

        #region Table building

        private static Dictionary<string, Dictionary<string, string>> BuildTables()
        {
            List<McpTool> tools = new List<McpTool>();
            tools.AddRange(new RobotsApi(null).GetTools());
            tools.AddRange(new TesterApi(null).GetTools());
            tools.AddRange(new OptimizerApi(null).GetTools());

            Dictionary<string, Dictionary<string, string>> tables = new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);

            foreach (McpTool tool in tools.Where(x => FamilyTools.Contains(x.Name)))
            {
                tables[tool.Name] = BuildFieldTable(tool.InputSchema);
            }

            // A family tool missing here means its schema name changed; refusing silently would drop the validation gate for that tool.
            foreach (string toolName in FamilyTools)
            {
                if (!tables.ContainsKey(toolName))
                {
                    throw new InvalidOperationException("McpConfigPayloadValidator: tool schema not found: " + toolName);
                }
            }

            return tables;
        }

        private static Dictionary<string, string> BuildFieldTable(object inputSchema)
        {
            // Exactly one nesting level is read: nested properties (auto_formula, securities.items) are out of this validator's scope.
            using JsonDocument schemaDoc = JsonDocument.Parse(JsonSerializer.Serialize(inputSchema));

            Dictionary<string, string> table = new Dictionary<string, string>(StringComparer.Ordinal);

            if (!schemaDoc.RootElement.TryGetProperty("properties", out JsonElement properties))
            {
                return table;
            }

            foreach (JsonProperty property in properties.EnumerateObject())
            {
                string type = "string";
                if (property.Value.ValueKind == JsonValueKind.Object
                    && property.Value.TryGetProperty("type", out JsonElement typeElement)
                    && typeElement.ValueKind == JsonValueKind.String)
                {
                    type = typeElement.GetString();
                }

                table[property.Name] = type;
            }

            return table;
        }

        #endregion

        #region Kind checks

        private static bool KindMatchesSchemaType(string declaredType, JsonElement value)
        {
            switch (declaredType)
            {
                case "boolean":
                    return value.ValueKind == JsonValueKind.True || value.ValueKind == JsonValueKind.False;
                case "integer":
                    return IsIntegerNumber(value);
                case "number":
                    return value.ValueKind == JsonValueKind.Number;
                case "array":
                    return value.ValueKind == JsonValueKind.Array;
                case "object":
                    return value.ValueKind == JsonValueKind.Object;
                default:
                    return value.ValueKind == JsonValueKind.String;
            }
        }

        private static bool KindMatchesKinds(string allowedKinds, JsonElement value)
        {
            foreach (string allowed in allowedKinds.Split('|'))
            {
                if (KindMatchesSchemaType(allowed, value))
                {
                    return true;
                }
            }

            return false;
        }

        // A number is reported as integer when it fits Int64 without a fraction; JsonValueKind alone does not split number formats.
        private static bool IsIntegerNumber(JsonElement value)
        {
            return value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out long _);
        }

        private static string KindWord(JsonElement value)
        {
            switch (value.ValueKind)
            {
                case JsonValueKind.Object: return "object";
                case JsonValueKind.Array: return "array";
                case JsonValueKind.String: return "string";
                case JsonValueKind.Number: return IsIntegerNumber(value) ? "integer" : "number";
                case JsonValueKind.True: return "boolean";
                case JsonValueKind.False: return "boolean";
                case JsonValueKind.Null: return "null";
                default: return "unexpected";
            }
        }

        private static string SanitizeName(string name)
        {
            char[] characters = name.ToCharArray();
            for (int i = 0; i < characters.Length; i++)
            {
                if (char.IsControl(characters[i]))
                {
                    characters[i] = '?';
                }
            }

            string clean = new string(characters);
            return clean.Length <= MaxReportedNameLength ? clean : clean.Substring(0, MaxReportedNameLength);
        }

        #endregion
    }
}
