using System.IO;
using System.Drawing;
using System.Drawing.Drawing2D;
using Heimdall.Core.Models;
using WinForms = System.Windows.Forms;

namespace Heimdall.App;

/// <summary>
/// Isolated WinForms NotifyIcon wrapper for system tray status and thermal cutoff alerts.
/// </summary>
public sealed class TrayManager : IDisposable
{
    private readonly WinForms.NotifyIcon _notifyIcon;
    private readonly WinForms.ToolStripMenuItem _toggleLogItem;
    private readonly Icon _icon;
    private DateTime _lastBalloonUtc = DateTime.MinValue;
    private bool _disposed;

    public event Action? OpenRequested;
    public event Action? ToggleLoggingRequested;
    public event Action? ExitRequested;

    public TrayManager()
    {
        _icon = CreateTrayIcon();
        var menu = new WinForms.ContextMenuStrip();

        var openItem = new WinForms.ToolStripMenuItem("Open Dashboard");
        openItem.Click += (_, _) => OpenRequested?.Invoke();

        _toggleLogItem = new WinForms.ToolStripMenuItem("Start CSV Logging");
        _toggleLogItem.Click += (_, _) => ToggleLoggingRequested?.Invoke();

        var exitItem = new WinForms.ToolStripMenuItem("Safe Exit");
        exitItem.Click += (_, _) => ExitRequested?.Invoke();

        menu.Items.Add(openItem);
        menu.Items.Add(_toggleLogItem);
        menu.Items.Add(new WinForms.ToolStripSeparator());
        menu.Items.Add(exitItem);

        _notifyIcon = new WinForms.NotifyIcon
        {
            Icon = _icon,
            Text = "Heimdall (Read-Only)",
            Visible = true,
            ContextMenuStrip = menu
        };
        _notifyIcon.DoubleClick += (_, _) => OpenRequested?.Invoke();
    }

    public void UpdateTelemetry(TelemetrySnapshot snap, bool isLogging)
    {
        if (_disposed) return;

        _toggleLogItem.Text = isLogging ? "Stop CSV Logging" : "Start CSV Logging";

        string cpu = snap.Ec.CpuTempC.HasValue ? $"{snap.Ec.CpuTempC}°C" : "--";
        int? gpuT = snap.Ec.GpuTempC ?? snap.Gpu.TempC;
        string gpu = gpuT.HasValue ? $"{gpuT}°C" : "--";
        string r1 = snap.Ec.Fan1Rpm.HasValue ? $"{snap.Ec.Fan1Rpm}" : "--";
        string r2 = snap.Ec.Fan2Rpm.HasValue ? $"{snap.Ec.Fan2Rpm}" : "--";

        string tip = $"Heimdall | CPU {cpu} | GPU {gpu} | Fan {r1}/{r2}";
        if (tip.Length > 63) tip = tip[..63];
        _notifyIcon.Text = tip;

        if (snap.GuardState == GuardState.Cutoff && (DateTime.UtcNow - _lastBalloonUtc).TotalSeconds >= 10)
        {
            _lastBalloonUtc = DateTime.UtcNow;
            _notifyIcon.ShowBalloonTip(5000, "THERMAL CUTOFF REACHED", snap.GuardMessage, WinForms.ToolTipIcon.Error);
        }
        else if (snap.Governor is { StateChanged: true } gov &&
                 gov.State is GovernorState.Warning or GovernorState.Clamp or GovernorState.SensorFault)
        {
            _lastBalloonUtc = DateTime.UtcNow;
            WinForms.ToolTipIcon icon = gov.State == GovernorState.Warning
                ? WinForms.ToolTipIcon.Warning
                : WinForms.ToolTipIcon.Error;
            _notifyIcon.ShowBalloonTip(4000, $"Governor [{gov.State}]", $"{gov.ActionSummary}: {gov.Reason}", icon);
        }
    }

    public void ShowMinimizedNotice()
    {
        if (_disposed) return;
        _notifyIcon.ShowBalloonTip(2000, "Heimdall", "Monitoring continues in the system tray.", WinForms.ToolTipIcon.Info);
    }

    public void ShowWarning(string title, string message)
    {
        if (_disposed) return;
        _notifyIcon.ShowBalloonTip(4000, title, message, WinForms.ToolTipIcon.Warning);
    }

    public void ShowError(string title, string message)
    {
        if (_disposed) return;
        _notifyIcon.ShowBalloonTip(5000, title, message, WinForms.ToolTipIcon.Error);
    }

    public void ShowInfo(string title, string message)
    {
        if (_disposed) return;
        _notifyIcon.ShowBalloonTip(3000, title, message, WinForms.ToolTipIcon.Info);
    }

    public void RecreateIcon()
    {
        if (_disposed) return;
        _notifyIcon.Visible = false;
        _notifyIcon.Visible = true;
    }

    private static Icon CreateTrayIcon()
    {
        try
        {
            var uri = new Uri("pack://application:,,,/Assets/heimdall.ico", UriKind.Absolute);
            var streamInfo = System.Windows.Application.GetResourceStream(uri);
            if (streamInfo?.Stream != null)
            {
                using Stream s = streamInfo.Stream;
                return new Icon(s, new Size(32, 32));
            }
        }
        catch { /* fall back to drawn monolith */ }

        using var bmp = new Bitmap(32, 32);
        using (Graphics g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);
            var pts = new[] { new PointF(16, 2), new PointF(28, 12), new PointF(16, 30), new PointF(4, 12) };
            using var bgBrush = new SolidBrush(Color.FromArgb(18, 20, 24));
            using var rimPen = new Pen(Color.FromArgb(148, 163, 184), 1.2f);
            g.FillPolygon(bgBrush, pts);
            g.DrawPolygon(rimPen, pts);
            g.DrawLine(rimPen, 16, 2, 16, 30);
            g.DrawLine(rimPen, 4, 12, 16, 17);
            g.DrawLine(rimPen, 28, 12, 16, 17);
        }
        return Icon.FromHandle(bmp.GetHicon());
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _notifyIcon.Visible = false;
        _notifyIcon.Dispose();
        _icon.Dispose();
    }
}
