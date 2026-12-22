using System.ComponentModel;
using AorusControl.Core.Models;

namespace AorusControl.Core.Services;

public sealed record HotkeyValidationResult(bool IsValid, string? ErrorMessage);

public sealed record HotkeyApplyResult(
    bool Success,
    bool Registered,
    int Win32Error,
    HotkeyBindingSettings ActiveBinding,
    string StatusMessage);

/// <summary>
/// Validates user-configured global hotkey bindings to prevent stealing normal keys,
/// Shift-only capital letters, debugger-reserved F12, or reserved OS chords.
/// </summary>
public static class HotkeyValidator
{
    public const uint VkTab = 0x09;
    public const uint VkEscape = 0x1B;
    public const uint VkPause = 0x13;
    public const uint VkInsert = 0x2D;
    public const uint VkDelete = 0x2E;
    public const uint VkPageUp = 0x21;
    public const uint VkPageDown = 0x22;
    public const uint VkEnd = 0x23;
    public const uint VkHome = 0x24;
    public const uint VkScrollLock = 0x91;
    public const uint VkF1 = 0x70;
    public const uint VkF4 = 0x73;
    public const uint VkF11 = 0x7A;
    public const uint VkF12 = 0x7B;

    public static HotkeyValidationResult Validate(HotkeyBindingSettings? binding)
    {
        if (binding == null)
            return new HotkeyValidationResult(false, "Hotkey binding cannot be null.");

        if (!binding.Enabled)
            return new HotkeyValidationResult(true, null);

        uint vk = binding.VirtualKey;
        if (IsModifierKey(vk))
            return new HotkeyValidationResult(false, "Choose a non-modifier key (e.g., M, F9, Insert) alongside Ctrl/Alt/Shift.");

        if (vk == VkF12)
            return new HotkeyValidationResult(false, "F12 is reserved by Windows for debugging — choose another key.");

        if (!IsAllowedVirtualKey(vk))
            return new HotkeyValidationResult(false, $"Key '{FormatKeyName(vk)}' is not supported for global hotkeys.");

        int modCount = (binding.Ctrl ? 1 : 0) + (binding.Alt ? 1 : 0) + (binding.Shift ? 1 : 0) + (binding.Win ? 1 : 0);
        if (modCount == 0)
            return new HotkeyValidationResult(false, "Global hotkey requires at least one modifier (Ctrl, Alt, Shift, or Win).");

        bool isAlphanumeric = (vk >= 'A' && vk <= 'Z') || (vk >= '0' && vk <= '9');
        if (isAlphanumeric && !binding.Ctrl && !binding.Alt && !binding.Win)
            return new HotkeyValidationResult(false, "Shift-only letter/number hotkeys hijack typing — include Ctrl, Alt, or Win.");

        if (IsReservedOsChord(binding))
            return new HotkeyValidationResult(false, $"{binding.ChordLabel} is reserved by Windows — choose a different shortcut.");

        return new HotkeyValidationResult(true, null);
    }

    public static bool IsModifierKey(uint vk) =>
        vk is 0x10 or 0x11 or 0x12 or 0x5B or 0x5C or 0xA0 or 0xA1 or 0xA2 or 0xA3 or 0xA4 or 0xA5;

    public static bool IsAllowedVirtualKey(uint vk) =>
        (vk >= 'A' && vk <= 'Z') ||
        (vk >= '0' && vk <= '9') ||
        (vk >= VkF1 && vk <= VkF11) ||
        (vk >= 0x60 && vk <= 0x69) || // Numpad 0-9
        vk is VkInsert or VkHome or VkEnd or VkPageUp or VkPageDown or VkPause or VkScrollLock;

    public static bool IsReservedOsChord(HotkeyBindingSettings b)
    {
        if (b.Ctrl && b.Alt && !b.Shift && !b.Win && b.VirtualKey == VkDelete) return true;
        if (!b.Ctrl && b.Alt && !b.Shift && !b.Win && b.VirtualKey == VkTab) return true;
        if (!b.Ctrl && b.Alt && !b.Shift && !b.Win && b.VirtualKey == VkF4) return true;
        if (!b.Ctrl && !b.Alt && !b.Shift && b.Win && b.VirtualKey == 'L') return true;
        if (b.Ctrl && !b.Alt && b.Shift && !b.Win && b.VirtualKey == VkEscape) return true;
        if (b.Ctrl && !b.Alt && !b.Shift && !b.Win && b.VirtualKey == VkEscape) return true;
        return false;
    }

    public static string FormatKeyName(uint vk)
    {
        if (vk >= 'A' && vk <= 'Z') return ((char)vk).ToString();
        if (vk >= '0' && vk <= '9') return ((char)vk).ToString();
        if (vk >= VkF1 && vk <= VkF12) return $"F{vk - VkF1 + 1}";
        if (vk >= 0x60 && vk <= 0x69) return $"Num{vk - 0x60}";
        return vk switch
        {
            VkInsert => "Insert",
            VkDelete => "Delete",
            VkHome => "Home",
            VkEnd => "End",
            VkPageUp => "PageUp",
            VkPageDown => "PageDown",
            VkPause => "Pause",
            VkScrollLock => "ScrollLock",
            VkTab => "Tab",
            VkEscape => "Esc",
            _ => $"0x{vk:X2}"
        };
    }
}

