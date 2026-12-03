using System.Diagnostics;
using System.IO;
using System.Windows;
using OsuHelper.Core.Interfaces;
using OsuHelper.Infrastructure.Interop;
using Application = System.Windows.Application;

namespace OsuHelper.App.Services;

public sealed class WindowsHostPlatform : IHostPlatform
{
    public HostPlatformInfo Info { get; } = new(
        Platform: "windows",
        SupportsSystemTray: true,
        SupportsFramelessWindowControls: true,
        DefaultOsuPathPlaceholder: @"C:\Users\...\AppData\Local\osu!");

    public bool IsOsuExclusiveFullscreen()
    {
        NativeMethods.TryGetOsuWindowInfo(out _, out _, out bool isD3dExclusive);
        return isD3dExclusive;
    }

    public (int Width, int Height) GetPrimaryScreenResolution()
    {
        var bounds = System.Windows.Forms.Screen.PrimaryScreen?.Bounds
                     ?? new System.Drawing.Rectangle(0, 0, 1920, 1080);
        return (bounds.Width, bounds.Height);
    }

    public void OpenExternalUrl(string url)
    {
        if (string.IsNullOrWhiteSpace(url)) return;
        Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
    }

    public string? BrowseOsuDirectory(string title)
    {
        string? selected = null;
        Application.Current.Dispatcher.Invoke(() =>
        {
            using var dialog = new System.Windows.Forms.FolderBrowserDialog
            {
                Description = title,
                UseDescriptionForTitle = true,
                ShowNewFolderButton = false
            };

            if (dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK)
                selected = dialog.SelectedPath;
        });
        return selected;
    }

    public string? BrowseReplayFile(string title, string? initialDirectory)
    {
        string? chosenFile = null;
        Application.Current.Dispatcher.Invoke(() =>
        {
            var dlg = new Microsoft.Win32.OpenFileDialog
            {
                Title = title,
                Filter = "osu! Replay (*.osr)|*.osr|All Files (*.*)|*.*"
            };

            if (!string.IsNullOrWhiteSpace(initialDirectory) && Directory.Exists(initialDirectory))
                dlg.InitialDirectory = initialDirectory;

            if (dlg.ShowDialog() == true)
                chosenFile = dlg.FileName;
        });
        return chosenFile;
    }
}
