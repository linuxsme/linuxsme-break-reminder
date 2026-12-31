using System;
using System.Globalization;
using System.IO;
using System.Text;

namespace BreakReminder
{
    public enum Phase
    {
        Working = 0,
        OnBreak = 1
    }

    public enum TickOutcome
    {
        None = 0,
        BreakStarted = 1,
        BreakEnded = 2
    }

    /// <summary>
    /// User-configurable settings. Durations are whole minutes; defaults are
    /// 57 minutes of work followed by a 17 minute break.
    /// </summary>
    public sealed class AppSettings
    {
        public const int DefaultWorkMinutes = 57;
        public const int DefaultBreakMinutes = 17;
        public const int MinWorkMinutes = 1;
        public const int MaxWorkMinutes = 480;
        public const int MinBreakMinutes = 1;
        public const int MaxBreakMinutes = 240;

        public int WorkMinutes;
        public int BreakMinutes;

        public AppSettings()
            : this(DefaultWorkMinutes, DefaultBreakMinutes)
        {
        }

        public AppSettings(int workMinutes, int breakMinutes)
        {
            WorkMinutes = workMinutes;
            BreakMinutes = breakMinutes;
        }

        public static AppSettings Defaults()
        {
            return new AppSettings(DefaultWorkMinutes, DefaultBreakMinutes);
        }

        public AppSettings Clone()
        {
            return new AppSettings(WorkMinutes, BreakMinutes);
        }

        public bool IsValid()
        {
            return WorkMinutes >= MinWorkMinutes && WorkMinutes <= MaxWorkMinutes
                && BreakMinutes >= MinBreakMinutes && BreakMinutes <= MaxBreakMinutes;
        }

        /// <summary>
        /// Replaces any out-of-range value with its default so a hand-edited
        /// or damaged settings file can never create a zero/negative timer.
        /// </summary>
        public AppSettings Normalized()
        {
            int work = (WorkMinutes >= MinWorkMinutes && WorkMinutes <= MaxWorkMinutes)
                ? WorkMinutes : DefaultWorkMinutes;
            int brk = (BreakMinutes >= MinBreakMinutes && BreakMinutes <= MaxBreakMinutes)
                ? BreakMinutes : DefaultBreakMinutes;
            return new AppSettings(work, brk);
        }

        public TimeSpan WorkDuration
        {
            get { return TimeSpan.FromMinutes(WorkMinutes); }
        }

        public TimeSpan BreakDuration
        {
            get { return TimeSpan.FromMinutes(BreakMinutes); }
        }
    }

    /// <summary>
    /// Portable INI-style settings store. It prefers a file beside the EXE and
    /// falls back to %LOCALAPPDATA% only when the EXE folder is not writable.
    /// It never uses the registry and never needs administrator rights.
    /// </summary>
    public static class SettingsStore
    {
        public const string FileName = "BreakReminder.settings.ini";

        public static string PortablePath()
        {
            return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, FileName);
        }

        public static string FallbackPath()
        {
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            return Path.Combine(Path.Combine(Path.Combine(local, "LinuxSME"), "BreakReminder"), "settings.ini");
        }

