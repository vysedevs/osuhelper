using OsuHelper.Core.Models;

namespace OsuHelper.Core.Interfaces;

public sealed record HostPlatformInfo(
    string Platform,
    bool SupportsSystemTray,
    bool SupportsFramelessWindowControls,
    string DefaultOsuPathPlaceholder);

public interface IHostPlatform
{
    HostPlatformInfo Info { get; }
    bool IsOsuExclusiveFullscreen();
    (int Width, int Height) GetPrimaryScreenResolution();
    void OpenExternalUrl(string url);
    string? BrowseOsuDirectory(string title);
    string? BrowseReplayFile(string title, string? initialDirectory);
}

public interface IOverlayController
{
    bool IsExpanded { get; }
    event Action<bool>? OverlayExpansionChanged;
    event Action? DisplayStateMayHaveChanged;
    void ToggleOverlay();
    void UpdateHotkey(string hotkey);
    void ShowToast(CoachToastData toast);
}

public interface IHostWindowController
{
    void RunOnUiThread(Action action);
    void PostJsonMessage(string json);
    void MinimizeWindow();
    void ToggleMaximizeWindow();
    void HideToTrayOrMinimize();
    void ExitApplication();
    void CloseWindow();
    void BeginDragWindow();
    void UpdateTrayLanguage(string language);
}
