using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using AorusControl.App.Services;
using AorusControl.App.ViewModels;
using AorusControl.Core.Models;

namespace AorusControl.App.Views;

/// <summary>
/// Stage 6e Increment 2: Page 01 (Overview &amp; Telemetry) Swiss Blueprint view.
/// Pure read-only renderer over OverviewViewModel and TelemetrySnapshot history.
/// </summary>
public partial class OverviewPage : System.Windows.Controls.UserControl
{
    private const double MinTempC = 30.0;
    private const double MaxTempC = 105.0;
    private const double MaxPowerW = 140.0;

    private IReadOnlyList<TelemetrySnapshot> _lastHistory = [];
    private int _lastCpuCutoffC = 92;
    private int _lastGpuCutoffC = 85;

    public OverviewPage()
    {
        InitializeComponent();
    }

    public void UpdateChart(IReadOnlyList<TelemetrySnapshot> history, int cpuCutoffC, int gpuCutoffC)
    {
        _lastHistory = history;
        _lastCpuCutoffC = cpuCutoffC;
        _lastGpuCutoffC = gpuCutoffC;
        RenderChart();
    }

    private void TrendCanvas_SizeChanged(object sender, SizeChangedEventArgs e) => RenderChart();

    private void SeriesToggle_Click(object sender, RoutedEventArgs e) => RenderChart();

    private void RenderChart()
    {
        TrendCanvas.Children.Clear();
        double w = TrendCanvas.ActualWidth;
        double h = TrendCanvas.ActualHeight;
        if (w < 80 || h < 60) return;

        var monoFont = new System.Windows.Media.FontFamily("Cascadia Mono, Consolas, Menlo, Courier New");
        var gridBrush = new SolidColorBrush(System.Windows.Media.Color.FromRgb(203, 213, 225));
        var axisBrush = new SolidColorBrush(System.Windows.Media.Color.FromRgb(71, 85, 105));
        var cutLineBrush = new SolidColorBrush(System.Windows.Media.Color.FromArgb(190, 220, 38, 38));
        var cutTextBrush = new SolidColorBrush(System.Windows.Media.Color.FromRgb(185, 28, 28));

        // Temperature grid lines + left °C axis
        foreach (int t in new[] { 40, 60, 80, 100 })
        {
            double y = MapTempY(t, h);
            TrendCanvas.Children.Add(new Line
            {
                X1 = 0,
                X2 = w,
                Y1 = y,
                Y2 = y,
                Stroke = gridBrush,
                StrokeThickness = 1
            });

            var lbl = new TextBlock
            {
                Text = $"{t}°C",
                FontFamily = monoFont,
                FontSize = 10,
                Foreground = axisBrush,
                Background = new SolidColorBrush(System.Windows.Media.Color.FromArgb(220, 250, 251, 253)),
                Padding = new Thickness(2, 0, 2, 0)
            };
            Canvas.SetLeft(lbl, 4);
            Canvas.SetTop(lbl, Math.Max(2, y - 14));
            System.Windows.Controls.Panel.SetZIndex(lbl, 5);
            TrendCanvas.Children.Add(lbl);
        }

        // Right-side power scale reference labels (0W / 70W / 140W)
        foreach (int pw in new[] { 0, 70, 140 })
        {
            double y = MapPowerY(pw, h);
            var pLbl = new TextBlock
            {
                Text = $"{pw}W",
                FontFamily = monoFont,
                FontSize = 10,
                Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(180, 83, 9))
            };
            Canvas.SetRight(pLbl, 6);
            Canvas.SetTop(pLbl, pw == 0 ? Math.Max(2, y - 15) : (pw == 140 ? 2 : Math.Max(2, y - 7)));
            TrendCanvas.Children.Add(pLbl);
        }

        // Vertical blueprint cadence ticks (every 20 samples)
        for (int s = 20; s < AppShellRuntime.MaxTrendSamples; s += 20)
        {
            double x = s * (w / (AppShellRuntime.MaxTrendSamples - 1));
            TrendCanvas.Children.Add(new Line
            {
                X1 = x,
                X2 = x,
                Y1 = 0,
                Y2 = h,
                Stroke = new SolidColorBrush(System.Windows.Media.Color.FromArgb(90, 203, 213, 225)),
                StrokeThickness = 1
            });
        }

        // ThermalGuard CPU & GPU cutoff dashed lines with label de-collision
        double gpuCutY = MapTempY(_lastGpuCutoffC, h);
        double cpuCutY = MapTempY(_lastCpuCutoffC, h);
        AddCutoffLine(w, gpuCutY, $"GPU Cut {_lastGpuCutoffC}°C", cutLineBrush, cutTextBrush, monoFont, offsetUp: 14, alignLeft: 44);

        double cpuOffsetUp = Math.Abs(cpuCutY - gpuCutY) < 16 ? 28 : 14;
        AddCutoffLine(w, cpuCutY, $"CPU Cut {_lastCpuCutoffC}°C", cutLineBrush, cutTextBrush, monoFont, offsetUp: cpuOffsetUp, alignLeft: 44);

