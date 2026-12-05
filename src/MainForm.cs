using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Amare
{
    internal sealed class SessionBanner : Panel
    {
        internal SessionBanner()
        {
            DoubleBuffered = true;
            BackColor = Color.FromArgb(22, 28, 26);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var g = e.Graphics;
            if (Width < 2 || Height < 2) return;
            using (var fill = new LinearGradientBrush(ClientRectangle, Color.FromArgb(19, 23, 23), BackColor, 0f))
            using (var rim = new Pen(Color.FromArgb(52, 63, 57)))
            using (var accent = new Pen(Color.FromArgb(177, 211, 135), 2))
            {
                g.FillRectangle(fill, ClientRectangle);
                g.DrawRectangle(rim, 0, 0, Width - 1, Height - 1);
                g.DrawLine(accent, 1, 1, Width * 0.11f, 1);
            }
        }
    }

    internal sealed class MainForm : Form
    {
        private static readonly Color Canvas = Color.FromArgb(11, 14, 15), Surface = Color.FromArgb(24, 29, 29),
            Ink = Color.FromArgb(236, 241, 234), Muted = Color.FromArgb(163, 177, 169),
            Dark = Color.FromArgb(19, 26, 19), Accent = Color.FromArgb(201, 235, 153);
        private readonly SessionDial dial = new SessionDial();
        private readonly CheckBox animations = new CheckBox();
        internal bool MotionEnabled { get { return animations.Checked; } }
        private readonly PlayerSession session = new PlayerSession();
        private readonly Timer timer = new Timer { Interval = 3000 };
        private readonly ToolTip tip = new ToolTip();
        private Label headline, detail, target, priority, power, cleanupInfo;
        private Button boost, choose, clean;
        private bool running, restorePending, cleaning;

        internal MainForm()
        {
            Text = "Amare-Booster";
            Icon = Icon.ExtractAssociatedIcon(typeof(MainForm).Assembly.Location);
            Font = new Font("Segoe UI", 10f);
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            BackColor = Canvas;
            ForeColor = Ink;
            ClientSize = new Size(748, 550);
            MaximizeBox = false;
            FormBorderStyle = FormBorderStyle.FixedSingle;
            StartPosition = FormStartPosition.CenterScreen;

            var root = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(22, 12, 22, 16),
                ColumnCount = 1, RowCount = 5 };
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            foreach (int size in new[] { 53, 216, 83, 84 }) root.RowStyles.Add(new RowStyle(SizeType.Absolute, size));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            Controls.Add(root);

            var header = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty };
            var icon = new PictureBox { Image = Icon.ToBitmap(), SizeMode = PictureBoxSizeMode.Zoom,
                Location = new Point(0, 7), Size = new Size(31, 31) };
            header.Controls.Add(icon);
            PutLabel(header, "Amare-Booster", 41, 2, 245, 38, 17, FontStyle.Bold, Ink);
            animations.SetBounds(464, 5, 130, 34);
            animations.Text = "Animations";
            animations.ForeColor = Ink;
            animations.FlatStyle = FlatStyle.Flat;
            animations.Checked = DesktopAppearance.WindowsAnimationsEnabled();
            tip.SetToolTip(animations, "Animate this window. The initial setting follows Windows.");
            animations.CheckedChanged += delegate
            {
                if (MotionEnabled) dial.Turn(130);
                else dial.Settle();
            };
            header.Controls.Add(animations);
            var fpsHelp = MakeButton(header, "FPS setup", 600, 5, 104, 33, false);
            fpsHelp.Click += delegate
            {
                MessageBox.Show(this,
                    "In your emulator, open Settings > Performance. On older builds, look under Engine.\n\n" +
                    "Enable high frame rate if available, choose a frame-rate target, then save and restart the emulator if prompted.\n\n" +
                    "Turn on Display FPS during gameplay. Compare the same scene with the booster stopped and started. " +
                    "The achievable frame rate depends on your PC and the game.",
                    "Emulator FPS setup", MessageBoxButtons.OK, MessageBoxIcon.Information);
            };
            root.Controls.Add(header, 0, 0);

            var banner = new SessionBanner { Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, 8) };
            dial.SetBounds(482, 7, 207, 193);
            dial.BackColor = Color.Transparent;
            banner.Controls.Add(dial);
            PutLabel(banner, "PERFORMANCE SESSION", 23, 14, 400, 24, 8.5f, FontStyle.Bold, Accent);
            headline = PutLabel(banner, "", 20, 41, 458, 58, 29, FontStyle.Bold, Ink);
            detail = PutLabel(banner, "", 23, 96, 438, 46, 10, FontStyle.Regular, Muted);
            boost = MakeButton(banner, "Start boost", 23, 151, 148, 39, true);
            boost.Click += delegate { Toggle(); };
            root.Controls.Add(banner, 0, 1);

            var playerPanel = PanelRow();
            PutLabel(playerPanel, "Emulator", 17, 9, 282, 20, 9, FontStyle.Regular, Muted);
            target = PutLabel(playerPanel, "", 16, 31, 283, 32, 13, FontStyle.Bold, Ink);
            PutLabel(playerPanel, "Virtualization (VT-x / AMD-V)", 309, 9, 216, 20, 9, FontStyle.Regular, Muted);
            var virtualization = PutLabel(playerPanel, "Checking…", 308, 31, 216, 32, 13, FontStyle.Bold, Ink);
            tip.SetToolTip(virtualization, "Windows hardware virtualization status. See the README for status meanings.");
            choose = MakeButton(playerPanel, "Choose player…", 537, 20, 150, 36, false);
            choose.Click += delegate { SelectPlayer(); };
            root.Controls.Add(playerPanel, 0, 2);

            var pair = new TableLayoutPanel { Dock = DockStyle.Fill, Margin = Padding.Empty, RowCount = 1, ColumnCount = 2 };
            pair.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            pair.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            var left = PanelRow();
            left.Margin = new Padding(0, 0, 4, 8);
            var right = PanelRow();
            right.Margin = new Padding(4, 0, 0, 8);
            PutLabel(left, "CPU scheduling", 17, 10, 305, 21, 9, FontStyle.Regular, Muted);
            PutLabel(right, "Execution speed", 17, 10, 305, 21, 9, FontStyle.Regular, Muted);
            priority = PutLabel(left, "", 16, 33, 313, 31, 13, FontStyle.Bold, Ink);
            power = PutLabel(right, "", 16, 33, 313, 31, 13, FontStyle.Bold, Ink);
            pair.Controls.Add(left, 0, 0);
            pair.Controls.Add(right, 1, 0);
            root.Controls.Add(pair, 0, 3);

            var bottom = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty };
            PutLabel(bottom, "Temp cleanup", 1, 6, 360, 28, 13, FontStyle.Bold, Ink);
            cleanupInfo = PutLabel(bottom, "Preview .tmp files older than 7 days in your user Temp folder.", 2, 36, 525, 32, 10, FontStyle.Regular, Muted);
            clean = MakeButton(bottom, "Scan temp files", 537, 21, 150, 37, false);
            clean.Click += async delegate { await RunCleanup(); };
            root.Controls.Add(bottom, 0, 4);

            timer.Tick += delegate { Poll(); };
            Shown += delegate { boost.Focus(); dial.Turn(76); };
            Shown += async delegate
            {
                string status = await Task.Run(() => HardwareVirtualization.ReadStatus());
                if (!IsDisposed && !Disposing) virtualization.Text = status;
            };
            Resize += delegate { if (WindowState == FormWindowState.Minimized) dial.Settle(); };
            FormClosing += OnClosing;
            UpdateView();
        }

        private static Panel PanelRow()
        {
            return new Panel { Dock = DockStyle.Fill, BackColor = Surface, Margin = new Padding(0, 0, 0, 8) };
        }

        private static Label PutLabel(Control parent, string text, int x, int y, int w, int h, float fontSize, FontStyle style, Color color)
        {
            var label = new Label { Text = text, Location = new Point(x, y), Size = new Size(w, h),
                BackColor = Color.Transparent, ForeColor = color, Font = new Font("Segoe UI", fontSize, style),
                AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft, UseMnemonic = false };
            parent.Controls.Add(label);
            return label;
        }

        private static Button MakeButton(Control parent, string text, int x, int y, int w, int h, bool primary)
        {
            var button = new FadeButton(primary ? Accent : Surface, primary ? Color.FromArgb(225, 249, 185) : Color.FromArgb(43, 54, 47))
            { Text = text, FlatStyle = FlatStyle.Flat, Location = new Point(x, y), Size = new Size(w, h),
                ForeColor = primary ? Dark : Ink, UseVisualStyleBackColor = false,
                Font = new Font("Segoe UI", 10, FontStyle.Bold), Cursor = Cursors.Hand };
            button.FlatAppearance.BorderSize = primary ? 0 : 1;
            button.FlatAppearance.BorderColor = Color.FromArgb(69, 81, 75);
            button.FlatAppearance.MouseDownBackColor = primary ? Color.FromArgb(168, 205, 120) : Color.FromArgb(54, 68, 58);
            parent.Controls.Add(button);
            return button;
        }

        private void SelectPlayer()
        {
            if (session.SelectedPath != null) session.SelectedPath = null;
            else using (var dialog = new OpenFileDialog { Title = "Select the BlueStacks or MSI emulator player executable",
                Filter = "Windows player executable (*.exe)|*.exe", RestoreDirectory = true })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    var info = FileVersionInfo.GetVersionInfo(dialog.FileName);
                    string product = (info.CompanyName + " " + info.ProductName + " " + info.FileDescription).Replace(" ", "");
                    if (product.IndexOf("bluestacks", StringComparison.OrdinalIgnoreCase) < 0 &&
                        product.IndexOf("msiappplayer", StringComparison.OrdinalIgnoreCase) < 0)
                    {
                        MessageBox.Show(this, "Select the emulator's player EXE from its BlueStacks or MSI App Player installation folder.",
                            "Player not recognized");
                        return;
                    }
                    session.SelectedPath = Path.GetFullPath(dialog.FileName);
                }
                catch (Exception e) { MessageBox.Show(this, e.Message, "Could not read player details"); }
            }
            UpdateView();
        }

        private void Toggle()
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
            try { session.Poll(); UpdateView(); }
            catch (System.ComponentModel.Win32Exception)
            {
                headline.Text = "Player scan unavailable";
                detail.Text = "Windows could not list players. Retrying in 3 seconds.";
                dial.SetState(SessionState.Attention);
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
            target.Text = session.SelectedPath == null ? "BlueStacks / MSI App Player" : Path.GetFileName(session.SelectedPath);
            tip.SetToolTip(target, session.SelectedPath ?? "Auto-detect running player instances in this Windows session.");
            choose.Text = session.SelectedPath == null ? "Choose player…" : "Use auto-detect";
            choose.Enabled = !running && !restorePending;
            boost.Text = restorePending ? "Retry restore" : running ? "Stop boost" : "Start boost";
            priority.Text = power.Text = running ? "Waiting for player" : "Standby";
            if (restorePending)
            {
                dial.SetState(SessionState.Attention);
                headline.Text = "Restore needs attention";
                detail.Text = "Retry, or exit the emulator to clear its process settings.";
                priority.Text = power.Text = "Restore pending";
            }
            else if (!running)
            {
                dial.SetState(SessionState.Standby);
                headline.Text = "Ready to boost";
                detail.Text = "Start a session to prioritize your emulator in Windows.";
            }
            else if (count == 0)
            {
                dial.SetState(session.Blocked > 0 ? SessionState.Attention : SessionState.Searching);
                headline.Text = session.Blocked > 0 ? "Player access limited" : "Waiting for player";
                detail.Text = session.Blocked > 0 ? "Windows denied access to a player. Retrying automatically."
                    : "Open your emulator. Amare will detect it automatically.";
            }
            else
            {
                bool active = session.Prioritized + session.HighQos > 0;
                dial.SetState(active ? SessionState.Active : SessionState.Attention);
                headline.Text = active ? "Boost active" : "Boost unavailable";
                detail.Text = count + (count == 1 ? " player connected." : " players connected.") +
                    (session.Blocked > 0 ? " Windows denied access to another player." : " Stop the session to restore settings.");
                priority.Text = StatusCount(session.Prioritized, count, "Above normal or higher", "Player default");
                power.Text = session.ReadablePower == 0 ? "Unavailable on this PC"
                    : StatusCount(session.HighQos, count, "High performance", "Player default");
            }
        }

        private async Task RunCleanup()
        {
            if (cleaning) return;
            cleaning = true;
            clean.Enabled = false;
            try
            {
                cleanupInfo.Text = "Scanning your user Temp folder…";
                var files = await Task.Run(() => TempCleanup.Scan(TempCleanup.UserFolder));
                if (IsDisposed || Disposing) return;
                if (files.Count == 0) { cleanupInfo.Text = "No eligible temp files found."; return; }
                string size = TempCleanup.FormatSize(files.Sum(f => f.Size));
                string summary = files.Count + " eligible file(s) · " + size;
                cleanupInfo.Text = summary;
                if (MessageBox.Show(this, "Permanently remove " + files.Count + " old .tmp file(s) (" + size + ") from\n" +
                    TempCleanup.UserFolder + "?\n\nFiles in use or changed since the scan will be skipped.",
                    "Clean temporary files", MessageBoxButtons.YesNo, MessageBoxIcon.Question,
                    MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
                cleanupInfo.Text = "Removing the confirmed files…";
                var result = await Task.Run(() => TempCleanup.Clean(files));
                if (!IsDisposed) cleanupInfo.Text = result.Removed + " removed · " + TempCleanup.FormatSize(result.Bytes) +
                    " · " + result.Skipped + " skipped";
            }
            catch (Exception ex)
            {
                if (!IsDisposed) { cleanupInfo.Text = "Cleanup could not finish."; MessageBox.Show(this, ex.Message, "Temp cleanup"); }
            }
            finally { cleaning = false; if (!IsDisposed) clean.Enabled = true; }
        }

        private void OnClosing(object sender, FormClosingEventArgs e)
        {
            timer.Stop();
            running = false;
            restorePending = !session.Stop();
            if (restorePending && e.CloseReason == CloseReason.UserClosing)
            {
                UpdateView();
                if (MessageBox.Show(this, "Windows could not restore all player settings. Exit anyway? Restarting the emulator will reset them.",
                    "Restore incomplete", MessageBoxButtons.YesNo, MessageBoxIcon.Warning,
                    MessageBoxDefaultButton.Button2) != DialogResult.Yes) e.Cancel = true;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            DesktopAppearance.DarkTitleBar(Handle);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { timer.Dispose(); tip.Dispose(); session.Stop(); }
            base.Dispose(disposing);
        }
    }
}
