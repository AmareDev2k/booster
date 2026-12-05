using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Microsoft.Win32;

namespace Amare
{
    internal enum SessionState
    {
        Standby,
        Searching,
        Active,
        Attention
    }

    [Obfuscation(Feature = "renaming", Exclude = true, ApplyToMembers = true)]
    public partial class MainWindow : Window
    {
        private static readonly Color StandbyDotColor = Color.FromRgb(108, 120, 139);
        private static readonly Color SearchingDotColor = Color.FromRgb(148, 163, 184);
        private static readonly Color ActiveDotColor = Color.FromRgb(125, 211, 252);
        private static readonly Color AttentionDotColor = Color.FromRgb(251, 191, 36);

        private readonly PlayerSession session = new PlayerSession();
        private readonly DispatcherTimer timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        private SessionState currentState = SessionState.Standby;
        private string lastHeadline = string.Empty;
        private bool running;
        private bool restorePending;
        private bool cleaning;
        private bool hasShown;

        public MainWindow()
        {
            InitializeComponent();
            DesktopAppearance.ConfigureWindowFrame(this);

            AnimationsCheck.IsChecked = DesktopAppearance.WindowsAnimationsEnabled();
            AnimationsCheck.Checked += OnMotionToggleChanged;
            AnimationsCheck.Unchecked += OnMotionToggleChanged;

            timer.Tick += delegate { Poll(); };
            StateChanged += OnWindowStateChanged;
            Loaded += OnWindowLoaded;
            ContentRendered += delegate
            {
                hasShown = true;
                BoostButton.Focus();
            };
            Closing += OnWindowClosing;
            Closed += delegate
            {
                timer.Stop();
                session.Stop();
            };

            UpdateMotionState();
            UpdateView();
        }

        internal bool MotionEnabled
        {
            get { return AnimationsCheck.IsChecked == true && WindowState != WindowState.Minimized; }
        }

        private async void OnWindowLoaded(object sender, RoutedEventArgs e)
        {
            string status = await Task.Run(() => HardwareVirtualization.ReadStatus());
            if (IsLoaded)
            {
                VirtualizationText.Text = status;
            }
        }

        private void OnMotionToggleChanged(object sender, RoutedEventArgs e)
        {
            UpdateMotionState();
        }

        private void OnWindowStateChanged(object sender, EventArgs e)
        {
            UpdateMotionState();
        }

        private void UpdateMotionState()
        {
            bool motion = MotionEnabled;
            DesktopAppearance.SetMotionEnabled(this, motion);
            UpdateSearchingPulse(currentState, motion);
            if (!motion)
            {
                FocalContentPanel.BeginAnimation(OpacityProperty, null);
                FocalContentPanel.Opacity = 1.0;
                FocalSlide.BeginAnimation(TranslateTransform.YProperty, null);
                FocalSlide.Y = 0;
                ActiveGlassGlow.BeginAnimation(OpacityProperty, null);
                ActiveGlassGlow.Opacity = currentState == SessionState.Active ? 1.0 : 0.0;
            }
        }

        private void OnMinimizeClick(object sender, RoutedEventArgs e)
        {
            WindowState = WindowState.Minimized;
        }

        private void OnCloseClick(object sender, RoutedEventArgs e)
        {
            Close();
        }

        private void OnFpsSetupClick(object sender, RoutedEventArgs e)
        {
            DialogWindow.ShowMessage(
                this,
                "Emulator FPS setup",
                "In your emulator, open Settings > Performance. On older builds, look under Engine.\n\n" +
                "Enable high frame rate if available, choose a frame-rate target, then save and restart the emulator if prompted.\n\n" +
                "Turn on Display FPS during gameplay. Compare the same scene with the booster stopped and started. " +
                "The achievable frame rate depends on your PC and the game.",
                false,
                false);
        }

        private void OnChoosePlayerClick(object sender, RoutedEventArgs e)
        {
            if (session.SelectedPath != null)
            {
                session.SelectedPath = null;
            }
            else
            {
                var dialog = new OpenFileDialog
                {
                    Title = "Select the BlueStacks or MSI emulator player executable",
                    Filter = "Windows player executable (*.exe)|*.exe",
                    RestoreDirectory = true
                };
                if (dialog.ShowDialog(this) != true) return;
                try
                {
                    var info = FileVersionInfo.GetVersionInfo(dialog.FileName);
                    string product = (info.CompanyName + " " + info.ProductName + " " + info.FileDescription).Replace(" ", string.Empty);
                    if (product.IndexOf("bluestacks", StringComparison.OrdinalIgnoreCase) < 0 &&
                        product.IndexOf("msiappplayer", StringComparison.OrdinalIgnoreCase) < 0)
                    {
                        DialogWindow.ShowMessage(
                            this,
                            "Player not recognized",
                            "Select the emulator's player EXE from its BlueStacks or MSI App Player installation folder.",
                            false,
                            true);
                        return;
                    }
                    session.SelectedPath = Path.GetFullPath(dialog.FileName);
                }
                catch (Exception ex)
                {
                    DialogWindow.ShowMessage(this, "Could not read player details", ex.Message, false, true);
                }
            }
            UpdateView();
        }