        if (_lastHistory.Count < 2)
        {
            var waiting = new TextBlock
            {
                Text = "Collecting live telemetry samples...",
                FontFamily = monoFont,
                FontSize = 11,
                Foreground = axisBrush
            };
            waiting.Measure(new System.Windows.Size(double.PositiveInfinity, double.PositiveInfinity));
            Canvas.SetLeft(waiting, Math.Max(10, (w - waiting.DesiredSize.Width) / 2.0));
            Canvas.SetTop(waiting, Math.Max(10, (h - waiting.DesiredSize.Height) / 2.0));
            TrendCanvas.Children.Add(waiting);
            return;
        }

        OverviewViewModel? vm = DataContext as OverviewViewModel;
        bool showCpu = vm?.ShowCpuSeries ?? true;
        bool showGpu = vm?.ShowGpuSeries ?? true;
        bool showPwr = vm?.ShowPowerSeries ?? true;
        bool showFan = vm?.ShowFanSeries ?? true;

        var cpuLine = new Polyline { Stroke = new SolidColorBrush(System.Windows.Media.Color.FromRgb(220, 38, 38)), StrokeThickness = 2, StrokeLineJoin = PenLineJoin.Round };
        var gpuLine = new Polyline { Stroke = new SolidColorBrush(System.Windows.Media.Color.FromRgb(0, 71, 171)), StrokeThickness = 2, StrokeLineJoin = PenLineJoin.Round };
        var pwrLine = new Polyline { Stroke = new SolidColorBrush(System.Windows.Media.Color.FromRgb(217, 119, 6)), StrokeThickness = 1.6, Opacity = 0.9, StrokeLineJoin = PenLineJoin.Round };
        var fanLine = new Polyline { Stroke = new SolidColorBrush(System.Windows.Media.Color.FromRgb(4, 120, 87)), StrokeThickness = 1.5, Opacity = 0.85, StrokeLineJoin = PenLineJoin.Round };

        int count = _lastHistory.Count;
        double stepX = w / (AppShellRuntime.MaxTrendSamples - 1);
        for (int i = 0; i < count; i++)
        {
            double x = i * stepX;
            TelemetrySnapshot snap = _lastHistory[i];

            if (showCpu)
            {
                double? cpuTemp = snap.Ec.CpuTempC ?? snap.Hwinfo.CpuPackageTempC;
                if (cpuTemp.HasValue)
                    cpuLine.Points.Add(new System.Windows.Point(x, MapTempY(cpuTemp.Value, h)));
            }

            if (showGpu)
            {
                int? gt = (snap.Ec.GpuTempC, snap.Gpu.TempC) switch
                {
                    (int a, int b) => Math.Max(a, b),
                    (int a, null) => a,
                    (null, int b) => b,
                    _ => null
                };
                if (gt.HasValue)
                    gpuLine.Points.Add(new System.Windows.Point(x, MapTempY(gt.Value, h)));
            }

            if (showPwr && snap.Gpu.PowerWatts.HasValue)
            {
                pwrLine.Points.Add(new System.Windows.Point(x, MapPowerY(snap.Gpu.PowerWatts.Value, h)));
            }

            if (showFan)
            {
                double? fanPct = (snap.Ec.CpuFanDutyPct, snap.Ec.GpuFanDutyPct) switch
                {
                    (double a, double b) => Math.Max(a, b),
                    (double a, null) => a,
                    (null, double b) => b,
                    _ => null
                };
                if (fanPct.HasValue)
                {
                    double clamped = Math.Clamp(fanPct.Value, 0.0, 100.0) / 100.0;
                    double fy = (h - 4.0) - clamped * (h - 8.0);
                    fanLine.Points.Add(new System.Windows.Point(x, fy));
                }
            }
        }

        if (showFan && fanLine.Points.Count >= 2) TrendCanvas.Children.Add(fanLine);
        if (showPwr && pwrLine.Points.Count >= 2) TrendCanvas.Children.Add(pwrLine);
        if (showGpu && gpuLine.Points.Count >= 2) TrendCanvas.Children.Add(gpuLine);
        if (showCpu && cpuLine.Points.Count >= 2) TrendCanvas.Children.Add(cpuLine);
    }

    private void AddCutoffLine(double w, double y, string label, System.Windows.Media.Brush stroke, System.Windows.Media.Brush fg, System.Windows.Media.FontFamily font, double offsetUp, double alignLeft)
    {
        TrendCanvas.Children.Add(new Line
        {
            X1 = 0,
            X2 = w,
            Y1 = y,
            Y2 = y,
            Stroke = stroke,
            StrokeThickness = 1.2,
            StrokeDashArray = new DoubleCollection([5, 4])
        });

        var lbl = new TextBlock
        {
            Text = label,
            FontFamily = font,
            FontSize = 10,
            FontWeight = FontWeights.Bold,
            Foreground = fg,
            Background = new SolidColorBrush(System.Windows.Media.Color.FromArgb(220, 250, 251, 253)),
            Padding = new Thickness(3, 0, 3, 0)
        };
        Canvas.SetLeft(lbl, alignLeft);
        Canvas.SetTop(lbl, Math.Max(2, y - offsetUp));
        TrendCanvas.Children.Add(lbl);
    }

    private static double MapTempY(double tempC, double height) =>
        height - (Math.Clamp(tempC, MinTempC, MaxTempC) - MinTempC) / (MaxTempC - MinTempC) * height;

    private static double MapPowerY(double watts, double height) =>
        height - (Math.Clamp(watts, 0.0, MaxPowerW) / MaxPowerW) * height;
}
