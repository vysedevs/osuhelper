using System.Windows;
using System.Windows.Threading;
using OsuHelper.App.Views;
using OsuHelper.Core.Interfaces;
using OsuHelper.Core.Models;
using OsuHelper.Infrastructure.Interop;
using OsuHelper.Infrastructure.Services;
using Application = System.Windows.Application;

namespace OsuHelper.App.Services;

public sealed class OverlayService : IOverlayController, IDisposable
{
    private readonly AppStateCoordinator _coordinator;
    private readonly GlobalHotkeyService _hotkeyService;
    private readonly ForegroundZOrderWatcher _zOrderWatcher;
    private readonly ISettingsStore _settingsStore;

    private OverlayWindow? _overlayWindow;
    private ToastWindow? _activeToast;
    private DispatcherTimer? _zOrderGuardTimer;
    private bool _isExpanded;
    private bool _lastFullscreenState;

    public event Action<bool>? OverlayExpansionChanged;
    public event Action? DisplayStateMayHaveChanged;
    public bool IsExpanded => _isExpanded;

    public OverlayService(
        AppStateCoordinator coordinator,
        GlobalHotkeyService hotkeyService,
        ForegroundZOrderWatcher zOrderWatcher,
        ISettingsStore settingsStore)
    {
        _coordinator = coordinator;
        _hotkeyService = hotkeyService;
        _zOrderWatcher = zOrderWatcher;
        _settingsStore = settingsStore;

        _hotkeyService.HotkeyPressed += OnHotkeyPressed;
        _zOrderWatcher.ForegroundOsuChanged += OnForegroundOsuChanged;
        _coordinator.ToastTriggered += OnToastTriggered;
        _coordinator.StateChanged += OnStateChanged;
    }

