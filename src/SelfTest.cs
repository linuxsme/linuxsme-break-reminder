using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Windows.Forms;
using Timer = System.Windows.Forms.Timer;

namespace BreakReminder
{
    /// <summary>
    /// Automated end-to-end check of the real tray app and overlay forms.
    /// Invoked only with: BreakReminder.exe --test-run &lt;output-dir&gt;
    /// It never loads or saves user settings and exits after one short cycle.
    /// </summary>
    internal static class SelfTest
    {
        public static bool IsTestInvocation(string[] args)
        {
            if (args == null)
            {
                return false;
            }
            for (int i = 0; i < args.Length; i++)
            {
                if (string.Equals(args[i], "--test-run", StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
            return false;
        }

        public static int Run(string[] args)
        {
            string dir = null;
            try
            {
                dir = GetOption(args, "--test-run");
                if (string.IsNullOrEmpty(dir))
                {
                    return 2;
                }
                dir = Path.GetFullPath(dir);
                Directory.CreateDirectory(dir);
                double work = ParseSeconds(args, "--work-seconds", 2.0);
                double brk = ParseSeconds(args, "--break-seconds", 2.0);
                double snooze = ParseSeconds(args, "--snooze-seconds", 1.0);
                if (work < 0.4 || brk < 0.4 || snooze < 0.4 || work > 120 || brk > 120 || snooze > 120)
                {
                    throw new ArgumentException("Test durations must be between 0.4 and 120 seconds.");
                }

                SelfTestSession session;
                Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
                TrayAppContext context = new TrayAppContext(
                    TimeSpan.FromSeconds(work),
                    TimeSpan.FromSeconds(brk),
                    TimeSpan.FromSeconds(snooze),
                    true);
                try
                {
                    session = new SelfTestSession(context, dir, work, brk, snooze);
                    Application.Run(context);
                    session.WriteResult();
                    return session.Success ? 0 : 1;
                }
                finally
                {
                    try
                    {
                        context.Dispose();
                    }
                    catch
                    {
                    }
                }
            }
            catch (Exception ex)
            {
                if (!string.IsNullOrEmpty(dir))
                {
                    try
                    {
                        Directory.CreateDirectory(dir);
                        File.WriteAllText(Path.Combine(dir, "result.json"), MinimalErrorJson(ex, dir), new UTF8Encoding(false));
                    }
                    catch
                    {
                    }
                }
                return 1;
            }
        }

        private sealed class TestCheck
        {
            public string Name;
            public bool Pass;
            public string Detail;
        }

        private sealed class SelfTestSession
        {
            private readonly TrayAppContext _context;
            private readonly string _dir;
            private readonly double _workSeconds;
            private readonly double _breakSeconds;
            private readonly double _snoozeSeconds;
            private readonly Timer _timer;
            private readonly Stopwatch _stopwatch;
            private readonly List<TestCheck> _checks = new List<TestCheck>();
            private readonly List<string> _errors = new List<string>();
            private readonly List<string> _phaseEvents = new List<string>();
            private readonly List<string> _screenshots = new List<string>();
            private readonly double _globalDeadline;
            private int _stage;
            private double _stageDeadline;
            private bool _snoozeHandled;
            private bool _skipHandled;
            private bool _finished;
            private bool _completed;
            private double _snoozeClickedAt = -1;
            private double _skipClickedAt = -1;
            private double _firstBreakAt = -1;
            private double _secondBreakAt = -1;
            private double _thirdBreakAt = -1;
            private double _thirdBreakEndAt = -1;

            public SelfTestSession(TrayAppContext context, string dir, double workSeconds, double breakSeconds, double snoozeSeconds)
            {
                _context = context;
                _dir = dir;
                _workSeconds = workSeconds;
                _breakSeconds = breakSeconds;
                _snoozeSeconds = snoozeSeconds;
                _stopwatch = Stopwatch.StartNew();
                _globalDeadline = workSeconds * 2.0 + breakSeconds + snoozeSeconds + 25.0;
                _stageDeadline = workSeconds + 10.0;
                _context.Engine.PhaseChanged += OnEnginePhaseChanged;
                RunDialogChecks();
                _timer = new Timer();
                _timer.Interval = 100;
                _timer.Tick += OnTick;
                _timer.Start();
            }

            private void RunDialogChecks()
            {
                try
                {
                    Check("tray icon has a context menu",
                        _context.NotifyIcon != null && _context.NotifyIcon.ContextMenuStrip != null
                        && _context.NotifyIcon.ContextMenuStrip.Items.Count >= 8,
                        "items=" + (_context.NotifyIcon != null && _context.NotifyIcon.ContextMenuStrip != null
                            ? _context.NotifyIcon.ContextMenuStrip.Items.Count.ToString(CultureInfo.InvariantCulture) : "n/a"));

                    using (SettingsForm form = new SettingsForm(AppSettings.Defaults()))
                    {
                        AppSettings initial = form.GetSettings();
                        Check("settings dialog opens with 57/17 defaults",
                            initial.WorkMinutes == 57 && initial.BreakMinutes == 17,
                            "work=" + initial.WorkMinutes.ToString(CultureInfo.InvariantCulture) + ", break=" + initial.BreakMinutes.ToString(CultureInfo.InvariantCulture));
                        NumericUpDown work = FindNumeric(form, "workMinutes");
                        NumericUpDown brk = FindNumeric(form, "breakMinutes");
                        Check("settings dialog bounds are 1-480 work and 1-240 break",
                            work != null && brk != null
                            && work.Minimum == 1 && work.Maximum == 480 && brk.Minimum == 1 && brk.Maximum == 240,
                            "work=" + (work != null ? work.Minimum + "-" + work.Maximum : "missing")
                            + ", break=" + (brk != null ? brk.Minimum + "-" + brk.Maximum : "missing"));
                        if (work != null && brk != null)
                        {
                            work.Value = 33;
                            brk.Value = 11;
                            AppSettings edited = form.GetSettings();
                            Check("settings dialog returns edited times",
                                edited.WorkMinutes == 33 && edited.BreakMinutes == 11,
                                "work=" + edited.WorkMinutes.ToString(CultureInfo.InvariantCulture) + ", break=" + edited.BreakMinutes.ToString(CultureInfo.InvariantCulture));
                        }
                    }

                    using (SettingsForm form = new SettingsForm(new AppSettings(999, 0)))
                    {
                        AppSettings normalized = form.GetSettings();
                        Check("settings dialog normalizes invalid input to defaults",
                            normalized.WorkMinutes == 57 && normalized.BreakMinutes == 17,
                            "work=" + normalized.WorkMinutes.ToString(CultureInfo.InvariantCulture) + ", break=" + normalized.BreakMinutes.ToString(CultureInfo.InvariantCulture));
                    }
                }
                catch (Exception ex)
                {
                    Check("settings dialog checks complete", false, ex.Message);
                }
            }

            private static NumericUpDown FindNumeric(Form form, string name)
            {
                Control[] found = form.Controls.Find(name, true);
                if (found.Length > 0 && found[0] is NumericUpDown)
                {
                    return (NumericUpDown)found[0];
                }
                return null;
            }

            public bool Success
            {
                get
                {
                    if (!_completed || _errors.Count > 0)
                    {
                        return false;
                    }
                    for (int i = 0; i < _checks.Count; i++)
                    {
                        if (!_checks[i].Pass)
                        {
                            return false;
                        }
                    }
                    return _checks.Count > 0;
                }
            }

            private double Now
            {
                get { return _stopwatch.Elapsed.TotalSeconds; }
            }

            private void OnEnginePhaseChanged(Phase phase)
            {
                _phaseEvents.Add(phase.ToString() + "@" + Now.ToString("0.00", CultureInfo.InvariantCulture));
            }

            private void Check(string name, bool pass, string detail)
            {
                TestCheck c = new TestCheck();
                c.Name = name;
                c.Pass = pass;
                c.Detail = detail ?? string.Empty;
                _checks.Add(c);
                if (!pass)
                {
                    _errors.Add("CHECK FAILED: " + name + (string.IsNullOrEmpty(detail) ? string.Empty : " (" + detail + ")"));
                }
            }

            private void OnTick(object sender, EventArgs e)
            {
                if (_finished)
                {
                    return;
                }
                try
                {
                    if (Now > _globalDeadline)
                    {
                        _errors.Add("Global timeout reached at stage " + _stage.ToString(CultureInfo.InvariantCulture) + ".");
                        Finish(false);
                        return;
                    }
                    switch (_stage)
                    {
                        case 0:
                            StepWaitFirstBreak();
                            break;
                        case 1:
                            StepSnooze();
                            break;
                        case 2:
                            StepSkip();
                            break;
                        case 3:
                            StepNaturalBreakEnd();
                            break;
                    }
                }
                catch (Exception ex)
                {
                    _errors.Add("Exception in stage " + _stage.ToString(CultureInfo.InvariantCulture) + ": " + ex);
                    Finish(false);
                }
            }

            private void StepWaitFirstBreak()
            {
                OverlayForm overlay = _context.PrimaryOverlay;
                if (_context.Engine.Phase != Phase.OnBreak || overlay == null || !overlay.Visible)
                {
                    if (Now > _stageDeadline)
                    {
                        _errors.Add("First break overlay did not appear within " + _stageDeadline.ToString("0.0", CultureInfo.InvariantCulture) + "s.");
                        Finish(false);
                    }
                    return;
                }

                _firstBreakAt = Now;
                Check("first break overlay is visible", overlay.Visible, "disposed=" + overlay.IsDisposed + ", visible=" + overlay.Visible);
                Check("break overlay is topmost", overlay.TopMost, "TopMost=" + overlay.TopMost);
                Rectangle pb = Screen.PrimaryScreen.Bounds;
                Check("primary overlay covers the primary screen", overlay.Bounds == pb,
                    "overlay=" + overlay.Bounds.ToString() + ", primary=" + pb.ToString());
                Check("one overlay exists per monitor", _context.OverlayCount == Screen.AllScreens.Length,
                    "overlays=" + _context.OverlayCount.ToString(CultureInfo.InvariantCulture) + ", screens=" + Screen.AllScreens.Length.ToString(CultureInfo.InvariantCulture));
                Check("snooze and skip buttons are present",
                    overlay.SnoozeButton != null && overlay.SnoozeButton.Visible && overlay.SkipButton != null && overlay.SkipButton.Visible,
                    "snooze=" + (overlay.SnoozeButton != null) + ", skip=" + (overlay.SkipButton != null));
                TimeSpan remaining = _context.Engine.Remaining;
                Check("break countdown starts at the configured break length",
                    remaining.TotalSeconds > _breakSeconds - 1.0 && remaining.TotalSeconds <= _breakSeconds + 0.5,
                    "remaining=" + remaining.TotalSeconds.ToString("0.00", CultureInfo.InvariantCulture) + "s, expected=" + _breakSeconds.ToString("0.00", CultureInfo.InvariantCulture) + "s");

                string shot = Path.Combine(_dir, "break-overlay-1.png");
                bool shotOk = CaptureOverlay(overlay, shot);
                Check("first overlay render captured", shotOk, shot);

                if (overlay.SnoozeButton != null)
                {
                    overlay.SnoozeButton.PerformClick();
                }
                _snoozeClickedAt = Now;
                _stage = 1;
                _snoozeHandled = false;
                _stageDeadline = Now + _snoozeSeconds + 10.0;
            }

            private void StepSnooze()
            {
                if (!_snoozeHandled)
                {
                    if (_context.Engine.Phase == Phase.Working && _context.OverlayCount == 0)
                    {
                        _snoozeHandled = true;
                        Check("Snooze closes the overlay and returns to work", true, "overlays=" + _context.OverlayCount);
                        TimeSpan left = _context.Engine.Remaining;
                        Check("Snooze resumes work with the snooze delay",
                            left.TotalSeconds > 0.0 && left.TotalSeconds <= _snoozeSeconds + 1.5,
                            "remaining=" + left.TotalSeconds.ToString("0.00", CultureInfo.InvariantCulture) + "s, snooze=" + _snoozeSeconds.ToString("0.00", CultureInfo.InvariantCulture) + "s");
                    }
                    else if (Now > _stageDeadline)
                    {
                        _errors.Add("Snooze did not close the overlay in time.");
                        Finish(false);
                    }
                    return;
                }

                OverlayForm overlay = _context.PrimaryOverlay;
                if (_context.Engine.Phase != Phase.OnBreak || overlay == null || !overlay.Visible)
                {
                    if (Now > _stageDeadline)
                    {
                        _errors.Add("Break overlay did not return after the snooze delay.");
                        Finish(false);
                    }
                    return;
                }

                _secondBreakAt = Now;
                double snoozeElapsed = _secondBreakAt - _snoozeClickedAt;
                Check("break returns after the snooze delay",
                    snoozeElapsed >= _snoozeSeconds - 0.6 && snoozeElapsed <= _snoozeSeconds + 2.0,
                    "elapsed=" + snoozeElapsed.ToString("0.00", CultureInfo.InvariantCulture) + "s, delay=" + _snoozeSeconds.ToString("0.00", CultureInfo.InvariantCulture) + "s");
                TimeSpan remaining = _context.Engine.Remaining;
                Check("a full break starts after snoozing",
                    remaining.TotalSeconds > _breakSeconds - 1.2 && remaining.TotalSeconds <= _breakSeconds + 0.5,
                    "remaining=" + remaining.TotalSeconds.ToString("0.00", CultureInfo.InvariantCulture) + "s");

                string shot = Path.Combine(_dir, "break-overlay-2.png");
                bool shotOk = CaptureOverlay(overlay, shot);
                Check("second overlay render captured", shotOk, shot);

                if (overlay.SkipButton != null)
                {
                    overlay.SkipButton.PerformClick();
                }
                _skipClickedAt = Now;
                _stage = 2;
                _skipHandled = false;
                _stageDeadline = Now + 10.0;
            }

            private void StepSkip()
            {
                if (!_skipHandled)
                {
                    if (_context.Engine.Phase == Phase.Working && _context.OverlayCount == 0)
                    {
                        _skipHandled = true;
                        Check("Skip break closes the overlay and returns to work", true, "overlays=" + _context.OverlayCount);
                        TimeSpan left = _context.Engine.Remaining;
                        Check("Skip break restarts a full work interval",
                            left.TotalSeconds > _workSeconds - 1.5 && left.TotalSeconds <= _workSeconds + 0.5,
                            "remaining=" + left.TotalSeconds.ToString("0.00", CultureInfo.InvariantCulture) + "s, work=" + _workSeconds.ToString("0.00", CultureInfo.InvariantCulture) + "s");
                        _stageDeadline = Now + _workSeconds + 10.0;
                    }
                    else if (Now > _stageDeadline)
                    {
                        _errors.Add("Skip break did not close the overlay in time.");
                        Finish(false);
                    }
                    return;
                }

                OverlayForm overlay = _context.PrimaryOverlay;
                if (_context.Engine.Phase != Phase.OnBreak || overlay == null || !overlay.Visible)
                {
                    if (Now > _stageDeadline)
                    {
                        _errors.Add("Third break overlay did not appear after the work interval.");
                        Finish(false);
                    }
                    return;
                }

                _thirdBreakAt = Now;
                double workElapsed = _thirdBreakAt - _skipClickedAt;
                Check("next break occurs after a full work interval",
                    workElapsed >= _workSeconds - 0.6 && workElapsed <= _workSeconds + 2.0,
                    "elapsed=" + workElapsed.ToString("0.00", CultureInfo.InvariantCulture) + "s, work=" + _workSeconds.ToString("0.00", CultureInfo.InvariantCulture) + "s");
                _stage = 3;
                _stageDeadline = Now + _breakSeconds + 10.0;
            }

            private void StepNaturalBreakEnd()
            {
                if (_context.Engine.Phase == Phase.Working && _context.OverlayCount == 0)
                {
                    _thirdBreakEndAt = Now;
                    double breakActual = _thirdBreakEndAt - _thirdBreakAt;
                    Check("break ends automatically after the configured duration",
                        breakActual >= _breakSeconds - 0.6 && breakActual <= _breakSeconds + 1.6,
                        "elapsed=" + breakActual.ToString("0.00", CultureInfo.InvariantCulture) + "s, break=" + _breakSeconds.ToString("0.00", CultureInfo.InvariantCulture) + "s");
                    TimeSpan left = _context.Engine.Remaining;
                    Check("work interval restarts after the break ends",
                        left.TotalSeconds > _workSeconds - 1.5 && left.TotalSeconds <= _workSeconds + 0.5,
                        "remaining=" + left.TotalSeconds.ToString("0.00", CultureInfo.InvariantCulture) + "s");
                    int onBreakEvents = 0;
                    int workingEvents = 0;
                    for (int i = 0; i < _phaseEvents.Count; i++)
                    {
                        if (_phaseEvents[i].StartsWith("OnBreak@", StringComparison.Ordinal)) onBreakEvents++;
                        if (_phaseEvents[i].StartsWith("Working@", StringComparison.Ordinal)) workingEvents++;
                    }
                    Check("phase transition sequence is complete", onBreakEvents == 3 && workingEvents == 3,
                        "OnBreak=" + onBreakEvents.ToString(CultureInfo.InvariantCulture) + ", Working=" + workingEvents.ToString(CultureInfo.InvariantCulture));
                    Finish(true);
                    return;
                }
                if (Now > _stageDeadline)
                {
                    _errors.Add("Break overlay did not close automatically at the end of the break.");
                    Finish(false);
                }
            }

            private bool CaptureOverlay(OverlayForm overlay, string path)
            {
                try
                {
                    Application.DoEvents();
                    overlay.Refresh();
                    int w = overlay.Width;
                    int h = overlay.Height;
                    if (w <= 0 || h <= 0)
                    {
                        _errors.Add("Overlay has empty bounds for capture.");
                        return false;
                    }
                    using (Bitmap bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb))
                    {
                        overlay.DrawToBitmap(bmp, new Rectangle(0, 0, w, h));
                        bmp.Save(path, ImageFormat.Png);
                    }
                    _screenshots.Add(path);
                    FileInfo fi = new FileInfo(path);
                    if (!fi.Exists || fi.Length < 4000)
                    {
                        _errors.Add("Overlay capture file is missing or too small: " + path);
                        return false;
                    }
                    if (Environment.UserInteractive)
                    {
                        try
                        {
                            string screenPath = Path.ChangeExtension(path, null) + "-screen.png";
                            using (Bitmap screen = new Bitmap(w, h, PixelFormat.Format32bppArgb))
                            {
                                using (Graphics g = Graphics.FromImage(screen))
                                {
                                    g.CopyFromScreen(overlay.Bounds.Location, Point.Empty, overlay.Size);
                                }
                                screen.Save(screenPath, ImageFormat.Png);
                            }
                            _screenshots.Add(screenPath);
                        }
                        catch
                        {
                        }
                    }
                    return true;
                }
                catch (Exception ex)
                {
                    _errors.Add("Capture failed: " + ex.Message);
                    return false;
                }
            }

            private void Finish(bool completed)
            {
                if (_finished)
                {
                    return;
                }
                _finished = true;
                _completed = completed;
                try
                {
                    _timer.Stop();
                    _timer.Dispose();
                }
                catch
                {
                }
                _context.Engine.PhaseChanged -= OnEnginePhaseChanged;
                _context.RequestExitForTest();
            }

            public void WriteResult()
            {
                StringBuilder sb = new StringBuilder();
                sb.Append("{\r\n");
                sb.Append("  \"success\": ").Append(Success ? "true" : "false").Append(",\r\n");
                sb.Append("  \"completed\": ").Append(_completed ? "true" : "false").Append(",\r\n");
                EnvironmentInfo env = EnvironmentInfo.Collect();
                env.AppendJsonFields(sb);
                sb.Append("  \"workSeconds\": ").Append(Num(_workSeconds)).Append(",\r\n");
                sb.Append("  \"breakSeconds\": ").Append(Num(_breakSeconds)).Append(",\r\n");
                sb.Append("  \"snoozeSeconds\": ").Append(Num(_snoozeSeconds)).Append(",\r\n");
                sb.Append("  \"timings\": {\r\n");
                sb.Append("    \"firstBreakAt\": ").Append(Num(_firstBreakAt)).Append(",\r\n");
                sb.Append("    \"secondBreakAt\": ").Append(Num(_secondBreakAt)).Append(",\r\n");
                sb.Append("    \"thirdBreakAt\": ").Append(Num(_thirdBreakAt)).Append(",\r\n");
                sb.Append("    \"thirdBreakEndAt\": ").Append(Num(_thirdBreakEndAt)).Append("\r\n");
                sb.Append("  },\r\n");
                AppendStringArray(sb, "phaseEvents", _phaseEvents, true);
                AppendStringArray(sb, "screenshots", _screenshots, true);
                AppendStringArray(sb, "errors", _errors, true);
                sb.Append("  \"checks\": [\r\n");
                for (int i = 0; i < _checks.Count; i++)
                {
                    TestCheck c = _checks[i];
                    sb.Append("    {\"name\": \"").Append(JsonEscape(c.Name))
                        .Append("\", \"pass\": ").Append(c.Pass ? "true" : "false")
                        .Append(", \"detail\": \"").Append(JsonEscape(c.Detail)).Append("\"}");
                    sb.Append(i < _checks.Count - 1 ? ",\r\n" : "\r\n");
                }
                sb.Append("  ]\r\n");
                sb.Append("}\r\n");
                File.WriteAllText(Path.Combine(_dir, "result.json"), sb.ToString(), new UTF8Encoding(false));
            }
        }

        private sealed class EnvironmentInfo
        {
            public bool IsAdmin;
            public bool UserInteractive;
            public int SessionId;
            public string MachineName;
            public string UserName;
            public string OsVersion;
            public string Version;
            public string ExePath;
            public string Sha256;
            public List<string> Screens = new List<string>();

            public static EnvironmentInfo Collect()
            {
                EnvironmentInfo info = new EnvironmentInfo();
                info.UserInteractive = Environment.UserInteractive;
                info.SessionId = Process.GetCurrentProcess().SessionId;
                info.MachineName = Environment.MachineName;
                info.UserName = Environment.UserName;
                info.OsVersion = Environment.OSVersion.VersionString;
                info.Version = Assembly.GetExecutingAssembly().GetName().Version.ToString();
                info.ExePath = Application.ExecutablePath;
                try
                {
                    info.IsAdmin = IsAdministrator();
                }
                catch
                {
                    info.IsAdmin = false;
                }
                try
                {
                    using (SHA256 sha = SHA256.Create())
                    using (FileStream fs = File.OpenRead(Application.ExecutablePath))
                    {
                        byte[] hash = sha.ComputeHash(fs);
                        StringBuilder hex = new StringBuilder(hash.Length * 2);
                        for (int i = 0; i < hash.Length; i++)
                        {
                            hex.Append(hash[i].ToString("x2", CultureInfo.InvariantCulture));
                        }
                        info.Sha256 = hex.ToString();
                    }
                }
                catch
                {
                    info.Sha256 = string.Empty;
                }
                try
                {
                    Screen[] screens = Screen.AllScreens;
                    for (int i = 0; i < screens.Length; i++)
                    {
                        info.Screens.Add(screens[i].DeviceName + "|primary=" + screens[i].Primary + "|bounds=" + screens[i].Bounds.ToString());
                    }
                }
                catch
                {
                }
                return info;
            }

            public void AppendJsonFields(StringBuilder sb)
            {
                sb.Append("  \"version\": \"").Append(JsonEscape(Version)).Append("\",\r\n");
                sb.Append("  \"timestampUtc\": \"").Append(DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture)).Append("\",\r\n");
                sb.Append("  \"machineName\": \"").Append(JsonEscape(MachineName)).Append("\",\r\n");
                sb.Append("  \"userName\": \"").Append(JsonEscape(UserName)).Append("\",\r\n");
                sb.Append("  \"osVersion\": \"").Append(JsonEscape(OsVersion)).Append("\",\r\n");
                sb.Append("  \"exePath\": \"").Append(JsonEscape(ExePath)).Append("\",\r\n");
                sb.Append("  \"exeSha256\": \"").Append(JsonEscape(Sha256)).Append("\",\r\n");
                sb.Append("  \"userInteractive\": ").Append(UserInteractive ? "true" : "false").Append(",\r\n");
                sb.Append("  \"sessionId\": ").Append(SessionId.ToString(CultureInfo.InvariantCulture)).Append(",\r\n");
                sb.Append("  \"isAdministrator\": ").Append(IsAdmin ? "true" : "false").Append(",\r\n");
                AppendStringArray(sb, "screens", Screens, true);
            }
        }

        private static bool IsAdministrator()
        {
            using (WindowsIdentity identity = WindowsIdentity.GetCurrent())
            {
                WindowsPrincipal principal = new WindowsPrincipal(identity);
                return principal.IsInRole(WindowsBuiltInRole.Administrator);
            }
        }

        private static string GetOption(string[] args, string name)
        {
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (string.Equals(args[i], name, StringComparison.OrdinalIgnoreCase))
                {
                    return args[i + 1];
                }
            }
            return null;
        }

