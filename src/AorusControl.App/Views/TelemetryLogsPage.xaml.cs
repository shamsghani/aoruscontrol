using System.Windows;
using System.Windows.Input;
using AorusControl.App.ViewModels;
using AorusControl.Core.Models;

namespace AorusControl.App.Views;

public partial class TelemetryLogsPage : System.Windows.Controls.UserControl
{
    public event Action<HotkeyBindingSettings>? HotkeyChangeRequested;
    public event Action<bool>? HotkeyEnabledToggled;

    public TelemetryLogsPage()
    {
        InitializeComponent();
        PreviewKeyDown += OnPagePreviewKeyDown;
    }

    private void ChangeHotkeyBtn_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is not TelemetryLogsViewModel vm) return;
        vm.IsCapturingHotkey = !vm.IsCapturingHotkey;
        if (vm.IsCapturingHotkey)
            Focus();
    }

    private void ResetHotkeyBtn_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is TelemetryLogsViewModel vm)
            vm.IsCapturingHotkey = false;
        HotkeyChangeRequested?.Invoke(HotkeyBindingSettings.CreateDefault());
    }

    private void HotkeyEnabledCheck_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is not TelemetryLogsViewModel vm) return;
        vm.IsCapturingHotkey = false;
        HotkeyEnabledToggled?.Invoke(HotkeyEnabledCheck.IsChecked == true);
    }

    private void OnPagePreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (DataContext is not TelemetryLogsViewModel { IsCapturingHotkey: true } vm)
            return;

        Key key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key == Key.Escape && Keyboard.Modifiers == ModifierKeys.None)
        {
            vm.IsCapturingHotkey = false;
            e.Handled = true;
            return;
        }

        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin)
            return;

        int vk = KeyInterop.VirtualKeyFromKey(key);
        ModifierKeys mods = Keyboard.Modifiers;
        var candidate = new HotkeyBindingSettings
        {
            Enabled = true,
            Ctrl = mods.HasFlag(ModifierKeys.Control),
            Alt = mods.HasFlag(ModifierKeys.Alt),
            Shift = mods.HasFlag(ModifierKeys.Shift),
            Win = mods.HasFlag(ModifierKeys.Windows),
            VirtualKey = (uint)Math.Max(0, vk)
        };

        vm.IsCapturingHotkey = false;
        e.Handled = true;
        HotkeyChangeRequested?.Invoke(candidate);
    }
}
