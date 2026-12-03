using System.Windows;
using System.Windows.Media.Animation;
using OsuHelper.Core.Localization;
using OsuHelper.Core.Models;
using OsuHelper.Infrastructure.Interop;

namespace OsuHelper.App.Views;

public partial class OverlayWindow : Window
{
    private readonly Action _onToggleRequest;
    private readonly Action<string> _onLaunchBeatmap;

    public sealed class QuickMapVm
    {
        public string Title { get; init; } = string.Empty;
        public string Meta { get; init; } = string.Empty;
        public string OsuUrl { get; init; } = string.Empty;
    }

    public OverlayWindow(Action onToggleRequest, Action<string> onLaunchBeatmap)
    {
        InitializeComponent();
        _onToggleRequest = onToggleRequest;
        _onLaunchBeatmap = onLaunchBeatmap;
        SourceInitialized += (_, _) =>
        {
            NativeMethods.ApplyOverlayWindowStyles(this, clickThrough: true);
            NativeMethods.AttachNoActivateHook(this, () => true);
        };
    }

    public void UpdateHotkeyLabel(string hotkey)
    {
        PillHotkeyText.Text = hotkey;
        HeaderHotkeyText.Text = hotkey;
    }

    public void SetExpanded(bool expanded, string hotkey)
    {
        UpdateHotkeyLabel(hotkey);
        NativeMethods.ApplyOverlayWindowStyles(this, clickThrough: !expanded);

        if (expanded)
        {
            CollapsedPill.Visibility = Visibility.Collapsed;
            ExpandedPanel.Visibility = Visibility.Visible;

            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            ExpandedPanel.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(200)) { EasingFunction = ease });
            PanelScale.BeginAnimation(System.Windows.Media.ScaleTransform.ScaleXProperty, new DoubleAnimation(0.95, 1.0, TimeSpan.FromMilliseconds(230)) { EasingFunction = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.22 } });
            PanelScale.BeginAnimation(System.Windows.Media.ScaleTransform.ScaleYProperty, new DoubleAnimation(0.95, 1.0, TimeSpan.FromMilliseconds(230)) { EasingFunction = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.22 } });
            PanelSlide.BeginAnimation(System.Windows.Media.TranslateTransform.YProperty, new DoubleAnimation(-8, 0, TimeSpan.FromMilliseconds(220)) { EasingFunction = ease });
        }
        else
        {
            ExpandedPanel.Visibility = Visibility.Collapsed;
            CollapsedPill.Visibility = Visibility.Visible;
            CollapsedPill.BeginAnimation(OpacityProperty, new DoubleAnimation(0.5, 0.88, TimeSpan.FromMilliseconds(160)));
        }
    }

    public void UpdateData(
        SessionStats session,
        RecommendationBundle? bundle,
        ReplayAnalysis? latestReplay,
        string hotkey,
        string lang = "en")
    {
        UpdateHotkeyLabel(hotkey);
        CollapseButton.Content = L10n.T(lang, "Collapse", "Свернуть");
        SessMapsLabel.Text = L10n.T(lang, "Maps", "Карт");
        QuickMapsHeader.Text = L10n.T(lang, "SKILL PICKS (TOP-3)", "ПОДБОР ПОД СКИЛЛ (ТОП-3)");
        LastReplayHeader.Text = L10n.T(lang, "LAST REPLAY", "ПОСЛЕДНИЙ РЕПЛЕЙ");

        var mapsWord = L10n.T(lang, "maps", "карт");
        PillSessionSummary.Text = $" • {session.MapsPlayed} {mapsWord} • +{session.NetPpGain:F1}pp";

        SessMapsText.Text = session.MapsPlayed.ToString();
        SessPpText.Text = $"+{session.NetPpGain:F1}";
        SessAccText.Text = session.MapsPlayed > 0 ? $"{session.AverageAccuracy:F1}%" : "—";
        SessFcText.Text = $"{session.FullCombos}/{session.Chokes}";

        if (session.TiltWarningActive)
        {
            TiltBanner.Visibility = Visibility.Visible;
            TiltBannerText.Text = session.TiltMessage;
        }
        else
        {
            TiltBanner.Visibility = Visibility.Collapsed;
        }

        var quickMaps = (bundle?.ComfortFarm ?? [])
            .Take(3)
            .Select(m => new QuickMapVm
            {
                Title = $"{m.Beatmap.Artist} - {m.Beatmap.Title}",
                Meta = $"{m.EffectiveSr:F2}★ • {m.EffectiveBpm:F0} BPM • +{string.Join("", m.RecommendedMods)}",
                OsuUrl = m.OsuDirectUrl
            })
            .ToList();
        QuickMapsList.ItemsSource = quickMaps;

        if (latestReplay is not null)
        {
            ReplayTitleText.Text = latestReplay.BeatmapTitle;
            ReplayMetricsRight.Text = latestReplay.UnstableRate > 0
                ? $"UR {latestReplay.UnstableRate:F1} • {latestReplay.Accuracy:F2}%"
                : $"{latestReplay.Accuracy:F2}% • {latestReplay.CountMiss} miss";
            ReplayCoachText.Text = latestReplay.PracticalAdvice;
        }
        else
        {
            ReplayMetricsRight.Text = L10n.T(lang, "Waiting .osr", "Ожидание .osr");
            ReplayTitleText.Text = L10n.T(lang, "No replay loaded", "Нет загруженного реплея");
            ReplayCoachText.Text = L10n.T(lang,
                "Play a map or inspect an .osr file in the app.",
                "Сыграйте карту или откройте .osr в приложении.");
        }
    }

    private void CollapseButton_Click(object sender, RoutedEventArgs e) => _onToggleRequest();

    private void OpenMapButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button { Tag: string url } && !string.IsNullOrWhiteSpace(url))
        {
            _onLaunchBeatmap(url);
        }
    }
}