        private static double ParseSeconds(string[] args, string name, double defaultValue)
        {
            string raw = GetOption(args, name);
            if (raw == null)
            {
                return defaultValue;
            }
            double value;
            if (!double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out value))
            {
                throw new ArgumentException("Invalid value for " + name + ": " + raw);
            }
            return value;
        }

        private static string Num(double value)
        {
            if (value < 0)
            {
                return "null";
            }
            return value.ToString("0.###", CultureInfo.InvariantCulture);
        }

        private static void AppendStringArray(StringBuilder sb, string name, List<string> items, bool trailingComma)
        {
            sb.Append("  \"").Append(name).Append("\": [");
            for (int i = 0; i < items.Count; i++)
            {
                if (i > 0) sb.Append(", ");
                sb.Append("\"").Append(JsonEscape(items[i])).Append("\"");
            }
            sb.Append("]");
            if (trailingComma) sb.Append(",");
            sb.Append("\r\n");
        }

        private static string MinimalErrorJson(Exception ex, string dir)
        {
            StringBuilder sb = new StringBuilder();
            sb.Append("{\r\n  \"success\": false,\r\n  \"error\": \"").Append(JsonEscape(ex.ToString())).Append("\"\r\n}\r\n");
            return sb.ToString();
        }

        private static string JsonEscape(string value)
        {
            if (value == null)
            {
                return string.Empty;
            }
            StringBuilder sb = new StringBuilder(value.Length + 8);
            for (int i = 0; i < value.Length; i++)
            {
                char c = value[i];
                switch (c)
                {
                    case '\\': sb.Append("\\\\"); break;
                    case '"': sb.Append("\\\""); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < 32)
                        {
                            sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        }
                        else
                        {
                            sb.Append(c);
                        }
                        break;
                }
            }
            return sb.ToString();
        }
    }
}
