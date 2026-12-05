using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Amare
{
    internal enum SessionState { Standby, Searching, Active, Attention }

    internal static class DesktopAppearance
    {
        [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW")]
        private static extern bool ReadPreference(uint action, uint parameter, out int value, uint flags);
        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

        internal static bool WindowsAnimationsEnabled()
        {
            int enabled;
            return ReadPreference(0x1042, 0, out enabled, 0) && enabled != 0;
        }

        internal static bool CanAnimate(Control control)
        {
            var form = control.FindForm() as MainForm;
            return form != null && form.MotionEnabled && form.Visible && form.WindowState != FormWindowState.Minimized;
        }

        internal static void DarkTitleBar(IntPtr handle)
        {
            int enabled = 1;
            if (DwmSetWindowAttribute(handle, 20, ref enabled, sizeof(int)) != 0)
                DwmSetWindowAttribute(handle, 19, ref enabled, sizeof(int));
        }

        internal static Color Blend(Color from, Color to, float fraction)
        {
            return Color.FromArgb((int)(from.R + (to.R - from.R) * fraction),
                (int)(from.G + (to.G - from.G) * fraction), (int)(from.B + (to.B - from.B) * fraction));
        }
    }

    internal sealed class SessionDial : Control
    {
        private readonly Timer frames = new Timer { Interval = 33 };
        private readonly Stopwatch elapsed = new Stopwatch();
        private SessionState state;
        private float angle, startAngle, endAngle;

        internal SessionDial()
        {
            DoubleBuffered = true;
            SetStyle(ControlStyles.SupportsTransparentBackColor, true);
            SetStyle(ControlStyles.Selectable, false);
            TabStop = false;
            AccessibleRole = AccessibleRole.Graphic;
            AccessibleName = "Session indicator";
            frames.Tick += Advance;
        }

        internal void SetState(SessionState next)
        {
            if (state == next) return;
            state = next;
            Turn(next == SessionState.Active ? 184 : 94);
        }

        internal void Turn(float degrees)
        {
            startAngle = angle % 360f;
            endAngle = startAngle + degrees;
            if (!DesktopAppearance.CanAnimate(this)) { Settle(); return; }
            elapsed.Restart();
            frames.Start();
        }

        internal void Settle()
        {
            frames.Stop();
            elapsed.Reset();
            angle = endAngle;
            Invalidate();
        }

        private void Advance(object sender, EventArgs args)
        {
            float time = elapsed.ElapsedMilliseconds / 880f;
            if (time >= 1f || !DesktopAppearance.CanAnimate(this)) { Settle(); return; }
            float remaining = 1f - time;
            angle = endAngle - (endAngle - startAngle) * remaining * remaining * remaining;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var g = e.Graphics;
            var canvas = g.Save();
            float scale = Math.Min(Width / 210f, Height / 188f);
            if (scale <= 0) { g.Restore(canvas); return; }
            g.TranslateTransform(Width * 0.53f, Height / 2f);
            g.ScaleTransform(scale, scale);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Color signal;
            switch (state)
            {
                case SessionState.Active: signal = Color.FromArgb(201, 250, 128); break;
                case SessionState.Attention: signal = Color.FromArgb(239, 185, 111); break;
                case SessionState.Searching: signal = Color.FromArgb(156, 198, 112); break;
                default: signal = Color.FromArgb(129, 154, 113); break;
            }
            using (var ink = new SolidBrush(Color.FromArgb(13, 17, 17)))
            using (var rim = new Pen(Color.FromArgb(64, 75, 70)))
            using (var tick = new Pen(Color.FromArgb(84, 96, 88), 1.2f))
            using (var lit = new Pen(signal, 2))
            using (var hub = new LinearGradientBrush(new Rectangle(-26, -26, 52, 52),
                Color.FromArgb(59, 69, 62), Color.FromArgb(19, 24, 23), 58f))
            using (var mark = new SolidBrush(Color.FromArgb(220, 231, 216)))
            {
                g.FillEllipse(ink, -76, -76, 152, 152);
                g.DrawEllipse(rim, -78, -78, 156, 156);
                g.DrawEllipse(rim, -70, -70, 140, 140);
                var fixedRing = g.Save();
                for (int i = 0; i < 72; i++)
                {
                    bool major = i % 6 == 0;
                    g.DrawLine(major ? lit : tick, 0, -82, 0, major ? -89 : -85);
                    g.RotateTransform(5);
                }
                g.Restore(fixedRing);
                var rotor = g.Save();
                g.RotateTransform(angle);
                using (var blade = new GraphicsPath())
                using (var metal = new LinearGradientBrush(new Rectangle(-45, -67, 86, 58),
                    Color.FromArgb(110, 128, 111), Color.FromArgb(30, 38, 36), 53f))
                using (var bevel = new Pen(Color.FromArgb(111, 132, 112), 0.8f))
                {
                    blade.AddBezier(-12, -22, -26, -29, -40, -42, -37, -55);
                    blade.AddBezier(-37, -55, -24, -64, -13, -68, -2, -66);
                    blade.AddBezier(-2, -66, -16, -49, -11, -34, 2, -24);
                    blade.CloseFigure();
                    for (int i = 0; i < 9; i++)
                    {
                        g.FillPath(metal, blade);
                        g.DrawPath(bevel, blade);
                        g.RotateTransform(40);
                    }
                }
                g.Restore(rotor);
                g.DrawArc(lit, -78, -78, 156, 156, angle - 75, state == SessionState.Active ? 88 : 32);
                g.FillEllipse(hub, -25, -25, 50, 50);
                g.DrawEllipse(rim, -25, -25, 50, 50);
                g.FillPolygon(mark, new Point[] { new Point(-13, 9), new Point(-1, -11), new Point(3, -11),
                    new Point(14, 9), new Point(8, 9), new Point(1, -4), new Point(-7, 9) });
            }
            g.Restore(canvas);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) frames.Dispose();
            base.Dispose(disposing);
        }
    }

    internal sealed class FadeButton : Button
    {
        private readonly Timer frames = new Timer { Interval = 25 };
        private readonly Stopwatch elapsed = new Stopwatch();
        private readonly Color normal, hover;
        private Color from, to;

        internal FadeButton(Color normal, Color hover)
        {
            this.normal = normal;
            this.hover = hover;
            DoubleBuffered = true;
            ApplyColor(normal);
            frames.Tick += delegate
            {
                float t = Math.Min(1f, elapsed.ElapsedMilliseconds / 160f);
                if (!DesktopAppearance.CanAnimate(this)) t = 1f;
                ApplyColor(DesktopAppearance.Blend(from, to, t));
                if (t >= 1f) frames.Stop();
            };
        }

        private void ApplyColor(Color color)
        {
            FlatAppearance.MouseOverBackColor = color;
            BackColor = color;
        }

        private void FadeTo(Color color)
        {
            frames.Stop();
            if (!DesktopAppearance.CanAnimate(this)) { ApplyColor(color); return; }
            from = BackColor;
            to = color;
            elapsed.Restart();
            frames.Start();
        }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); FadeTo(hover); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); FadeTo(normal); }
        protected override void Dispose(bool disposing)
        {
            if (disposing) frames.Dispose();
            base.Dispose(disposing);
        }
    }
}
