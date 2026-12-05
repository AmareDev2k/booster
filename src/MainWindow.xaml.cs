using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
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
        private readonly ObservableCollection<TempFile> eligibleItems = new ObservableCollection<TempFile>();
        private readonly ObservableCollection<GraphicsAdapterInfo> graphicsAdapters = new ObservableCollection<GraphicsAdapterInfo>();

        private TempRootsResolution tempRoots;
        private TempRootScanResult userScanResult;
        private TempRootScanResult winScanResult;
        private CancellationTokenSource cleanupCts;
        private GraphicsReport latestGraphicsReport;
        private SessionState currentState = SessionState.Standby;
        private string lastHeadline = string.Empty;
        private bool running;
        private bool restorePending;
        private bool scanning;
        private bool cleaning;
        private bool scanningUser;
        private bool scanningWin;
        private bool graphicsPanelOpen;
        private int graphicsRequestId;
        private bool searchingMotionActive;
        private int lastClosedNativeHandleCount = -1;
        private bool hasShown;

        public MainWindow()
        {
            InitializeComponent();
            DesktopAppearance.ConfigureWindowFrame(this);

            EligibleFilesList.ItemsSource = eligibleItems;
            GraphicsAdaptersList.ItemsSource = graphicsAdapters;

            AnimationsCheck.IsChecked = DesktopAppearance.WindowsAnimationsEnabled();
            AnimationsCheck.Checked += OnMotionToggleChanged;
            AnimationsCheck.Unchecked += OnMotionToggleChanged;

            timer.Tick += delegate { Poll(); };
            StateChanged += OnWindowStateChanged;
            ContentRendered += OnContentRendered;
            Closing += OnWindowClosing;
            Closed += delegate
            {
                CancelTempWork();
                CloseGraphicsPanel();
                timer.Stop();
                session.Stop();
            };

            RefreshResolvedTempRoots();
            UpdateMotionState();
            UpdateView();
        }

        internal int LastClosedNativeHandleCount
        {
            get { return lastClosedNativeHandleCount; }
        }

        internal GraphicsReport LatestGraphicsReport
        {
            get { return latestGraphicsReport; }
        }

        internal bool MotionEnabled
        {
            get { return AnimationsCheck.IsChecked == true && WindowState != WindowState.Minimized; }
        }

        private async void OnContentRendered(object sender, EventArgs e)
        {
            if (hasShown) return;
            hasShown = true;
            BoostButton.Focus();

            try
            {
                string status = await Task.Run(() => HardwareVirtualization.ReadStatus());
                if (IsLoaded)
                {
                    VirtualizationText.Text = status;
                }
            }
            catch
            {
                if (IsLoaded) VirtualizationText.Text = "Unknown";
            }

            try
            {
                string[] targets = GetGraphicsTargetPaths();
                GraphicsReport summary = await Task.Run(() => GraphicsInfo.LoadAdapters(false, targets));
                if (IsLoaded && !graphicsPanelOpen)
                {
                    GraphicsSummaryText.Text = summary.CompactSummary;
                    GraphicsSummaryText.ToolTip = summary.AssignmentSummary;
                    if (!string.IsNullOrEmpty(summary.DiagnosticError))
                    {
                        GraphicsSubtleHintText.Text = summary.DiagnosticError;
                    }
                }
            }
            catch (Exception ex)
            {
                if (IsLoaded && !graphicsPanelOpen)
                {
                    GraphicsSummaryText.Text = "DXGI unavailable";
                    GraphicsSubtleHintText.Text = ex.Message;
                }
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
            UpdateScanBarAnimation(UserScanTrack, UserScanSweep, UserScanSweepX, scanningUser, motion);
            UpdateScanBarAnimation(WinScanTrack, WinScanSweep, WinScanSweepX, scanningWin, motion);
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

        private static void UpdateScanBarAnimation(Border track, Border sweep, TranslateTransform transform, bool active, bool motion)
        {
            if (!active)
            {
                transform.BeginAnimation(TranslateTransform.XProperty, null);
                transform.X = -120;
                track.Visibility = Visibility.Collapsed;
                return;
            }

            track.Visibility = Visibility.Visible;
            if (motion)
            {
                sweep.Width = 120;
                sweep.Opacity = 1.0;
                var anim = new DoubleAnimation(-120.0, 720.0, TimeSpan.FromMilliseconds(1050))
                {
                    RepeatBehavior = RepeatBehavior.Forever,
                    EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
                };
                transform.BeginAnimation(TranslateTransform.XProperty, anim);
            }
            else
            {
                transform.BeginAnimation(TranslateTransform.XProperty, null);
                transform.X = 0;
                sweep.Width = 680;
                sweep.Opacity = 0.45;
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
            UpdateView();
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

        private string[] GetGraphicsTargetPaths()
        {
            string[] connected = session.GetConnectedPaths();
            if (connected != null && connected.Length > 0) return connected;
            if (!string.IsNullOrEmpty(session.SelectedPath)) return new string[] { session.SelectedPath };
            return new string[0];
        }

        private void OnRailSessionClick(object sender, RoutedEventArgs e)
        {
            if (graphicsPanelOpen)
            {
                CloseGraphicsPanel();
            }
        }

        private async void OnRailGraphicsClick(object sender, RoutedEventArgs e)
        {
            if (!graphicsPanelOpen)
            {
                await OpenGraphicsPanelAsync(false);
            }
        }

        private async void OnOpenGraphicsClick(object sender, RoutedEventArgs e)
        {
            await OpenGraphicsPanelAsync(false);
        }

        private async void OnRefreshGraphicsClick(object sender, RoutedEventArgs e)
        {
            await OpenGraphicsPanelAsync(true);
        }

        private void OnCloseGraphicsClick(object sender, RoutedEventArgs e)
        {
            CloseGraphicsPanel();
        }

        internal async Task OpenGraphicsPanelAsync(bool forceRefresh)
        {
            int reqId = ++graphicsRequestId;

            graphicsPanelOpen = true;
            SessionOverviewGrid.Visibility = Visibility.Collapsed;
            GraphicsDetailsPanel.Visibility = Visibility.Visible;
            WorkspaceTitleText.Text = "Graphics Details";
            RailSessionButton.Style = (Style)FindResource("RailNavButtonStyle");
            RailGraphicsButton.Style = (Style)FindResource("RailNavActiveStyle");

            RefreshGraphicsButton.IsEnabled = false;
            CloseGraphicsButton.IsEnabled = true;
            GraphicsAssignmentText.Text = "Querying DXGI adapters and Direct3D 11 feature levels on demand…";

            if (forceRefresh)
            {
                GraphicsInfo.ClearFeatureLevelCache();
            }

            string[] targets = GetGraphicsTargetPaths();
            try
            {
                GraphicsReport report = await Task.Run(() => GraphicsInfo.LoadAdapters(true, targets));
                if (!IsLoaded || !graphicsPanelOpen || reqId != graphicsRequestId) return;

                latestGraphicsReport = report;
                graphicsAdapters.Clear();
                if (report.Adapters != null)
                {
                    foreach (GraphicsAdapterInfo adapter in report.Adapters)
                    {
                        graphicsAdapters.Add(adapter);
                    }
                }
                if (GraphicsAdaptersList.ItemsSource == null)
                {
                    GraphicsAdaptersList.ItemsSource = graphicsAdapters;
                }

                GraphicsAssignmentText.Text = !string.IsNullOrEmpty(report.DiagnosticError)
                    ? report.DiagnosticError
                    : report.AssignmentSummary;
                GraphicsSummaryText.Text = report.CompactSummary;
                GraphicsSummaryText.ToolTip = report.AssignmentSummary;
                GraphicsSubtleHintText.Text = !string.IsNullOrEmpty(report.DiagnosticError)
                    ? report.DiagnosticError
                    : report.HardwareAdapterCount == 1
                        ? "1 adapter · D3D11 cached"
                        : report.HardwareAdapterCount + " adapters · D3D11 cached";
            }
            catch (Exception ex)
            {
                if (IsLoaded && graphicsPanelOpen && reqId == graphicsRequestId)
                {
                    GraphicsAssignmentText.Text = "Could not query graphics adapters: " + ex.Message;
                }
            }
            finally
            {
                if (IsLoaded && reqId == graphicsRequestId)
                {
                    RefreshGraphicsButton.IsEnabled = true;
                }
            }
        }

        internal void CloseGraphicsPanel()
        {
            graphicsRequestId++;
            graphicsPanelOpen = false;
            GraphicsDetailsPanel.Visibility = Visibility.Collapsed;
            SessionOverviewGrid.Visibility = Visibility.Visible;
            WorkspaceTitleText.Text = "Windows Emulator Session";
            RailSessionButton.Style = (Style)FindResource("RailNavActiveStyle");
            RailGraphicsButton.Style = (Style)FindResource("RailNavButtonStyle");

            GraphicsAdaptersList.ItemsSource = null;
            graphicsAdapters.Clear();
            latestGraphicsReport = null;
            lastClosedNativeHandleCount = GraphicsInfo.OpenNativeHandleCount;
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

            RailAttachedText.Text = count == 1 ? "1 player attached" : count + " players attached";

            string waitLabel = running ? "Waiting for player" : "Standby";
            PriorityText.Text = waitLabel;
            PowerText.Text = waitLabel;

            if (restorePending)
            {
                PriorityText.Text = "Restore pending";
                PowerText.Text = "Restore pending";
                RailStatusText.Text = "Attention";
                ApplyVisualState(
                    SessionState.Attention,
                    "Restore needs attention",
                    "Retry, or exit the emulator to clear its process settings.");
            }
            else if (!running)
            {
                RailStatusText.Text = "Standby";
                ApplyVisualState(
                    SessionState.Standby,
                    "Ready to boost",
                    "Start a session to prioritize your emulator in Windows.");
            }
            else if (count == 0)
            {
                RailStatusText.Text = session.Blocked > 0 ? "Limited access" : "Waiting";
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
                RailStatusText.Text = active ? "Boost active" : "Unavailable";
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

            var dotBrush = new SolidColorBrush(dotColor);
            StatusDot.Fill = dotBrush;
            RailStatusDot.Fill = dotBrush;

            var edgeBrush = (Brush)FindResource(edgeKey);
            SessionStageBorder.BorderBrush = edgeBrush;
            SessionDiscBorder.BorderBrush = edgeBrush;
            SessionStageBorder.Background = (Brush)FindResource(surfaceKey);

            SessionOuterHaloRing.Stroke = nextState == SessionState.Active
                ? new SolidColorBrush(Color.FromArgb(0x55, 0x7D, 0xD3, 0xFC))
                : nextState == SessionState.Attention
                    ? new SolidColorBrush(Color.FromArgb(0x45, 0xFB, 0xBF, 0x24))
                    : new SolidColorBrush(Color.FromArgb(0x1A, 0xFF, 0xFF, 0xFF));

            if (nextState == SessionState.Active)
            {
                SessionAccentRing.StrokeDashArray = null;
                SessionAccentRing.Opacity = 0.85;
                SessionAccentRing.Stroke = (Brush)FindResource("AccentBrush");
            }
            else if (nextState == SessionState.Searching)
            {
                SessionAccentRing.StrokeDashArray = new DoubleCollection { 16, 10 };
                SessionAccentRing.Stroke = (Brush)FindResource("AccentBrush");
            }
            else if (nextState == SessionState.Attention)
            {
                SessionAccentRing.StrokeDashArray = null;
                SessionAccentRing.Opacity = 0.6;
                SessionAccentRing.Stroke = (Brush)FindResource("AttentionBrush");
            }
            else
            {
                SessionAccentRing.Opacity = 0.0;
            }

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
            bool shouldRun = state == SessionState.Searching && motion;
            if (shouldRun)
            {
                if (!searchingMotionActive)
                {
                    searchingMotionActive = true;
                    var pulse = new DoubleAnimation(1.0, 0.35, TimeSpan.FromMilliseconds(1100))
                    {
                        AutoReverse = true,
                        RepeatBehavior = RepeatBehavior.Forever,
                        EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
                    };
                    StatusDot.BeginAnimation(OpacityProperty, pulse);

                    SessionAccentRing.Opacity = 0.65;
                    var spin = new DoubleAnimation(0.0, 360.0, TimeSpan.FromSeconds(5.0))
                    {
                        RepeatBehavior = RepeatBehavior.Forever
                    };
                    SessionRingRotation.BeginAnimation(RotateTransform.AngleProperty, spin);
                }
            }
            else
            {
                if (searchingMotionActive)
                {
                    searchingMotionActive = false;
                    StatusDot.BeginAnimation(OpacityProperty, null);
                    StatusDot.Opacity = 1.0;

                    SessionRingRotation.BeginAnimation(RotateTransform.AngleProperty, null);
                    SessionRingRotation.Angle = 0;
                }
                if (state == SessionState.Searching)
                {
                    SessionAccentRing.Opacity = 0.45;
                }
            }
        }

        private void RefreshResolvedTempRoots()
        {
            tempRoots = TempCleanup.ResolveRoots();
            ApplyRootDisplay(tempRoots.UserTemp, UserTempPathText, UserContextBadge, UserContextBadgeText, UserTempSummaryText, ScanUserButton, userScanResult);
            ApplyRootDisplay(tempRoots.WindowsTemp, WinTempPathText, WinContextBadge, WinContextBadgeText, WinTempSummaryText, ScanWinButton, winScanResult);
        }

        private void ApplyRootDisplay(
            TempRootInfo info,
            TextBlock pathText,
            Border badge,
            TextBlock badgeText,
            TextBlock summaryText,
            Button scanButton,
            TempRootScanResult existingResult)
        {
            pathText.Text = string.IsNullOrEmpty(info.Path) ? "(unavailable)" : info.Path;
            string tip = info.Path;
            if (info.IsDifferentAccountContext)
            {
                badge.Visibility = Visibility.Visible;
                badgeText.Text = "Elevated account";
                tip += "\nResolved under an elevated account context.";
            }
            else if (info.IsRedirected)
            {
                badge.Visibility = Visibility.Visible;
                badgeText.Text = "Redirected";
                tip += "\nRedirected TEMP/TMP path.";
            }
            else
            {
                badge.Visibility = Visibility.Collapsed;
            }

            if (!info.IsValid && !info.IsAccessDenied)
            {
                tip += "\nValidation blocked: " + info.ValidationError;
                summaryText.Text = "Unavailable — " + info.ValidationError;
                summaryText.Foreground = (Brush)FindResource("AttentionBrush");
                scanButton.IsEnabled = false;
            }
            else if (existingResult == null)
            {
                summaryText.Text = info.IsAccessDenied
                    ? "Access denied by Windows · Ready to re-check."
                    : "Ready to scan.";
                summaryText.Foreground = (Brush)FindResource(info.IsAccessDenied ? "AttentionBrush" : "InkSecondaryBrush");
                scanButton.IsEnabled = !scanning && !cleaning;
            }
            pathText.ToolTip = tip;
        }

        private async void OnCleanClick(object sender, RoutedEventArgs e)
        {
            if (scanning)
            {
                CancelTempWork();
                return;
            }
            await ScanTempTargetsAsync(true, true);
        }

        private async void OnScanUserClick(object sender, RoutedEventArgs e)
        {
            if (scanning || cleaning) return;
            await ScanTempTargetsAsync(true, false);
        }

        private async void OnScanWinClick(object sender, RoutedEventArgs e)
        {
            if (scanning || cleaning) return;
            await ScanTempTargetsAsync(false, true);
        }

        private void CancelTempWork()
        {
            var cts = cleanupCts;
            if (cts != null && !cts.IsCancellationRequested)
            {
                try { cts.Cancel(); }
                catch (ObjectDisposedException) { }
            }
        }

        private async Task ScanTempTargetsAsync(bool includeUser, bool includeWin)
        {
            if (scanning || cleaning) return;

            RefreshResolvedTempRoots();
            scanning = true;
            scanningUser = includeUser;
            scanningWin = includeWin;

            CleanButton.Content = "Cancel";
            ScanUserButton.IsEnabled = false;
            ScanWinButton.IsEnabled = false;
            CleanSelectedButton.IsEnabled = false;
            SelectAllButton.IsEnabled = false;
            ClearSelectionButton.IsEnabled = false;

            if (includeUser)
            {
                UserTempSummaryText.Foreground = (Brush)FindResource("InkSecondaryBrush");
                UserTempSummaryText.Text = "Scanning nested folders…";
            }
            if (includeWin)
            {
                WinTempSummaryText.Foreground = (Brush)FindResource("InkSecondaryBrush");
                WinTempSummaryText.Text = "Scanning nested folders…";
            }
            CleanupInfoText.Text = includeUser && includeWin
                ? "Scanning User Temp and Windows Temp…"
                : includeUser ? "Scanning User Temp…" : "Scanning Windows Temp…";
            UpdateMotionState();

            var cts = new CancellationTokenSource();
            cleanupCts = cts;
            CancellationToken token = cts.Token;

            Action<TempScanProgress> progressHandler = delegate(TempScanProgress p)
            {
                Dispatcher.BeginInvoke((Action)delegate
                {
                    if (!IsLoaded || token.IsCancellationRequested) return;
                    string line = "Scanning… " + p.FilesFound + " found · " + p.EligibleCount + " eligible (" +
                        TempCleanup.FormatSize(p.EligibleBytes) + ")" +
                        (p.SkippedOrInaccessible > 0 ? " · " + p.SkippedOrInaccessible + " skipped" : string.Empty);
                    if (p.Kind == TempRootKind.UserTemp) UserTempSummaryText.Text = line;
                    else WinTempSummaryText.Text = line;
                });
            };

            try
            {
                if (includeUser)
                {
                    var res = await Task.Run(() => TempCleanup.ScanRoot(tempRoots.UserTemp, token, progressHandler), token);
                    if (!IsLoaded) return;
                    userScanResult = res;
                    ApplyScanResultToRow(res, UserTempSummaryText);
                    scanningUser = false;
                    UpdateMotionState();
                }

                if (includeWin)
                {
                    var res = await Task.Run(() => TempCleanup.ScanRoot(tempRoots.WindowsTemp, token, progressHandler), token);
                    if (!IsLoaded) return;
                    winScanResult = res;
                    ApplyScanResultToRow(res, WinTempSummaryText);
                    scanningWin = false;
                    UpdateMotionState();
                }

                RebuildEligiblePreviewList(includeUser, includeWin);
                CleanupInfoText.Text = ".tmp files older than 7 days · Skips junctions & symlinks · Confirm selected files before removal.";
            }
            catch (OperationCanceledException)
            {
                if (IsLoaded)
                {
                    if ((includeUser && !scanningUser) || (includeWin && !scanningWin))
                    {
                        RebuildEligiblePreviewList(includeUser && !scanningUser, includeWin && !scanningWin);
                    }
                    if (includeUser && scanningUser)
                    {
                        UserTempSummaryText.Text = "Scan cancelled — no files deleted.";
                        UserTempSummaryText.Foreground = (Brush)FindResource("InkSecondaryBrush");
                    }
                    if (includeWin && scanningWin)
                    {
                        WinTempSummaryText.Text = "Scan cancelled — no files deleted.";
                        WinTempSummaryText.Foreground = (Brush)FindResource("InkSecondaryBrush");
                    }
                    CleanupInfoText.Text = "Scan cancelled. No files were deleted.";
                }
            }
            catch (Exception ex)
            {
                if (IsLoaded)
                {
                    CleanupInfoText.Text = "Scan could not finish.";
                    DialogWindow.ShowMessage(this, "Temp scan error", ex.Message, false, true);
                }
            }
            finally
            {
                scanning = false;
                scanningUser = false;
                scanningWin = false;
                cleanupCts = null;
                cts.Dispose();
                if (IsLoaded)
                {
                    CleanButton.Content = "Scan temp files";
                    CleanButton.IsEnabled = true;
                    ScanUserButton.IsEnabled = tempRoots.UserTemp.IsValid || tempRoots.UserTemp.IsAccessDenied;
                    ScanWinButton.IsEnabled = tempRoots.WindowsTemp.IsValid || tempRoots.WindowsTemp.IsAccessDenied;
                    UpdateMotionState();
                    UpdateSelectionSummary();
                }
            }
        }

        private void ApplyScanResultToRow(TempRootScanResult res, TextBlock summaryText)
        {
            string baseStats = res.FilesFound + " found · " + res.EligibleCount + " eligible (" +
                TempCleanup.FormatSize(res.EligibleBytes) + ")" +
                (res.SkippedOrInaccessible > 0 ? " · " + res.SkippedOrInaccessible + " skipped" : string.Empty);

            switch (res.Status)
            {
                case TempRootStatus.Empty:
                    summaryText.Foreground = (Brush)FindResource("InkSecondaryBrush");
                    summaryText.Text = "0 found · 0 eligible (0 B) — Empty folder.";
                    break;
                case TempRootStatus.AccessDenied:
                    summaryText.Foreground = (Brush)FindResource("AttentionBrush");
                    summaryText.Text = "Access denied by Windows · 0 eligible.";
                    break;
                case TempRootStatus.InvalidRoot:
                    summaryText.Foreground = (Brush)FindResource("AttentionBrush");
                    summaryText.Text = "Unavailable — " + res.DetailMessage;
                    break;
                case TempRootStatus.PartialAccess:
                case TempRootStatus.NoEligibleFiles:
                    summaryText.Foreground = (Brush)FindResource(res.Status == TempRootStatus.PartialAccess ? "AttentionBrush" : "InkSecondaryBrush");
                    summaryText.Text = baseStats + " — " + res.DetailMessage;
                    break;
                case TempRootStatus.EligibleFound:
                    summaryText.Foreground = (Brush)FindResource("InkPrimaryBrush");
                    summaryText.Text = string.IsNullOrEmpty(res.DetailMessage) || res.DetailMessage == "Ready for selection."
                        ? baseStats
                        : baseStats + " · " + res.DetailMessage;
                    break;
                default:
                    summaryText.Foreground = (Brush)FindResource("InkSecondaryBrush");
                    summaryText.Text = res.DetailMessage;
                    break;
            }
        }

        private void RebuildEligiblePreviewList(bool replaceUser, bool replaceWin)
        {
            for (int i = eligibleItems.Count - 1; i >= 0; i--)
            {
                var item = eligibleItems[i];
                if ((replaceUser && item.RootKind == TempRootKind.UserTemp) ||
                    (replaceWin && item.RootKind == TempRootKind.WindowsTemp))
                {
                    item.PropertyChanged -= OnTempItemPropertyChanged;
                    eligibleItems.RemoveAt(i);
                }
            }

            if (replaceUser && userScanResult != null) AddScanItems(userScanResult);
            if (replaceWin && winScanResult != null) AddScanItems(winScanResult);

            CleanupPreviewPanel.Visibility = eligibleItems.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            PreviewHeaderText.Text = eligibleItems.Count + " eligible file(s) — select items to remove";
            UpdateSelectionSummary();
        }

        private void AddScanItems(TempRootScanResult res)
        {
            foreach (var item in res.EligibleFiles)
            {
                item.IsSelected = false;
                item.PropertyChanged += OnTempItemPropertyChanged;
                eligibleItems.Add(item);
            }
        }

        private void OnTempItemPropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            if (string.Equals(e.PropertyName, "IsSelected", StringComparison.Ordinal))
            {
                UpdateSelectionSummary();
            }
        }

        private void UpdateSelectionSummary()
        {
            int selectedCount = 0;
            long selectedBytes = 0;
            foreach (var item in eligibleItems)
            {
                if (item.IsSelected)
                {
                    selectedCount++;
                    selectedBytes += item.Size;
                }
            }

            SelectionSummaryText.Text = selectedCount + " of " + eligibleItems.Count + " selected (" +
                TempCleanup.FormatSize(selectedBytes) + ")";
            SelectAllButton.IsEnabled = !scanning && !cleaning && eligibleItems.Count > 0 && selectedCount < eligibleItems.Count;
            ClearSelectionButton.IsEnabled = !scanning && !cleaning && selectedCount > 0;
            CleanSelectedButton.IsEnabled = !scanning && !cleaning && selectedCount > 0;
        }

        private void OnSelectAllTempClick(object sender, RoutedEventArgs e)
        {
            foreach (var item in eligibleItems) item.IsSelected = true;
            UpdateSelectionSummary();
        }

        private void OnClearTempSelectionClick(object sender, RoutedEventArgs e)
        {
            foreach (var item in eligibleItems) item.IsSelected = false;
            UpdateSelectionSummary();
        }

        private async void OnCleanSelectedClick(object sender, RoutedEventArgs e)
        {
            await RunSelectedCleanupAsync();
        }

        private async Task RunSelectedCleanupAsync()
        {
            if (scanning || cleaning) return;

            var selected = eligibleItems.Where(f => f.IsSelected).ToList();
            if (selected.Count == 0) return;

            long selectedBytes = selected.Sum(f => f.Size);
            string sizeLabel = TempCleanup.FormatSize(selectedBytes);

            if (!DialogWindow.ShowMessage(
                    this,
                    "Clean temporary files",
                    "Permanently remove " + selected.Count + " selected .tmp file(s) (" + sizeLabel + ")?\n\n" +
                    "Each cleanup root and file handle will be revalidated before deletion. Locked, changed, or linked files will be skipped.",
                    true,
                    false))
            {
                return;
            }

            cleaning = true;
            CleanButton.IsEnabled = false;
            ScanUserButton.IsEnabled = false;
            ScanWinButton.IsEnabled = false;
            SelectAllButton.IsEnabled = false;
            ClearSelectionButton.IsEnabled = false;
            CleanSelectedButton.IsEnabled = false;
            CleanupInfoText.Text = "Revalidating and removing " + selected.Count + " selected file(s)…";

            var cts = new CancellationTokenSource();
            cleanupCts = cts;
            try
            {
                var result = await Task.Run(() => TempCleanup.Clean(selected, cts.Token), cts.Token);
                if (!IsLoaded) return;

                for (int i = eligibleItems.Count - 1; i >= 0; i--)
                {
                    var item = eligibleItems[i];
                    if (result.RemovedItems.Contains(item))
                    {
                        item.PropertyChanged -= OnTempItemPropertyChanged;
                        eligibleItems.RemoveAt(i);
                        UpdateScanResultAfterDeletion(item);
                    }
                    else
                    {
                        item.IsSelected = false;
                    }
                }

                if (userScanResult != null) ApplyScanResultToRow(userScanResult, UserTempSummaryText);
                if (winScanResult != null) ApplyScanResultToRow(winScanResult, WinTempSummaryText);

                string summary = result.Removed + " removed · " + TempCleanup.FormatSize(result.Bytes) +
                    " · " + result.Skipped + " skipped";
                CleanupInfoText.Text = summary;
                PreviewHeaderText.Text = eligibleItems.Count > 0
                    ? eligibleItems.Count + " remaining eligible file(s) · " + summary
                    : summary;
                if (eligibleItems.Count == 0)
                {
                    CleanupPreviewPanel.Visibility = Visibility.Collapsed;
                }
            }
            catch (OperationCanceledException)
            {
                if (IsLoaded) CleanupInfoText.Text = "Cleanup cancelled.";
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
                cleanupCts = null;
                cts.Dispose();
                if (IsLoaded)
                {
                    CleanButton.IsEnabled = true;
                    ScanUserButton.IsEnabled = tempRoots.UserTemp.IsValid || tempRoots.UserTemp.IsAccessDenied;
                    ScanWinButton.IsEnabled = tempRoots.WindowsTemp.IsValid || tempRoots.WindowsTemp.IsAccessDenied;
                    UpdateSelectionSummary();
                }
            }
        }

        private void UpdateScanResultAfterDeletion(TempFile removedItem)
        {
            var res = removedItem.RootKind == TempRootKind.WindowsTemp ? winScanResult : userScanResult;
            if (res == null) return;
            res.EligibleFiles.Remove(removedItem);
            if (res.FilesFound > 0) res.FilesFound--;
            if (res.EligibleCount > 0) res.EligibleCount--;
            res.EligibleBytes = Math.Max(0, res.EligibleBytes - removedItem.Size);
            if (res.EligibleCount == 0 && res.FilesFound == 0 && res.SkippedOrInaccessible == 0)
            {
                res.Status = TempRootStatus.Empty;
                res.DetailMessage = "Empty folder — 0 files found.";
            }
            else if (res.EligibleCount == 0)
            {
                res.Status = TempRootStatus.NoEligibleFiles;
                if (string.IsNullOrEmpty(res.DetailMessage) || res.DetailMessage == "Ready for selection.")
                    res.DetailMessage = "No remaining eligible .tmp files older than 7 days.";
            }
        }

        private void OnWindowClosing(object sender, CancelEventArgs e)
        {
            CancelTempWork();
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
