// FundingWikiMonitor — offline-проверка тематических стилей новых строк.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Windows.Forms;
using OsEngine.Entity;
using OsEngine.Robots.FundingSet;

namespace OsEngine.Tests.FundingUnits
{
    internal static partial class Program
    {
        private static void CaseFundingWikiMonitorTheme()
        {
            Console.WriteLine("-- FundingWikiMonitor themed rows");

            DataGridView grid = new DataGridView();

            try
            {
                Color foreground = Color.FromArgb(216, 222, 232);
                Color background = Color.FromArgb(20, 28, 42);
                DataGridViewCellStyle style = new DataGridViewCellStyle();
                style.ForeColor = foreground;
                style.BackColor = background;
                grid.DefaultCellStyle = style;
                grid.RowsDefaultCellStyle = (DataGridViewCellStyle)style.Clone();
                grid.Columns.Add(new DataGridViewTextBoxColumn());
                grid.Columns.Add(new DataGridViewTextBoxColumn());

                object monitor = RuntimeHelpers.GetUninitializedObject(typeof(FundingWikiMonitor));
                FieldInfo gridField = typeof(FundingWikiMonitor).GetField("_tableDataGrid",
                    BindingFlags.Instance | BindingFlags.NonPublic);
                gridField.SetValue(monitor, grid);

                MethodInfo ensureRow = typeof(FundingWikiMonitor).GetMethod("EnsureRow",
                    BindingFlags.Instance | BindingFlags.NonPublic);
                int rowIndex = (int)ensureRow.Invoke(monitor, new object[] { "BTCUSDT.P" });
                DataGridViewRow row = grid.Rows[rowIndex];

                Check("MTH1 new row has explicit theme foreground",
                    row.DefaultCellStyle.ForeColor == foreground,
                    "foreground=" + row.DefaultCellStyle.ForeColor);
                Check("MTH2 new row has explicit theme background",
                    row.DefaultCellStyle.BackColor == background,
                    "background=" + row.DefaultCellStyle.BackColor);

                Color newForeground = Color.FromArgb(20, 49, 45);
                Color newBackground = Color.FromArgb(215, 239, 236);
                grid.RowsDefaultCellStyle.ForeColor = newForeground;
                grid.RowsDefaultCellStyle.BackColor = newBackground;
                MethodInfo applyRowTheme = typeof(FundingWikiMonitor).GetMethod("ApplyRowTheme",
                    BindingFlags.Instance | BindingFlags.NonPublic);
                applyRowTheme.Invoke(monitor, new object[] { row });

                Check("MTH3 existing row cell foreground is refreshed",
                    row.Cells[0].Style.ForeColor == newForeground,
                    "foreground=" + row.Cells[0].Style.ForeColor);
                Check("MTH4 existing row cell background is refreshed",
                    row.Cells[0].Style.BackColor == newBackground,
                    "background=" + row.Cells[0].Style.BackColor);
            }
            finally
            {
                grid.Dispose();
            }
        }

        private static void CaseFundingWikiMonitorPercentFormat()
        {
            Console.WriteLine("-- FundingWikiMonitor percent formatting");

            MethodInfo format = typeof(FundingWikiMonitor).GetMethod("FormatFundingPercent",
                BindingFlags.Static | BindingFlags.NonPublic);

            Check("MTH5 percent formatter exists", format != null,
                format == null ? "missing" : "ok");

            if (format == null)
            {
                return;
            }

            Check("MTH6 trailing zeros are trimmed",
                (string)format.Invoke(null, new object[] { 0.038000m }) == 0.038m.ToString("0.######"),
                (string)format.Invoke(null, new object[] { 0.038000m }));
            Check("MTH7 percent is rounded to six decimals",
                (string)format.Invoke(null, new object[] { 0.123456789m }) == 0.123457m.ToString("0.######"),
                (string)format.Invoke(null, new object[] { 0.123456789m }));
            Check("MTH8 six decimal precision is preserved",
                (string)format.Invoke(null, new object[] { 0.000001m }) == 0.000001m.ToString("0.######"),
                (string)format.Invoke(null, new object[] { 0.000001m }));
            Check("MTH9 missing percent is empty",
                (string)format.Invoke(null, new object[] { null }) == string.Empty,
                (string)format.Invoke(null, new object[] { null }));
            Check("MTH10 rounded negative zero is normalized",
                (string)format.Invoke(null, new object[] { -0.0000001m }) == "0",
                (string)format.Invoke(null, new object[] { -0.0000001m }));
        }

