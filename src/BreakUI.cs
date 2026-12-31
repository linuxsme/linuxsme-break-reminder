using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Media;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Timer = System.Windows.Forms.Timer;

namespace BreakReminder
{
    internal static class AppIcons
    {
        public static Icon LoadExeIcon()
        {
            try
            {
                Icon icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
                if (icon != null)
                {
                    return icon;
                }
            }
            catch
            {
            }
            return (Icon)SystemIcons.Application.Clone();
        }
    }

    /// <summary>
    /// Full-screen, always-on-top break screen. One instance covers each
    /// monitor. The primary screen repeats the countdown and offers Snooze and
    /// Skip; secondary screens just dim and show the remaining time.
    /// </summary>
    public sealed class OverlayForm : Form
    {
        private const int SWP_NOSIZE = 0x0001;
        private const int SWP_NOMOVE = 0x0002;
        private const int SWP_NOACTIVATE = 0x0010;
        private const int SWP_SHOWWINDOW = 0x0040;
        private static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int x, int y, int cx, int cy, uint flags);

        [DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr hWnd);

        private readonly BreakEngine _engine;
        private readonly bool _primary;
        private readonly TimeSpan _snoozeDelay;
        private readonly Rectangle _screenBounds;
        private readonly Timer _timer;
        private Button _snoozeButton;
        private Button _skipButton;
        private Font _buttonFont;
        private int _lastTopMostTick;
        private bool _allowClose;

        public OverlayForm(BreakEngine engine, Rectangle screenBounds, bool primary, TimeSpan snoozeDelay)
        {
            _engine = engine;
            _screenBounds = screenBounds;
            _primary = primary;
            _snoozeDelay = snoozeDelay;

            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            Bounds = screenBounds;
            TopMost = true;
            KeyPreview = true;
            BackColor = Color.FromArgb(9, 24, 40);
            DoubleBuffered = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
            Text = primary ? "Break Reminder - Time for a break" : "Break Reminder - Break in progress";
            AccessibleName = "Break Reminder break screen";
            AccessibleDescription = "Time for a break. Use Snooze or Skip break on the main display.";
            try
            {
                Icon = AppIcons.LoadExeIcon();
            }
            catch
            {
            }

            if (primary)
            {
                _snoozeButton = CreateOverlayButton(SnoozeText(snoozeDelay));
                _snoozeButton.AccessibleName = "Snooze break";
                _snoozeButton.Click += OnSnoozeClicked;
                _skipButton = CreateOverlayButton("Skip break");
                _skipButton.AccessibleName = "Skip break";
                _skipButton.Click += OnSkipClicked;
                Controls.Add(_snoozeButton);
                Controls.Add(_skipButton);
            }

            _timer = new Timer();
            _timer.Interval = 500;
            _timer.Tick += OnTimerTick;
            _lastTopMostTick = Environment.TickCount;
        }

        public bool AllowClose
        {
            get { return _allowClose; }
            set { _allowClose = value; }
        }

        public Button SnoozeButton
        {
            get { return _snoozeButton; }
        }

        public Button SkipButton
        {
            get { return _skipButton; }
        }

        public bool IsPrimary
        {
            get { return _primary; }
        }

