using System;
using System.IO;
using System.Reflection;
using System.Runtime.Serialization;
using System.Security.Cryptography;
using System.Threading.Tasks;
using OsEngine.Market.Servers.Alor;

// Matrix for AlorServerRealization.TryGetMovedOrderNumber, the parser of the warptrans limit-move response.
// A successful PUT actions/limit voids the old id and carries the live one in orderNumber as a JSON string.
// Only String and Integer tokens are accepted; anything else must return false without throwing.
// Exit: 0 GREEN, 1 assertion failure, 2 fatal or method missing. Method missing means the fix is not in the loaded dll.
#pragma warning disable SYSLIB0050
internal static class Program
{
    private static readonly (string Name, string Input, bool Ok, string Out)[] Matrix =
    {
        ("m01_string_id", "{\"message\":\"success\",\"orderNumber\":\"123456\"}", true, "123456"),
        ("m02_integer_id", "{\"orderNumber\":789}", true, "789"),
        ("m03_field_absent", "{\"message\":\"success\"}", false, null),
        ("m04_non_json", "not json at all", false, null),
        ("m05_empty", "", false, null),
        ("m06_null_content", null, false, null),
        ("m07_null_token", "{\"orderNumber\":null}", false, null),
        ("m08_bool_token", "{\"orderNumber\":true}", false, null),
        ("m09_empty_string_value", "{\"orderNumber\":\"\"}", true, ""),
        ("m10_float_token", "{\"orderNumber\":4.5}", false, null),
        ("m11_whitespace_value", "{\"orderNumber\":\" 42 \"}", true, " 42 "),
        ("m12_whitespace_content", " {\"message\":\"success\",\"orderNumber\":\"8\"} ", true, "8"),
        ("m13_biginteger", "{\"orderNumber\":99999999999999999999}", true, "99999999999999999999"),
    };

    private static int Main(string[] args)
    {
        AppDomain.CurrentDomain.UnhandledException += delegate (object s, UnhandledExceptionEventArgs e)
        {
            Console.WriteLine("FATAL unhandled: " + e.ExceptionObject);
            Environment.Exit(2);
        };

        TaskScheduler.UnobservedTaskException += delegate (object s, UnobservedTaskExceptionEventArgs e)
        {
            Console.WriteLine("FATAL unobserved: " + e.Exception);
            Environment.Exit(2);
        };

        Console.WriteLine("sha256 " + Sha256Of(typeof(AlorServerRealization).Assembly.Location));

        MethodInfo method = typeof(AlorServerRealization).GetMethod("TryGetMovedOrderNumber",
            BindingFlags.NonPublic | BindingFlags.Instance);

        if (method == null)
        {
            Console.WriteLine("FATAL method missing (fix not in loaded dll)");
            return 2;
        }

        // The parser is stateless. The uninitialized instance skips constructor threads and keeps the unit in-process.
        object instance = FormatterServices.GetUninitializedObject(typeof(AlorServerRealization));
        int fails = 0;

        for (int i = 0; i < Matrix.Length; i++)
        {
            object[] arguments = new object[] { Matrix[i].Input, null };
            bool ok = (bool)method.Invoke(instance, arguments);
            string actual = (string)arguments[1];

            bool pass = ok == Matrix[i].Ok
                && (Matrix[i].Out == null ? string.IsNullOrEmpty(actual) : actual == Matrix[i].Out);

            Console.WriteLine((pass ? "PASS " : "FAIL ") + Matrix[i].Name
                + " ret=" + ok + " out=" + (actual == null ? "<null>" : "\"" + actual + "\""));

            if (pass == false)
            {
                fails++;
            }
        }

        Console.WriteLine(fails == 0
            ? "U1 GREEN cells=" + Matrix.Length
            : "U1 FAIL failures=" + fails);

        return fails == 0 ? 0 : 1;
    }

    private static string Sha256Of(string path)
    {
        using (SHA256 sha = SHA256.Create())
        using (FileStream stream = File.OpenRead(path))
        {
            return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "");
        }
    }
}
#pragma warning restore SYSLIB0050