        /// <summary>
        /// Determines where settings should be read from/saved to: an existing
        /// portable file wins; otherwise the EXE folder is preferred when it is
        /// writable; otherwise the per-user LocalAppData fallback is used.
        /// </summary>
        public static string ResolveActivePath()
        {
            string portable = PortablePath();
            if (File.Exists(portable))
            {
                return portable;
            }

            string fallback = FallbackPath();
            if (File.Exists(fallback))
            {
                return fallback;
            }

            try
            {
                string dir = Path.GetDirectoryName(portable);
                string probe = Path.Combine(dir, ".breakreminder-write-test-" + Guid.NewGuid().ToString("N") + ".tmp");
                using (FileStream fs = new FileStream(probe, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    fs.WriteByte(0);
                }
                File.Delete(probe);
                return portable;
            }
            catch
            {
                return fallback;
            }
        }

        public static AppSettings Load()
        {
            return Load(ResolveActivePath());
        }

        public static AppSettings Load(string path)
        {
            AppSettings defaults = AppSettings.Defaults();
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
            {
                return defaults;
            }

            try
            {
                string[] lines = File.ReadAllLines(path, Encoding.UTF8);
                AppSettings result = AppSettings.Defaults();
                for (int i = 0; i < lines.Length; i++)
                {
                    string line = lines[i].Trim();
                    if (line.Length == 0 || line.StartsWith("#") || line.StartsWith(";"))
                    {
                        continue;
                    }
                    int eq = line.IndexOf('=');
                    if (eq <= 0)
                    {
                        continue;
                    }
                    string key = line.Substring(0, eq).Trim();
                    string value = line.Substring(eq + 1).Trim();
                    int parsed;
                    if (!int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out parsed))
                    {
                        continue;
                    }
                    if (string.Equals(key, "work_minutes", StringComparison.OrdinalIgnoreCase))
                    {
                        if (parsed >= AppSettings.MinWorkMinutes && parsed <= AppSettings.MaxWorkMinutes)
                        {
                            result.WorkMinutes = parsed;
                        }
                    }
                    else if (string.Equals(key, "break_minutes", StringComparison.OrdinalIgnoreCase))
                    {
                        if (parsed >= AppSettings.MinBreakMinutes && parsed <= AppSettings.MaxBreakMinutes)
                        {
                            result.BreakMinutes = parsed;
                        }
                    }
                }
                return result.Normalized();
            }
            catch
            {
                return defaults;
            }
        }

        /// <summary>
        /// Saves atomically to the active path and returns the path used. Throws
        /// IOException/UnauthorizedAccessException on failure so the UI can tell
        /// the user instead of silently losing their preference.
        /// </summary>
        public static string Save(AppSettings settings)
        {
            string path = ResolveActivePath();
            Save(settings, path);
            return path;
        }

        public static void Save(AppSettings settings, string path)
        {
            if (settings == null)
            {
                throw new ArgumentNullException("settings");
            }
            AppSettings normalized = settings.Normalized();
            string dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }

            string content =
                "# LinuxSME Break Reminder settings\r\n" +
                "# Whole minutes. Defaults: 57 minutes work, 17 minutes break.\r\n" +
                "# Allowed ranges: work 1-480, break 1-240.\r\n" +
                "work_minutes=" + normalized.WorkMinutes.ToString(CultureInfo.InvariantCulture) + "\r\n" +
                "break_minutes=" + normalized.BreakMinutes.ToString(CultureInfo.InvariantCulture) + "\r\n";