        private void OnBoostClick(object sender, RoutedEventArgs e)
        {
            if (running || restorePending)
            {
                running = false;
                timer.Stop();
                restorePending = !session.Stop();
                UpdateView();
                return;
            }
            running = true;
            timer.Start();
            Poll();
        }

        private void Poll()
        {
            try
            {
                session.Poll();
                UpdateView();
            }
            catch (Win32Exception)
            {
                ApplyVisualState(
                    SessionState.Attention,
                    "Player scan unavailable",
                    "Windows could not list players. Retrying in 3 seconds.");
            }
        }

        private static string StatusCount(int enabled, int total, string all, string none)
        {
            if (enabled == 0) return none;
            return enabled == total ? all : enabled + " of " + total + " players";
        }

        private void UpdateView()
        {
            int count = session.Count;
            TargetText.Text = session.SelectedPath == null
                ? "BlueStacks / MSI App Player"
                : Path.GetFileName(session.SelectedPath);
            TargetText.ToolTip = session.SelectedPath ?? "Auto-detect running player instances in this Windows session.";
            ChoosePlayerButton.Content = session.SelectedPath == null ? "Choose player…" : "Use auto-detect";
            ChoosePlayerButton.IsEnabled = !running && !restorePending;

            BoostButton.Content = restorePending ? "Retry restore" : running ? "Stop boost" : "Start boost";
            BoostButton.Style = (Style)FindResource((running || restorePending) ? "ActiveCtaStyle" : "PrimaryCtaStyle");

            string waitLabel = running ? "Waiting for player" : "Standby";
            PriorityText.Text = waitLabel;
            PowerText.Text = waitLabel;

            if (restorePending)
            {
                PriorityText.Text = "Restore pending";
                PowerText.Text = "Restore pending";
                ApplyVisualState(
                    SessionState.Attention,
                    "Restore needs attention",
                    "Retry, or exit the emulator to clear its process settings.");
            }
            else if (!running)
            {
                ApplyVisualState(
                    SessionState.Standby,
                    "Ready to boost",
                    "Start a session to prioritize your emulator in Windows.");
            }
            else if (count == 0)
            {
                ApplyVisualState(
                    session.Blocked > 0 ? SessionState.Attention : SessionState.Searching,
                    session.Blocked > 0 ? "Player access limited" : "Waiting for player",
                    session.Blocked > 0
                        ? "Windows denied access to a player. Retrying automatically."
                        : "Open your emulator. Amare will detect it automatically.");
            }
            else
            {
                bool active = session.Prioritized + session.HighQos > 0;
                ApplyVisualState(
                    active ? SessionState.Active : SessionState.Attention,
                    active ? "Boost active" : "Boost unavailable",
                    count + (count == 1 ? " player connected." : " players connected.") +
                    (session.Blocked > 0 ? " Windows denied access to another player." : " Stop the session to restore settings."));
                PriorityText.Text = StatusCount(session.Prioritized, count, "Above normal or higher", "Player default");
                PowerText.Text = session.ReadablePower == 0
                    ? "Unavailable on this PC"
                    : StatusCount(session.HighQos, count, "High performance", "Player default");
            }
        }