    public void Start()
    {
        var settings = _settingsStore.LoadSettings();
        _hotkeyService.Start(settings.OverlayHotkey);
        _zOrderWatcher.Start();

        Application.Current.Dispatcher.Invoke(() =>
        {
            EnsureOverlayCreated();
            PositionOverlay(_overlayWindow!);
            _overlayWindow!.SetExpanded(false, settings.OverlayHotkey);
            _overlayWindow.Show();
            NativeMethods.ForceTopMost(_overlayWindow, showWindow: false);
            PushDataToOverlay();

            _zOrderGuardTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(750) };
            _zOrderGuardTimer.Tick += OnZOrderGuardTick;
            _zOrderGuardTimer.Start();
        });
    }

    public void UpdateHotkey(string hotkey)
    {
        _hotkeyService.UpdateHotkey(hotkey);
        Application.Current.Dispatcher.Invoke(() =>
        {
            _overlayWindow?.UpdateHotkeyLabel(_hotkeyService.CurrentHotkeyDisplay);
        });
    }

    public void ToggleOverlay()
    {
        Application.Current.Dispatcher.Invoke(() =>
        {
            EnsureOverlayCreated();
            _isExpanded = !_isExpanded;
            PositionOverlay(_overlayWindow!);
            _overlayWindow!.SetExpanded(_isExpanded, _hotkeyService.CurrentHotkeyDisplay);
            NativeMethods.ForceTopMost(_overlayWindow);
            if (_isExpanded)
                PushDataToOverlay();

            OverlayExpansionChanged?.Invoke(_isExpanded);
        });
    }

    public void ShowToast(CoachToastData toast)
    {
        Application.Current.Dispatcher.Invoke(() =>
        {
            try
            {
                _activeToast?.Close();
            }
            catch
            {
                // Ignore closing disposed toast.
            }

            _activeToast = new ToastWindow(toast);
            PositionBottomRight(_activeToast);
            _activeToast.Show();
            NativeMethods.ForceTopMost(_activeToast);
        });
    }

    private void OnForegroundOsuChanged(bool isOsu)
    {
        Application.Current.Dispatcher.BeginInvoke(() =>
        {
            AssertTopMostZOrder();
            if (isOsu)
                DisplayStateMayHaveChanged?.Invoke();
        });
    }

    private void OnZOrderGuardTick(object? sender, EventArgs e)
    {
        AssertTopMostZOrder();
    }

    private void AssertTopMostZOrder()
    {
        bool foundOsu = NativeMethods.TryGetOsuWindowInfo(out var osuBounds, out bool isOsuFg, out bool isD3dFs);
        if (isD3dFs != _lastFullscreenState)
        {
            _lastFullscreenState = isD3dFs;
            DisplayStateMayHaveChanged?.Invoke();
        }

        if (_overlayWindow is not null && _overlayWindow.IsVisible)
        {
            if (foundOsu)
                AlignOverlayToBounds(_overlayWindow, osuBounds);

            if (isOsuFg || _isExpanded)
                NativeMethods.ForceTopMost(_overlayWindow, showWindow: false);
        }

        if (_activeToast is not null && _activeToast.IsVisible)
        {
            NativeMethods.ForceTopMost(_activeToast, showWindow: false);
        }
    }

    private void OnHotkeyPressed() => ToggleOverlay();
    private void OnToastTriggered(CoachToastData toast) => ShowToast(toast);
    private void OnStateChanged() => Application.Current.Dispatcher.BeginInvoke(PushDataToOverlay);

    private void EnsureOverlayCreated()
    {
        if (_overlayWindow is not null) return;
        _overlayWindow = new OverlayWindow(
            onToggleRequest: ToggleOverlay,
            onLaunchBeatmap: url => _coordinator.LaunchUrlExternal(url));
    }

    private void PushDataToOverlay()
    {
        if (_overlayWindow is null) return;
        _overlayWindow.UpdateData(
            _coordinator.CurrentSession,
            _coordinator.CurrentRecommendations,
            _coordinator.LatestReplay,
            _hotkeyService.CurrentHotkeyDisplay,
            _settingsStore.LoadSettings().Language);
    }

    private static void PositionOverlay(Window window)
    {
        if (NativeMethods.TryGetOsuWindowInfo(out var osuBounds, out _, out _))
        {
            AlignOverlayToBounds(window, osuBounds);
        }
        else
        {
            var area = SystemParameters.WorkArea;
            window.Left = area.Right - window.Width - 16;
            window.Top = area.Top + 16;
        }
    }

    private static void AlignOverlayToBounds(Window window, Rect osuBounds)
    {
        double targetLeft = osuBounds.Right - window.Width - 16;
        double targetTop = osuBounds.Top + 16;
        if (Math.Abs(window.Left - targetLeft) > 2) window.Left = targetLeft;
        if (Math.Abs(window.Top - targetTop) > 2) window.Top = targetTop;
    }

    private static void PositionBottomRight(Window toast)
    {
        if (NativeMethods.TryGetOsuWindowInfo(out var osuBounds, out _, out _))
        {
            toast.Left = osuBounds.Right - toast.Width - 18;
            toast.Top = osuBounds.Bottom - toast.Height - 20;
        }
        else
        {
            var area = SystemParameters.WorkArea;
            toast.Left = area.Right - toast.Width - 18;
            toast.Top = area.Bottom - toast.Height - 16;
        }
    }

    public void Dispose()
    {
        _hotkeyService.HotkeyPressed -= OnHotkeyPressed;
        _zOrderWatcher.ForegroundOsuChanged -= OnForegroundOsuChanged;
        _coordinator.ToastTriggered -= OnToastTriggered;
        _coordinator.StateChanged -= OnStateChanged;
        _hotkeyService.Dispose();
        _zOrderWatcher.Dispose();
        Application.Current.Dispatcher.Invoke(() =>
        {
            _zOrderGuardTimer?.Stop();
            _activeToast?.Close();
            _overlayWindow?.Close();
        });
    }
}
