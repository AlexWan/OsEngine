/*
 * Your rights to use code governed by this license http://o-s-a.net/doc/license_simple_engine.pdf
 *Ваши права на использование кода регулируются данной лицензией http://o-s-a.net/doc/license_simple_engine.pdf
*/
using System;
using System.Drawing;
using System.Runtime.CompilerServices;
using System.Windows.Forms;
using System.Windows.Forms.DataVisualization.Charting;
using System.Windows.Forms.Integration;

namespace OsEngine.Charts
{
    /// <summary>
    /// Attaches a WinForms Chart to a WindowsFormsHost without painting it at zero client size.
    /// </summary>
    internal static class ChartHostSafety
    {
        private sealed class PendingAttach
        {
            public Chart Chart;

            public System.Windows.SizeChangedEventHandler Handler;
        }

        private static readonly ConditionalWeakTable<WindowsFormsHost, PendingAttach> _pending =
            new ConditionalWeakTable<WindowsFormsHost, PendingAttach>();

        internal static void Attach(WindowsFormsHost host, Chart chart)
        {
            if (host == null)
            {
                throw new ArgumentNullException(nameof(host));
            }

            if (chart == null)
            {
                throw new ArgumentNullException(nameof(chart));
            }

            // ApplyBoundsConstraints is bypassed before the handle exists, so the floor must precede the attach.
            chart.MinimumSize = new Size(1, 1);
            chart.SuppressExceptions = true;

            Chart displaced = null;
            PendingAttach previous;
            if (_pending.TryGetValue(host, out previous))
            {
                if (ReferenceEquals(previous.Chart, chart))
                {
                    // Cleanup paths null out Child while the pending entry is alive, so restore the detached chart without a second subscription.
                    host.Child = chart;
                    if (host.ActualWidth >= 1 && host.ActualHeight >= 1)
                    {
                        host.SizeChanged -= previous.Handler;
                        _pending.Remove(host);
                        chart.Visible = true;
                    }
                    else
                    {
                        // The Child assignment syncs Visible from the host, so the hidden state is reapplied here.
                        chart.Visible = false;
                    }

                    return;
                }

                host.SizeChanged -= previous.Handler;
                _pending.Remove(host);
                displaced = previous.Chart;
            }

            host.Child = chart;

            if (displaced != null && !displaced.IsDisposed)
            {
                // A displaced pending chart has no other owner, so it is disposed here.
                displaced.Dispose();
            }

            if (host.ActualWidth >= 1 && host.ActualHeight >= 1)
            {
                chart.Visible = true;
                return;
            }

            chart.Visible = false;

            // An empty host never measures above zero, so Child is set first and visibility waits for a real size.
            PendingAttach pending = new PendingAttach();
            pending.Chart = chart;
            pending.Handler = Host_SizeChanged;
            _pending.Add(host, pending);
            host.SizeChanged += Host_SizeChanged;
        }

        private static void Host_SizeChanged(object sender, System.Windows.SizeChangedEventArgs e)
        {
            WindowsFormsHost host = sender as WindowsFormsHost;
            if (host == null)
            {
                return;
            }

            PendingAttach pending;
            if (!_pending.TryGetValue(host, out pending))
            {
                return;
            }

            if (host.ActualWidth < 1 || host.ActualHeight < 1)
            {
                return;
            }

            host.SizeChanged -= pending.Handler;
            _pending.Remove(host);
            if (pending.Chart.IsDisposed)
            {
                return;
            }

            pending.Chart.Visible = true;
        }
    }
}