        private static void CaseFundingWikiMonitorBufferedRows()
        {
            Console.WriteLine("-- FundingWikiMonitor buffered rows");

            MethodInfo tryUpdateTable = typeof(FundingWikiMonitor).GetMethod("TryUpdateTable",
                BindingFlags.Instance | BindingFlags.NonPublic);

            Check("MTH11 buffered table painter exists", tryUpdateTable != null,
                tryUpdateTable == null ? "missing" : "ok");

            if (tryUpdateTable == null)
            {
                return;
            }

            DataGridView grid = new DataGridView();
            grid.AllowUserToAddRows = false;

            try
            {
                for (int i = 0; i < 10; i++)
                {
                    grid.Columns.Add(new DataGridViewTextBoxColumn());
                }

                object monitor = RuntimeHelpers.GetUninitializedObject(typeof(FundingWikiMonitor));
                ((FundingWikiMonitor)monitor).StartProgram = StartProgram.IsOsTrader;
                Type rowDataType = typeof(FundingWikiMonitor).GetNestedType("FundingWikiRowData",
                    BindingFlags.NonPublic);
                Type dictionaryType = typeof(Dictionary<,>).MakeGenericType(typeof(string), rowDataType);
                IDictionary rows = (IDictionary)Activator.CreateInstance(dictionaryType);
                rows.Add("MOEX|SBERF", CreateFundingWikiRowData(rowDataType, "MOEX|SBERF", "SBERF", "MOEX"));
                rows.Add("Bybit|BTCUSDT.P", CreateFundingWikiRowData(rowDataType, "Bybit|BTCUSDT.P", "BTCUSDT.P", "Bybit"));
                rows.Add("Binance|BTCUSDT.P", CreateFundingWikiRowData(rowDataType, "Binance|BTCUSDT.P", "BTCUSDT.P", "Binance"));

                typeof(FundingWikiMonitor).GetField("_tableDataGrid", BindingFlags.Instance | BindingFlags.NonPublic)
                    .SetValue(monitor, grid);
                typeof(FundingWikiMonitor).GetField("_fundingRows", BindingFlags.Instance | BindingFlags.NonPublic)
                    .SetValue(monitor, rows);
                typeof(FundingWikiMonitor).GetField("_fundingRowsLocker", BindingFlags.Instance | BindingFlags.NonPublic)
                    .SetValue(monitor, new object());
                FieldInfo lastUpdate = typeof(FundingWikiMonitor).GetField("_lastTimeUpdateTable",
                    BindingFlags.Instance | BindingFlags.NonPublic);

                lastUpdate.SetValue(monitor, DateTime.Now);
                tryUpdateTable.Invoke(monitor, null);
                Check("MTH12 limiter only defers painting", grid.Rows.Count == 0,
                    "rows=" + grid.Rows.Count);

                lastUpdate.SetValue(monitor, DateTime.MinValue);
                tryUpdateTable.Invoke(monitor, null);
                Check("MTH13 all buffered rows are painted", grid.Rows.Count == 3,
                    "rows=" + grid.Rows.Count);

                int duplicateNames = 0;

                for (int i = 0; i < grid.Rows.Count; i++)
                {
                    if (grid.Rows[i].Cells[0].Value != null
                        && grid.Rows[i].Cells[0].Value.ToString() == "BTCUSDT.P")
                    {
                        duplicateNames++;
                    }
                }

                Check("MTH14 same names from different exchanges stay distinct", duplicateNames == 2,
                    "duplicates=" + duplicateNames);

                lastUpdate.SetValue(monitor, DateTime.MinValue);
                tryUpdateTable.Invoke(monitor, null);
                Check("MTH15 repaint does not duplicate rows", grid.Rows.Count == 3,
                    "rows=" + grid.Rows.Count);
            }
            finally
            {
                grid.Dispose();
            }
        }

        private static object CreateFundingWikiRowData(Type rowDataType, string key,
            string securityName, string exchange)
        {
            object data = RuntimeHelpers.GetUninitializedObject(rowDataType);
            SetFundingWikiRowField(data, "Key", key);
            SetFundingWikiRowField(data, "SecurityName", securityName);
            SetFundingWikiRowField(data, "SecurityClass", "Test");
            SetFundingWikiRowField(data, "Exchange", exchange);
            SetFundingWikiRowField(data, "PreviousFundingTime", string.Empty);
            SetFundingWikiRowField(data, "NextFundingTime", string.Empty);
            SetFundingWikiRowField(data, "IntervalMinutes", null);
            SetFundingWikiRowField(data, "CurrentFunding", string.Empty);
            SetFundingWikiRowField(data, "LastFunding", string.Empty);
            SetFundingWikiRowField(data, "AverageFunding", string.Empty);
            SetFundingWikiRowField(data, "HistoryCount", 1);
            return data;
        }

        private static void SetFundingWikiRowField(object data, string name, object value)
        {
            data.GetType().GetField(name).SetValue(data, value);
        }
    }
}