            string temp = path + ".tmp-" + Guid.NewGuid().ToString("N");
            try
            {
                File.WriteAllText(temp, content, new UTF8Encoding(false));
                if (File.Exists(path))
                {
                    try
                    {
                        File.Replace(temp, path, null);
                    }
                    catch (PlatformNotSupportedException)
                    {
                        File.Copy(temp, path, true);
                        File.Delete(temp);
                    }
                    catch (IOException)
                    {
                        // Some filesystems (e.g. certain network shares) do not
                        // support Replace. Fall back to an overwrite copy.
                        File.Copy(temp, path, true);
                        File.Delete(temp);
                    }
                }
                else
                {
                    File.Move(temp, path);
                }
            }
            finally
            {
                try
                {
                    if (File.Exists(temp))
                    {
                        File.Delete(temp);
                    }
                }
                catch
                {
                }
            }
        }
    }

    /// <summary>
    /// The countdown state machine, independent of WinForms and wall-clock
    /// timers. All times are UTC and deadline-based, so timer drift, busy
    /// message loops or a sleeping laptop cannot make the cycle run fast.
    /// </summary>
    public sealed class BreakEngine
    {
        private readonly Func<DateTime> _utcNow;
        private TimeSpan _workDuration;
        private TimeSpan _breakDuration;
        private Phase _phase;
        private DateTime _deadlineUtc;
        private bool _paused;
        private TimeSpan _pausedRemaining;

        public event Action<Phase> PhaseChanged;
        public event Action<bool> PausedChanged;

        public BreakEngine(TimeSpan workDuration, TimeSpan breakDuration)
            : this(workDuration, breakDuration, null)
        {
        }

        public BreakEngine(TimeSpan workDuration, TimeSpan breakDuration, Func<DateTime> utcNow)
        {
            ValidateDuration(workDuration, "workDuration");
            ValidateDuration(breakDuration, "breakDuration");
            _utcNow = utcNow ?? (delegate { return DateTime.UtcNow; });
            _workDuration = workDuration;
            _breakDuration = breakDuration;
            _phase = Phase.Working;
            _paused = false;
            _deadlineUtc = _utcNow() + _workDuration;
        }

        public Phase Phase
        {
            get { return _phase; }
        }

        public bool IsPaused
        {
            get { return _paused; }
        }

        public TimeSpan WorkDuration
        {
            get { return _workDuration; }
        }

        public TimeSpan BreakDuration
        {
            get { return _breakDuration; }
        }

        public TimeSpan Remaining
        {
            get
            {
                if (_paused)
                {
                    return _pausedRemaining > TimeSpan.Zero ? _pausedRemaining : TimeSpan.Zero;
                }
                TimeSpan left = _deadlineUtc - _utcNow();
                return left > TimeSpan.Zero ? left : TimeSpan.Zero;
            }
        }

        public TimeSpan CurrentPhaseDuration
        {
            get { return _phase == Phase.Working ? _workDuration : _breakDuration; }
        }

        public DateTime NextBreakLocalTime
        {
            get { return DateTime.Now + Remaining; }
        }

        /// <summary>
        /// Advances the state machine. At most one phase transition happens per
        /// call; after a long sleep the overlay appears immediately and then
        /// runs a complete break instead of trying to "catch up" missed breaks.
        /// </summary>
        public TickOutcome Tick()
        {
            if (_paused)
            {
                return TickOutcome.None;
            }
            DateTime now = _utcNow();
            if (now < _deadlineUtc)
            {
                return TickOutcome.None;
            }
            if (_phase == Phase.Working)
            {
                _phase = Phase.OnBreak;
                _deadlineUtc = now + _breakDuration;
                RaisePhaseChanged();
                return TickOutcome.BreakStarted;
            }
            _phase = Phase.Working;
            _deadlineUtc = now + _workDuration;
            RaisePhaseChanged();
            return TickOutcome.BreakEnded;
        }

        public bool Pause()
        {
            if (_phase != Phase.Working || _paused)
            {
                return false;
            }
            DateTime now = _utcNow();
            TimeSpan left = _deadlineUtc - now;
            _pausedRemaining = left > TimeSpan.Zero ? left : TimeSpan.Zero;
            _paused = true;
            RaisePausedChanged();
            return true;
        }

        public bool Resume()
        {
            if (!_paused)
            {
                return false;
            }
            _paused = false;
            _deadlineUtc = _utcNow() + _pausedRemaining;
            _pausedRemaining = TimeSpan.Zero;
            RaisePausedChanged();
            return true;
        }

        public bool TakeBreakNow()
        {
            if (_phase == Phase.OnBreak)
            {
                return false;
            }
            bool wasPaused = _paused;
            _paused = false;
            _pausedRemaining = TimeSpan.Zero;
            _phase = Phase.OnBreak;
            _deadlineUtc = _utcNow() + _breakDuration;
            if (wasPaused)
            {
                RaisePausedChanged();
            }
            RaisePhaseChanged();
            return true;
        }

        /// <summary>
        /// Postpones an active break: the overlay hides and work resumes for
        /// the supplied delay, after which a full break starts again.
        /// </summary>
        public bool Snooze(TimeSpan delay)
        {
            if (_phase != Phase.OnBreak)
            {
                return false;
            }
            if (delay <= TimeSpan.Zero)
            {
                throw new ArgumentOutOfRangeException("delay");
            }
            _phase = Phase.Working;
            _deadlineUtc = _utcNow() + delay;
            RaisePhaseChanged();
            return true;
        }

        public bool SkipBreak()
        {
            if (_phase != Phase.OnBreak)
            {
                return false;
            }
            _phase = Phase.Working;
            _deadlineUtc = _utcNow() + _workDuration;
            RaisePhaseChanged();
            return true;
        }

        public void ResetWork()
        {
            bool phaseChanged = _phase != Phase.Working;
            bool wasPaused = _paused;
            _phase = Phase.Working;
            _paused = false;
            _pausedRemaining = TimeSpan.Zero;
            _deadlineUtc = _utcNow() + _workDuration;
            if (wasPaused)
            {
                RaisePausedChanged();
            }
            if (phaseChanged)
            {
                RaisePhaseChanged();
            }
        }

        /// <summary>
        /// Applies new durations immediately. The current phase restarts with
        /// the new duration; a paused work countdown keeps its remaining time,
        /// capped to the new work duration.
        /// </summary>
        public void ApplyDurations(TimeSpan workDuration, TimeSpan breakDuration)
        {
            ValidateDuration(workDuration, "workDuration");
            ValidateDuration(breakDuration, "breakDuration");
            _workDuration = workDuration;
            _breakDuration = breakDuration;
            DateTime now = _utcNow();
            if (_paused)
            {
                if (_pausedRemaining > _workDuration)
                {
                    _pausedRemaining = _workDuration;
                }
            }
            else
            {
                _deadlineUtc = now + (_phase == Phase.Working ? _workDuration : _breakDuration);
            }
            RaisePhaseChanged();
        }

        private static void ValidateDuration(TimeSpan value, string paramName)
        {
            if (value <= TimeSpan.Zero)
            {
                throw new ArgumentOutOfRangeException(paramName, "Duration must be greater than zero.");
            }
            if (value > TimeSpan.FromHours(24))
            {
                throw new ArgumentOutOfRangeException(paramName, "Duration must not exceed 24 hours.");
            }
        }

        private void RaisePhaseChanged()
        {
            Action<Phase> handler = PhaseChanged;
            if (handler != null)
            {
                handler(_phase);
            }
        }

        private void RaisePausedChanged()
        {
            Action<bool> handler = PausedChanged;
            if (handler != null)
            {
                handler(_paused);
            }
        }
    }

    public static class BreakMath
    {
        /// <summary>Formats a remaining duration as mm:ss (or h:mm:ss past an hour).</summary>
        public static string Format(TimeSpan remaining)
        {
            if (remaining < TimeSpan.Zero)
            {
                remaining = TimeSpan.Zero;
            }
            long totalSeconds = (long)Math.Ceiling(remaining.TotalSeconds);
            long hours = totalSeconds / 3600;
            long minutes = (totalSeconds % 3600) / 60;
            long seconds = totalSeconds % 60;
            if (hours > 0)
            {
                return string.Format(CultureInfo.InvariantCulture, "{0}:{1:00}:{2:00}", hours, minutes, seconds);
            }
            return string.Format(CultureInfo.InvariantCulture, "{0:00}:{1:00}", minutes, seconds);
        }

        public static string FormatMinutes(TimeSpan duration)
        {
            if (duration < TimeSpan.Zero)
            {
                duration = TimeSpan.Zero;
            }
            if (duration.TotalSeconds < 60.0)
            {
                double seconds = duration.TotalSeconds;
                if (Math.Abs(seconds - Math.Round(seconds)) < 0.0001)
                {
                    return string.Format(CultureInfo.InvariantCulture, "{0:0} s", Math.Round(seconds));
                }
                return string.Format(CultureInfo.InvariantCulture, "{0:0.#} s", seconds);
            }
            double minutes = duration.TotalMinutes;
            if (Math.Abs(minutes - Math.Round(minutes)) < 0.0001)
            {
                return string.Format(CultureInfo.InvariantCulture, "{0:0} min", Math.Round(minutes));
            }
            return string.Format(CultureInfo.InvariantCulture, "{0:0.#} min", minutes);
        }
    }
}