        protected override bool ShowWithoutActivation
        {
            get { return !_primary; }
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            LayoutButtons();
            ReassertTopMost();
            if (_primary)
            {
                try
                {
                    Activate();
                    SetForegroundWindow(Handle);
                }
                catch
                {
                }
            }
            _timer.Start();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!_allowClose && e.CloseReason == CloseReason.UserClosing)
            {
                // Alt+F4 / title-less close gesture: treat as Skip break, but
                // defer the state change until this event has finished.
                e.Cancel = true;
                try
                {
                    BeginInvoke((MethodInvoker)delegate
                    {
                        _engine.SkipBreak();
                    });
                }
                catch
                {
                }
                return;
            }
            base.OnFormClosing(e);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            _timer.Stop();
            _timer.Dispose();
            base.OnFormClosed(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (_timer != null)
                {
                    _timer.Dispose();
                }
                if (_buttonFont != null)
                {
                    _buttonFont.Dispose();
                    _buttonFont = null;
                }
            }
            base.Dispose(disposing);
        }

        private static Button CreateOverlayButton(string text)
        {
            Button b = new Button();
            b.Text = text;
            b.FlatStyle = FlatStyle.Flat;
            b.BackColor = Color.FromArgb(30, 90, 122);
            b.ForeColor = Color.White;
            b.FlatAppearance.BorderSize = 0;
            b.FlatAppearance.MouseOverBackColor = Color.FromArgb(44, 117, 156);
            b.FlatAppearance.MouseDownBackColor = Color.FromArgb(22, 70, 95);
            b.UseVisualStyleBackColor = false;
            b.Cursor = Cursors.Hand;
            b.TabStop = true;
            return b;
        }

        private static string SnoozeText(TimeSpan delay)
        {
            if (delay == TimeSpan.FromMinutes(5))
            {
                return "Snooze 5 min";
            }
            double seconds = Math.Round(delay.TotalSeconds);
            if (seconds < 60)
            {
                return "Snooze " + seconds.ToString("0") + " s";
            }
            return "Snooze " + Math.Round(delay.TotalMinutes).ToString("0") + " min";
        }

        private void OnSnoozeClicked(object sender, EventArgs e)
        {
            try
            {
                BeginInvoke((MethodInvoker)delegate
                {
                    _engine.Snooze(_snoozeDelay);
                });
            }
            catch
            {
            }
        }

        private void OnSkipClicked(object sender, EventArgs e)
        {
            try
            {
                BeginInvoke((MethodInvoker)delegate
                {
                    _engine.SkipBreak();
                });
            }
            catch
            {
            }
        }

        private void OnTimerTick(object sender, EventArgs e)
        {
            Invalidate();
            if (unchecked(Environment.TickCount - _lastTopMostTick) >= 2000)
            {
                _lastTopMostTick = Environment.TickCount;
                ReassertTopMost();
                if (_primary)
                {
                    Activate();
                }
            }
        }

        private void ReassertTopMost()
        {
            if (!IsHandleCreated)
            {
                return;
            }
            try
            {
                SetWindowPos(Handle, HWND_TOPMOST, 0, 0, 0, 0,
                    SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE | SWP_SHOWWINDOW);
            }
            catch
            {
            }
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            LayoutButtons();
        }

        private float GetLogicalScale(Graphics g)
        {
            float dpiX = g.DpiX > 0 ? g.DpiX : 96f;
            float dpiY = g.DpiY > 0 ? g.DpiY : 96f;
            float logicalW = _screenBounds.Width * 96f / dpiX;
            float logicalH = _screenBounds.Height * 96f / dpiY;
            float scale = Math.Min(logicalW / 1920f, logicalH / 1080f);
            if (scale < 0.5f)
            {
                scale = 0.5f;
            }
            if (scale > 3f)
            {
                scale = 3f;
            }
            return scale;
        }

        private void LayoutButtons()
        {
            if (!_primary || _snoozeButton == null || _skipButton == null)
            {
                return;
            }
            if (ClientSize.Width <= 0 || ClientSize.Height <= 0)
            {
                return;
            }
            float dpiScale = 1f;
            float logicalScale = 1f;
            try
            {
                using (Graphics g = CreateGraphics())
                {
                    dpiScale = g.DpiX / 96f;
                    logicalScale = GetLogicalScale(g);
                }
            }
            catch
            {
            }

            float w = ClientSize.Width;
            float h = ClientSize.Height;
            float dpi = dpiScale > 0 ? dpiScale : 1f;
            float buttonW = Math.Max(w * 0.13f, 180f * dpi);
            buttonW = Math.Min(buttonW, w * 0.36f);
            float buttonH = Math.Max(44f * dpi, h * 0.058f);
            buttonH = Math.Min(buttonH, h * 0.12f);
            float gap = 22f * dpi;
            float total = buttonW * 2f + gap;
            float left = (w - total) / 2f;
            float top = h * 0.745f;
            if (top + buttonH > h - 10f)
            {
                top = h - buttonH - 10f;
            }

            _snoozeButton.Bounds = new Rectangle((int)Math.Round(left), (int)Math.Round(top), (int)Math.Round(buttonW), (int)Math.Round(buttonH));
            _skipButton.Bounds = new Rectangle((int)Math.Round(left + buttonW + gap), (int)Math.Round(top), (int)Math.Round(buttonW), (int)Math.Round(buttonH));

            float fontSize = 11.5f * logicalScale;
            if (fontSize < 9f)
            {
                fontSize = 9f;
            }
            if (fontSize > 16f)
            {
                fontSize = 16f;
            }
            Font newFont = new Font("Segoe UI", fontSize, FontStyle.Bold, GraphicsUnit.Point);
            _snoozeButton.Font = newFont;
            _skipButton.Font = newFont;
            if (_buttonFont != null)
            {
                _buttonFont.Dispose();
            }
            _buttonFont = newFont;
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            // Fully painted in OnPaint to avoid flicker.
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;

            int w = ClientSize.Width;
            int h = ClientSize.Height;
            if (w <= 0 || h <= 0)
            {
                return;
            }

            using (LinearGradientBrush bg = new LinearGradientBrush(
                new Rectangle(0, 0, w, h),
                Color.FromArgb(8, 22, 37),
                Color.FromArgb(20, 61, 88),
                90f))
            {
                g.FillRectangle(bg, 0, 0, w, h);
            }

            // Soft accent band at the top.
            using (LinearGradientBrush accent = new LinearGradientBrush(
                new Rectangle(0, 0, w, Math.Max(4, h / 220)),
                Color.FromArgb(56, 189, 248),
                Color.FromArgb(45, 212, 191),
                0f))
            {
                g.FillRectangle(accent, 0, 0, w, Math.Max(4, h / 220));
            }

            float scale = GetLogicalScale(g);
            float cx = w / 2f;
            StringFormat centered = new StringFormat();
            centered.Alignment = StringAlignment.Center;
            centered.LineAlignment = StringAlignment.Center;
            centered.FormatFlags = StringFormatFlags.NoWrap;

            string title = _primary ? "Time for a break" : "Break in progress";
            string subtitle = _primary
                ? "Look away from the screen, stretch, and rest your eyes."
                : "Break Reminder is active on your main display.";
            string countdown = BreakMath.Format(_engine.Remaining);
            Color titleColor = Color.FromArgb(240, 249, 255);
            Color subColor = Color.FromArgb(186, 214, 232);
            Color countColor = Color.FromArgb(125, 211, 252);

            if (_primary)
            {
                DrawCentered(g, title, 42f * scale, FontStyle.Bold, titleColor, cx, h * 0.245f, centered, 24f);
                DrawCentered(g, subtitle, 15f * scale, FontStyle.Regular, subColor, cx, h * 0.325f, centered, 10f);
                DrawCentered(g, countdown, 122f * scale, FontStyle.Bold, countColor, cx, h * 0.485f, centered, 56f);

                // Break progress bar.
                float totalSeconds = (float)_engine.CurrentPhaseDuration.TotalSeconds;
                float remainingSeconds = (float)_engine.Remaining.TotalSeconds;
                float progress = 0f;
                if (_engine.Phase == Phase.OnBreak && totalSeconds > 0)
                {
                    progress = 1f - (remainingSeconds / totalSeconds);
                    if (progress < 0f) progress = 0f;
                    if (progress > 1f) progress = 1f;
                }
                float barW = Math.Min(w * 0.44f, w - 120f);
                if (barW < 200f) barW = Math.Max(100f, w - 40f);
                float barH = Math.Max(6f, h * 0.007f);
                float barX = (w - barW) / 2f;
                float barY = h * 0.64f;
                using (SolidBrush track = new SolidBrush(Color.FromArgb(30, 55, 78)))
                {
                    g.FillRectangle(track, barX, barY, barW, barH);
                }
                if (progress > 0f)
                {
                    using (LinearGradientBrush fill = new LinearGradientBrush(
                        new Rectangle((int)barX, (int)barY, Math.Max(1, (int)barW), Math.Max(1, (int)barH)),
                        Color.FromArgb(56, 189, 248),
                        Color.FromArgb(45, 212, 191),
                        0f))
                    {
                        g.FillRectangle(fill, barX, barY, barW * progress, barH);
                    }
                }
            }
            else
            {
                DrawCentered(g, title, 34f * scale, FontStyle.Bold, titleColor, cx, h * 0.44f, centered, 22f);
                DrawCentered(g, countdown, 82f * scale, FontStyle.Bold, countColor, cx, h * 0.545f, centered, 44f);
                DrawCentered(g, subtitle, 13f * scale, FontStyle.Regular, subColor, cx, h * 0.64f, centered, 9f);
            }

            string footer = "LinuxSME Break Reminder  \u2022  " + BreakMath.FormatMinutes(_engine.WorkDuration)
                + " work / " + BreakMath.FormatMinutes(_engine.BreakDuration) + " break";
            DrawCentered(g, footer, 9.5f * scale, FontStyle.Regular, Color.FromArgb(127, 164, 189), cx, h * 0.94f, centered, 8f);
            centered.Dispose();
        }

        private static void DrawCentered(Graphics g, string text, float emPoints, FontStyle style, Color color,
            float centerX, float centerY, StringFormat format, float minPoints)
        {
            float size = emPoints < minPoints ? minPoints : emPoints;
            using (Font font = new Font("Segoe UI", size, style, GraphicsUnit.Point))
            using (SolidBrush brush = new SolidBrush(color))
            {
                g.DrawString(text, font, brush, centerX, centerY, format);
            }
        }
    }

    /// <summary>
    /// Modal settings dialog. NumericUpDown bounds enforce valid minute values.
    /// </summary>
    public sealed class SettingsForm : Form
    {
        private readonly NumericUpDown _work;
        private readonly NumericUpDown _break;

        public SettingsForm(AppSettings current)
        {
            AppSettings s = (current ?? AppSettings.Defaults()).Normalized();
            Text = "Break Reminder Settings";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterScreen;
            TopMost = true;
            AutoScaleMode = AutoScaleMode.Font;
            Font = new Font("Segoe UI", 10f, FontStyle.Regular, GraphicsUnit.Point);
            ClientSize = new Size(430, 235);
            Padding = new Padding(16);
            try
            {
                Icon = AppIcons.LoadExeIcon();
            }
            catch
            {
            }

            TableLayoutPanel layout = new TableLayoutPanel();
            layout.Dock = DockStyle.Fill;
            layout.ColumnCount = 2;
            layout.RowCount = 4;
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 58f));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 42f));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 46f));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 46f));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 52f));
            layout.Padding = new Padding(8);

            Label workLabel = new Label();
            workLabel.Text = "Work for (minutes):";
            workLabel.AutoSize = true;
            workLabel.Anchor = AnchorStyles.Left;
            layout.SetColumnSpan(workLabel, 1);

            _work = new NumericUpDown();
            _work.Name = "workMinutes";
            _work.Minimum = AppSettings.MinWorkMinutes;
            _work.Maximum = AppSettings.MaxWorkMinutes;
            _work.Value = s.WorkMinutes;
            _work.Width = 110;
            _work.Anchor = AnchorStyles.Left;
            _work.AccessibleName = "Work minutes";
            _work.TextAlign = HorizontalAlignment.Center;

            Label breakLabel = new Label();
            breakLabel.Text = "Break for (minutes):";
            breakLabel.AutoSize = true;
            breakLabel.Anchor = AnchorStyles.Left;

            _break = new NumericUpDown();
            _break.Name = "breakMinutes";
            _break.Minimum = AppSettings.MinBreakMinutes;
            _break.Maximum = AppSettings.MaxBreakMinutes;
            _break.Value = s.BreakMinutes;
            _break.Width = 110;
            _break.Anchor = AnchorStyles.Left;
            _break.AccessibleName = "Break minutes";
            _break.TextAlign = HorizontalAlignment.Center;

            Label hint = new Label();
            hint.Text = "Defaults: 57 minutes of work, then a 17 minute break.\r\n"
                + "The current phase restarts when you save new times.";
            hint.AutoSize = true;
            hint.ForeColor = Color.FromArgb(70, 88, 102);
            hint.Anchor = AnchorStyles.Left;
            hint.Margin = new Padding(3, 8, 3, 3);

            FlowLayoutPanel buttons = new FlowLayoutPanel();
            buttons.Dock = DockStyle.Fill;
            buttons.FlowDirection = FlowDirection.RightToLeft;
            buttons.WrapContents = false;
            buttons.Padding = new Padding(0, 6, 0, 0);

            Button save = new Button();
            save.Text = "Save";
            save.Width = 92;
            save.Height = 32;
            save.DialogResult = DialogResult.OK;
            save.AccessibleName = "Save settings";

            Button cancel = new Button();
            cancel.Text = "Cancel";
            cancel.Width = 92;
            cancel.Height = 32;
            cancel.DialogResult = DialogResult.Cancel;
            cancel.Margin = new Padding(8, 3, 3, 3);
            cancel.AccessibleName = "Cancel settings";

            buttons.Controls.Add(save);
            buttons.Controls.Add(cancel);

            layout.Controls.Add(workLabel, 0, 0);
            layout.Controls.Add(_work, 1, 0);
            layout.Controls.Add(breakLabel, 0, 1);
            layout.Controls.Add(_break, 1, 1);
            layout.Controls.Add(hint, 0, 2);
            layout.SetColumnSpan(hint, 2);
            layout.Controls.Add(buttons, 0, 3);
            layout.SetColumnSpan(buttons, 2);
            Controls.Add(layout);

            AcceptButton = save;
            CancelButton = cancel;
        }

        public AppSettings GetSettings()
        {
            return new AppSettings((int)_work.Value, (int)_break.Value);
        }
    }

    /// <summary>
    /// Owns the tray icon, context menu, global timer and break overlays.
    /// </summary>
    public sealed class TrayAppContext : ApplicationContext
    {
        private readonly BreakEngine _engine;
        private readonly Timer _timer;
        private readonly NotifyIcon _notifyIcon;
        private readonly ContextMenuStrip _menu;
        private readonly ToolStripMenuItem _statusItem;
        private readonly ToolStripMenuItem _takeBreakItem;
        private readonly ToolStripMenuItem _pauseItem;
        private readonly ToolStripMenuItem _resetItem;
        private readonly ToolStripMenuItem _settingsItem;
        private readonly ToolStripMenuItem _aboutItem;
        private readonly ToolStripMenuItem _exitItem;
        private readonly List<OverlayForm> _overlays = new List<OverlayForm>();
        private readonly TimeSpan _snoozeDelay;
        private readonly bool _quiet;
        private readonly bool _allowPersistence;
        private readonly Icon _icon;
        private AppSettings _settings;
        private string _lastTooltip;
        private bool _disposed;
        private bool _exiting;

        public TrayAppContext()
            : this(null, null, TimeSpan.FromMinutes(5), false, true)
        {
        }

        public TrayAppContext(TimeSpan workDuration, TimeSpan breakDuration, TimeSpan snoozeDelay, bool quiet)
            : this(workDuration, breakDuration, snoozeDelay, quiet, false)
        {
        }

        private TrayAppContext(TimeSpan? workOverride, TimeSpan? breakOverride, TimeSpan snoozeDelay, bool quiet, bool allowPersistence)
        {
            AppSettings loaded = allowPersistence ? SettingsStore.Load() : AppSettings.Defaults();
            _settings = loaded;
            _engine = new BreakEngine(
                workOverride ?? loaded.WorkDuration,
                breakOverride ?? loaded.BreakDuration);
            _snoozeDelay = snoozeDelay;
            _quiet = quiet;
            _allowPersistence = allowPersistence;

            _engine.PhaseChanged += OnPhaseChanged;
            _engine.PausedChanged += OnPausedChanged;

            _statusItem = new ToolStripMenuItem("Break in 57:00");
            _statusItem.Enabled = false;
            _statusItem.Font = new Font(_statusItem.Font, FontStyle.Bold);

            _takeBreakItem = new ToolStripMenuItem("Take a break now");
            _takeBreakItem.Click += delegate
            {
                _engine.TakeBreakNow();
                UpdateUi();
            };

            _pauseItem = new ToolStripMenuItem("Pause");
            _pauseItem.Click += delegate
            {
                if (_engine.IsPaused)
                {
                    _engine.Resume();
                }
                else
                {
                    _engine.Pause();
                }
                UpdateUi();
            };

            _resetItem = new ToolStripMenuItem("Reset timer");
            _resetItem.Click += delegate
            {
                _engine.ResetWork();
                UpdateUi();
            };

            _settingsItem = new ToolStripMenuItem("Settings...");
            _settingsItem.Click += delegate
            {
                ShowSettings();
            };

            _aboutItem = new ToolStripMenuItem("About");
            _aboutItem.Click += delegate
            {
                ShowAbout();
            };

            _exitItem = new ToolStripMenuItem("Exit");
            _exitItem.Click += delegate
            {
                ExitApplication();
            };

            _menu = new ContextMenuStrip();
            _menu.Items.Add(_statusItem);
            _menu.Items.Add(new ToolStripSeparator());
            _menu.Items.Add(_takeBreakItem);
            _menu.Items.Add(_pauseItem);
            _menu.Items.Add(_resetItem);
            _menu.Items.Add(new ToolStripSeparator());
            _menu.Items.Add(_settingsItem);
            _menu.Items.Add(_aboutItem);
            _menu.Items.Add(new ToolStripSeparator());
            _menu.Items.Add(_exitItem);
            _menu.Opening += delegate
            {
                UpdateMenuState();
            };

            _icon = AppIcons.LoadExeIcon();
            _notifyIcon = new NotifyIcon();
            _notifyIcon.Icon = _icon;
            _notifyIcon.Text = "Break Reminder";
            _notifyIcon.ContextMenuStrip = _menu;
            _notifyIcon.Visible = true;
            _notifyIcon.DoubleClick += delegate
            {
                ShowSettings();
            };
            _notifyIcon.BalloonTipTitle = "Break Reminder";
            _notifyIcon.BalloonTipIcon = ToolTipIcon.Info;

            _timer = new Timer();
            _timer.Interval = 500;
            _timer.Tick += delegate
            {
                _engine.Tick();
                UpdateUi();
            };
            _timer.Start();

            UpdateUi();

            if (!_quiet)
            {
                try
                {
                    string minutes = BreakMath.FormatMinutes(_engine.WorkDuration);
                    _notifyIcon.BalloonTipText = "Running in the notification area. Your first break is in "
                        + minutes + ". Right-click the tray icon to pause or change times.";
                    _notifyIcon.ShowBalloonTip(3500);
                }
                catch
                {
                }
            }
        }

        public BreakEngine Engine
        {
            get { return _engine; }
        }

        public int OverlayCount
        {
            get { return _overlays.Count; }
        }

        public OverlayForm PrimaryOverlay
        {
            get
            {
                for (int i = 0; i < _overlays.Count; i++)
                {
                    if (_overlays[i].IsPrimary)
                    {
                        return _overlays[i];
                    }
                }
                return null;
            }
        }

        public NotifyIcon NotifyIcon
        {
            get { return _notifyIcon; }
        }

        private void OnPhaseChanged(Phase phase)
        {
            if (_disposed)
            {
                return;
            }
            if (phase == Phase.OnBreak)
            {
                ShowOverlays();
                if (!_quiet)
                {
                    try
                    {
                        SystemSounds.Exclamation.Play();
                    }
                    catch
                    {
                    }
                }
            }
            else
            {
                CloseOverlays();
            }
            UpdateUi();
        }

        private void OnPausedChanged(bool paused)
        {
            UpdateUi();
        }

        private void ShowOverlays()
        {
            if (_overlays.Count > 0)
            {
                return;
            }
            try
            {
                Screen[] screens = Screen.AllScreens;
                Screen primaryScreen = Screen.PrimaryScreen;
                // Show secondary monitors first so the primary overlay is on top.
                for (int pass = 0; pass < 2; pass++)
                {
                    for (int i = 0; i < screens.Length; i++)
                    {
                        bool isPrimary = screens[i].Primary || (primaryScreen != null && screens[i].Equals(primaryScreen));
                        if ((pass == 0 && isPrimary) || (pass == 1 && !isPrimary))
                        {
                            continue;
                        }
                        OverlayForm form = new OverlayForm(_engine, screens[i].Bounds, isPrimary, _snoozeDelay);
                        _overlays.Add(form);
                        form.Show();
                    }
                }
            }
            catch
            {
                CloseOverlays();
                throw;
            }
        }

        private void CloseOverlays()
        {
            if (_overlays.Count == 0)
            {
                return;
            }
            List<OverlayForm> copy = new List<OverlayForm>(_overlays);
            _overlays.Clear();
            for (int i = 0; i < copy.Count; i++)
            {
                try
                {
                    copy[i].AllowClose = true;
                    copy[i].Close();
                    copy[i].Dispose();
                }
                catch
                {
                }
            }
        }

        private string StatusText()
        {
            string remaining = BreakMath.Format(_engine.Remaining);
            if (_engine.Phase == Phase.OnBreak)
            {
                return "On break - " + remaining;
            }
            if (_engine.IsPaused)
            {
                return "Paused - " + remaining;
            }
            return "Break in " + remaining;
        }

        private void UpdateUi()
        {
            if (_disposed || _notifyIcon == null)
            {
                return;
            }
            string status = StatusText();
            string tooltip = "Break Reminder - " + status;
            if (tooltip.Length > 63)
            {
                tooltip = tooltip.Substring(0, 63);
            }
            if (!string.Equals(tooltip, _lastTooltip, StringComparison.Ordinal))
            {
                _lastTooltip = tooltip;
                try
                {
                    _notifyIcon.Text = tooltip;
                }
                catch
                {
                }
            }
            UpdateMenuState();
        }

        private void UpdateMenuState()
        {
            if (_disposed || _statusItem == null)
            {
                return;
            }
            _statusItem.Text = StatusText();
            _takeBreakItem.Enabled = _engine.Phase == Phase.Working;
            _pauseItem.Enabled = _engine.Phase == Phase.Working;
            _pauseItem.Text = _engine.IsPaused ? "Resume" : "Pause";
        }

        private void ShowSettings()
        {
            if (_disposed)
            {
                return;
            }
            using (SettingsForm form = new SettingsForm(_settings))
            {
                if (form.ShowDialog() != DialogResult.OK)
                {
                    return;
                }
                AppSettings updated = form.GetSettings().Normalized();
                _settings = updated;
                if (_allowPersistence)
                {
                    try
                    {
                        SettingsStore.Save(updated);
                    }
                    catch (Exception ex)
                    {
                        MessageBox.Show(
                            "Your new times are active for this session, but the settings file could not be saved:\r\n\r\n"
                            + ex.Message + "\r\n\r\nTarget: " + SettingsStore.ResolveActivePath(),
                            "Break Reminder",
                            MessageBoxButtons.OK,
                            MessageBoxIcon.Warning);
                    }
                }
                _engine.ApplyDurations(updated.WorkDuration, updated.BreakDuration);
                UpdateUi();
            }
        }

        private void ShowAbout()
        {
            string path = _allowPersistence ? SettingsStore.ResolveActivePath() : "(test session - settings are not saved)";
            string text = "LinuxSME Break Reminder 1.0.0\r\n\r\n"
                + "Defaults: 57 minutes of work, then a 17 minute break.\r\n"
                + "Runs in the notification area (system tray).\r\n\r\n"
                + "Portable settings file:\r\n" + path + "\r\n\r\n"
                + "No installation, administrator rights, network access or background service is required.";
            MessageBox.Show(text, "About Break Reminder", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        private void ExitApplication()
        {
            if (_exiting)
            {
                return;
            }
            _exiting = true;
            Cleanup();
            ExitThread();
        }

        private void Cleanup()
        {
            if (_disposed)
            {
                return;
            }
            _disposed = true;
            try
            {
                _engine.PhaseChanged -= OnPhaseChanged;
                _engine.PausedChanged -= OnPausedChanged;
            }
            catch
            {
            }
            if (_timer != null)
            {
                _timer.Stop();
                _timer.Dispose();
            }
            CloseOverlays();
            if (_notifyIcon != null)
            {
                try
                {
                    _notifyIcon.Visible = false;
                }
                catch
                {
                }
                _notifyIcon.Dispose();
            }
            if (_menu != null)
            {
                _menu.Dispose();
            }
            if (_icon != null)
            {
                _icon.Dispose();
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                Cleanup();
            }
            base.Dispose(disposing);
        }

        public void RequestExitForTest()
        {
            ExitApplication();
        }
    }
}
