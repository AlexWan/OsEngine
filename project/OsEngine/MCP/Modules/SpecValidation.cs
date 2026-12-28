/*
 * Your rights to use code governed by this license https://github.com/AlexWan/OsEngine/blob/master/LICENSE
 * Ваши права на использование кода регулируются данной лицензией http://o-s-a.net/doc/license_simple_engine.pdf
*/

using System;
using System.Collections.Generic;
using System.Text.Json;
using OsEngine.Entity;

namespace OsEngine.MCP.Modules
{
    internal static class SpecValidation
    {
        internal static object Schema => new { type = "boolean", description = "Require positive Lot, PriceStep and PriceStepCost from SecuritiesSettings.txt for every loaded security (default false)" };

        internal static bool Enabled(JsonElement parameters)
        {
            if (parameters.ValueKind != JsonValueKind.Object ||
                !parameters.TryGetProperty("strict_specs", out JsonElement value)) return false;
            if (value.ValueKind != JsonValueKind.True && value.ValueKind != JsonValueKind.False)
                throw new ArgumentException("strict_specs must be a boolean");
            return value.GetBoolean();
        }

        internal static List<string> Errors(List<Security> securities, Dictionary<string, string> fields)
        {
            List<string> errors = new List<string>();
            if (securities == null || securities.Count == 0)
            {
                errors.Add("No securities loaded");
                return errors;
            }
            foreach (Security security in securities)
            {
                if (security == null || string.IsNullOrWhiteSpace(security.Name))
                {
                    errors.Add("<empty security>: missing or invalid in SecuritiesSettings.txt: Lot, PriceStep, PriceStepCost");
                    continue;
                }
                string missing = null;
                if (fields == null || !fields.TryGetValue(security.Name, out missing))
                    missing = "Lot, PriceStep, PriceStepCost";
                if (!string.IsNullOrEmpty(missing))
                    errors.Add(security.Name + ": missing or invalid in SecuritiesSettings.txt: " + missing);
            }
            return errors;
        }
    }
}
