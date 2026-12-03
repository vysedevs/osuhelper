using System.Windows;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using OsuHelper.Core.Models;
using OsuHelper.Infrastructure.Interop;

namespace OsuHelper.App.Views;

public partial class ToastWindow : Window
{
    private readonly DispatcherTimer _dismissTimer;

    public ToastWindow(CoachToastData data)
    {
        InitializeComponent();

        GradeText.Text = string.IsNullOrWhiteSpace(data.Grade) ? "S" : data.Grade;
        TitleText.Text = data.Title;
        SubtitleText.Text = data.Subtitle;
        PpText.Text = data.PpText;
        AccText.Text = data.AccuracyText;
        UrText.Text = data.UnstableRateText;
        DeltaText.Text = data.SkillDeltaText;
        CoachTipText.Text = data.CoachTip;

        SourceInitialized += (_, _) =>
        {
            NativeMethods.ApplyOverlayWindowStyles(this, clickThrough: true);
            NativeMethods.AttachNoActivateHook(this, () => true);
        };
        Loaded += (_, _) => PlayEnterAnimation();

        _dismissTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(6) };
        _dismissTimer.Tick += (_, _) =>
        {
            _dismissTimer.Stop();
            PlayExitAndClose();
        };
        _dismissTimer.Start();
    }

    private void PlayEnterAnimation()
    {
        var easeOut = new CubicEase { EasingMode = EasingMode.EaseOut };
        ToastCard.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(240)) { EasingFunction = easeOut });
        ToastSlide.BeginAnimation(System.Windows.Media.TranslateTransform.XProperty,
            new DoubleAnimation(330, 0, TimeSpan.FromMilliseconds(320))
            {
                EasingFunction = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.18 }
            });

        ProgressBarRect.BeginAnimation(WidthProperty,
            new DoubleAnimation(296, 0, TimeSpan.FromSeconds(6)));
    }

    private void PlayExitAndClose()
    {
        var easeIn = new CubicEase { EasingMode = EasingMode.EaseIn };
        var fade = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(220)) { EasingFunction = easeIn };
        var slide = new DoubleAnimation(0, 330, TimeSpan.FromMilliseconds(220)) { EasingFunction = easeIn };
        fade.Completed += (_, _) => Close();
        ToastCard.BeginAnimation(OpacityProperty, fade);
        ToastSlide.BeginAnimation(System.Windows.Media.TranslateTransform.XProperty, slide);
    }
}