        private void ApplyVisualState(SessionState nextState, string headline, string detail)
        {
            bool changed = nextState != currentState || !string.Equals(headline, lastHeadline, StringComparison.Ordinal);
            currentState = nextState;
            lastHeadline = headline;

            HeadlineText.Text = headline;
            DetailText.Text = detail;

            Color dotColor;
            string edgeKey;
            string surfaceKey;
            switch (nextState)
            {
                case SessionState.Active:
                    dotColor = ActiveDotColor;
                    edgeKey = "GlassEdgeActiveBrush";
                    surfaceKey = "GlassSurfaceActiveBrush";
                    break;
                case SessionState.Searching:
                    dotColor = SearchingDotColor;
                    edgeKey = "GlassEdgeSearchingBrush";
                    surfaceKey = "GlassSurfaceBrush";
                    break;
                case SessionState.Attention:
                    dotColor = AttentionDotColor;
                    edgeKey = "GlassEdgeAttentionBrush";
                    surfaceKey = "GlassSurfaceBrush";
                    break;
                default:
                    dotColor = StandbyDotColor;
                    edgeKey = "GlassEdgeBrush";
                    surfaceKey = "GlassSurfaceBrush";
                    break;
            }

            StatusDot.Fill = new SolidColorBrush(dotColor);
            SessionStageBorder.BorderBrush = (Brush)FindResource(edgeKey);
            SessionStageBorder.Background = (Brush)FindResource(surfaceKey);

            UpdateSearchingPulse(nextState, MotionEnabled);

            if (changed && hasShown && MotionEnabled)
            {
                var ease = new CubicEase { EasingMode = EasingMode.EaseOut };

                var fadeIn = new DoubleAnimation(0.5, 1.0, TimeSpan.FromMilliseconds(220)) { EasingFunction = ease };
                var slideIn = new DoubleAnimation(6.0, 0.0, TimeSpan.FromMilliseconds(220)) { EasingFunction = ease };
                FocalContentPanel.BeginAnimation(OpacityProperty, fadeIn);
                FocalSlide.BeginAnimation(TranslateTransform.YProperty, slideIn);

                var glowTarget = nextState == SessionState.Active ? 1.0 : 0.0;
                var glowAnim = new DoubleAnimation(glowTarget, TimeSpan.FromMilliseconds(260)) { EasingFunction = ease };
                ActiveGlassGlow.BeginAnimation(OpacityProperty, glowAnim);
            }
            else if (!MotionEnabled || !hasShown)
            {
                ActiveGlassGlow.BeginAnimation(OpacityProperty, null);
                ActiveGlassGlow.Opacity = nextState == SessionState.Active ? 1.0 : 0.0;
            }
        }

        private void UpdateSearchingPulse(SessionState state, bool motion)
        {
            if (state == SessionState.Searching && motion)
            {
                var pulse = new DoubleAnimation(1.0, 0.35, TimeSpan.FromMilliseconds(1100))
                {
                    AutoReverse = true,
                    RepeatBehavior = RepeatBehavior.Forever,
                    EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
                };
                StatusDot.BeginAnimation(OpacityProperty, pulse);
            }
            else
            {
                StatusDot.BeginAnimation(OpacityProperty, null);
                StatusDot.Opacity = 1.0;
            }
        }

        private async void OnCleanClick(object sender, RoutedEventArgs e)
        {
            await RunCleanup();
        }

        private async Task RunCleanup()
        {
            if (cleaning) return;
            cleaning = true;
            CleanButton.IsEnabled = false;
            try
            {
                CleanupInfoText.Text = "Scanning your user Temp folder…";
                var files = await Task.Run(() => TempCleanup.Scan(TempCleanup.UserFolder));
                if (!IsLoaded) return;
                if (files.Count == 0)
                {
                    CleanupInfoText.Text = "No eligible temp files found.";
                    return;
                }
                string size = TempCleanup.FormatSize(files.Sum(f => f.Size));
                string summary = files.Count + " eligible file(s) · " + size;
                CleanupInfoText.Text = summary;
                if (!DialogWindow.ShowMessage(
                        this,
                        "Clean temporary files",
                        "Permanently remove " + files.Count + " old .tmp file(s) (" + size + ") from\n" +
                        TempCleanup.UserFolder + "?\n\nFiles in use or changed since the scan will be skipped.",
                        true,
                        false))
                {
                    return;
                }
                CleanupInfoText.Text = "Removing the confirmed files…";
                var result = await Task.Run(() => TempCleanup.Clean(files));
                if (IsLoaded)
                {
                    CleanupInfoText.Text = result.Removed + " removed · " + TempCleanup.FormatSize(result.Bytes) +
                        " · " + result.Skipped + " skipped";
                }
            }
            catch (Exception ex)
            {
                if (IsLoaded)
                {
                    CleanupInfoText.Text = "Cleanup could not finish.";
                    DialogWindow.ShowMessage(this, "Temp cleanup", ex.Message, false, true);
                }
            }
            finally
            {
                cleaning = false;
                if (IsLoaded) CleanButton.IsEnabled = true;
            }
        }

        private void OnWindowClosing(object sender, CancelEventArgs e)
        {
            timer.Stop();
            running = false;
            restorePending = !session.Stop();
            if (restorePending)
            {
                UpdateView();
                if (!DialogWindow.ShowMessage(
                        this,
                        "Restore incomplete",
                        "Windows could not restore all player settings. Exit anyway? Restarting the emulator will reset them.",
                        true,
                        true))
                {
                    e.Cancel = true;
                }
            }
        }
    }
}