/// <summary>
/// Translates RegisterHotKey Win32 error codes into actionable user-facing explanations.
/// </summary>
public static class Win32HotkeyErrorDecoder
{
    public const int ErrorHotKeyAlreadyRegistered = 1409;
    public const int ErrorInvalidParameter = 87;
    public const int ErrorAccessDenied = 5;
    public const int ErrorInvalidWindowHandle = 1400;
    public const int ErrorWrongThread = 1408;

    public static string FormatFailure(string chordLabel, int win32Error) => win32Error switch
    {
        0 => $"{chordLabel}: ACTIVE (global hotkey ready for fullscreen games)",
        ErrorHotKeyAlreadyRegistered =>
            $"{chordLabel} is already registered by another application (Win32 1409 — e.g., overlay, browser, or launcher). Choose another shortcut or use the on-page Mark Event button.",
        ErrorInvalidParameter =>
            $"{chordLabel} rejected by Windows as an invalid modifier/key combination (Win32 87).",
        ErrorAccessDenied =>
            $"{chordLabel} blocked by Windows access/UIPI policy (Win32 5).",
        ErrorInvalidWindowHandle or ErrorWrongThread =>
            $"{chordLabel} failed because the window handle was invalid during registration (Win32 {win32Error}).",
        _ => $"{chordLabel} failed to register (Win32 error {win32Error}: {new Win32Exception(win32Error).Message}). Use the on-page Mark Event button."
    };
}

/// <summary>
/// Manages global hotkey registration using ping-pong IDs (0xA002 / 0xA003) so registering
/// a new chord NEVER leaves a gap or drops the previous working hotkey on failure.
/// </summary>
public sealed class HotkeyRegistrationManager
{
    public const int PrimaryId = 0xA002;
    public const int SecondaryId = 0xA003;

    private readonly Func<int, uint, uint, (bool Ok, int Win32Error)> _registerFn;
    private readonly Action<int> _unregisterFn;

    public int ActiveHotkeyId { get; private set; } = PrimaryId;
    public bool IsRegistered { get; private set; }
    public int LastWin32Error { get; private set; }
    public HotkeyBindingSettings ActiveBinding { get; private set; } = HotkeyBindingSettings.CreateDefault();
    public string StatusMessage { get; private set; } = "Global hotkey not initialized.";

    public HotkeyRegistrationManager(
        Func<int, uint, uint, (bool Ok, int Win32Error)> registerFn,
        Action<int> unregisterFn)
    {
        _registerFn = registerFn ?? throw new ArgumentNullException(nameof(registerFn));
        _unregisterFn = unregisterFn ?? throw new ArgumentNullException(nameof(unregisterFn));
    }

    public HotkeyApplyResult Apply(HotkeyBindingSettings candidate)
    {
        HotkeyValidationResult val = HotkeyValidator.Validate(candidate);
        if (!val.IsValid)
        {
            StatusMessage = val.ErrorMessage ?? "Invalid hotkey.";
            return new HotkeyApplyResult(false, IsRegistered, LastWin32Error, ActiveBinding, StatusMessage);
        }

        if (!candidate.Enabled)
        {
            if (IsRegistered)
            {
                _unregisterFn(ActiveHotkeyId);
                IsRegistered = false;
            }
            LastWin32Error = 0;
            ActiveBinding = candidate;
            StatusMessage = "Global hotkey disabled (use the on-page Mark Event button).";
            return new HotkeyApplyResult(true, false, 0, ActiveBinding, StatusMessage);
        }

        if (IsRegistered && ActiveBinding == candidate)
        {
            StatusMessage = Win32HotkeyErrorDecoder.FormatFailure(ActiveBinding.ChordLabel, 0);
            return new HotkeyApplyResult(true, true, 0, ActiveBinding, StatusMessage);
        }

        int nextId = ActiveHotkeyId == PrimaryId ? SecondaryId : PrimaryId;
        var (ok, err) = _registerFn(nextId, candidate.Win32Modifiers, candidate.VirtualKey);
        if (!ok)
        {
            LastWin32Error = err;
            string failureMsg = Win32HotkeyErrorDecoder.FormatFailure(candidate.ChordLabel, err);
            StatusMessage = IsRegistered
                ? $"{failureMsg} Keeping previous shortcut {ActiveBinding.ChordLabel}."
                : failureMsg;
            return new HotkeyApplyResult(false, IsRegistered, err, ActiveBinding, StatusMessage);
        }

        if (IsRegistered)
            _unregisterFn(ActiveHotkeyId);

        ActiveHotkeyId = nextId;
        ActiveBinding = candidate;
        IsRegistered = true;
        LastWin32Error = 0;
        StatusMessage = Win32HotkeyErrorDecoder.FormatFailure(ActiveBinding.ChordLabel, 0);
        return new HotkeyApplyResult(true, true, 0, ActiveBinding, StatusMessage);
    }

    public void Unregister()
    {
        if (!IsRegistered) return;
        _unregisterFn(ActiveHotkeyId);
        IsRegistered = false;
    }
}
