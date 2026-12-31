using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using BreakReminder;

namespace BreakReminder.Tests
{
    internal static class BreakCoreTests
    {
        private static int _passed;
        private static int _failed;
        private static readonly List<string> _failures = new List<string>();

        private static int Main()
        {
            Console.WriteLine("Break Reminder core tests");
            Console.WriteLine("Runtime: " + Environment.Version + " | OS: " + Environment.OSVersion.VersionString);
            Console.WriteLine();

            Run("Defaults are 57 minutes work and 17 minutes break", Defaults_Are57And17);
            Run("Settings normalization and validity boundaries", Settings_NormalizationAndBounds);
            Run("Engine starts in Working with full work remaining", Engine_StartsWorking);
            Run("Work phase ends at exactly 57 minutes", Engine_WorkPhaseEndsAtDeadline);
            Run("Break ends automatically after 17 minutes", Engine_BreakEndsAfterBreakDuration);
            Run("Three complete work/break cycles", Engine_ThreeFullCycles);
            Run("Long sleep does not fast-forward or stack breaks", Engine_LongSleep);
            Run("Snooze postpones an active break and keeps full break length", Engine_Snooze);
            Run("Snooze is ignored outside a break; invalid delay throws", Engine_SnoozeGuards);
            Run("Skip break restarts a full work interval", Engine_SkipBreak);
            Run("Take break now works from working and paused states", Engine_TakeBreakNow);
            Run("Pause freezes the countdown across a long gap", Engine_PauseResume);
            Run("Pause is ignored during a break", Engine_PauseDuringBreak);
            Run("Reset restarts work from break and paused states", Engine_ResetWork);
            Run("ApplyDurations restarts the current phase with new times", Engine_ApplyDurations);
            Run("Invalid durations are rejected", Engine_InvalidDurations);
            Run("Events fire once per transition", Engine_Events);
            Run("Remaining never goes negative", Engine_RemainingClamped);
            Run("Countdown formatting", Formatting);
            Run("SettingsStore round-trip and atomic overwrite", SettingsStore_RoundTrip);
            Run("SettingsStore missing file returns defaults", SettingsStore_MissingFile);
            Run("SettingsStore parses comments, casing, whitespace and BOM", SettingsStore_Parsing);
            Run("SettingsStore rejects invalid values safely", SettingsStore_InvalidValues);
            Run("SettingsStore normalizes values on save", SettingsStore_SaveNormalizes);
            Run("SettingsStore path helpers are portable and per-user", SettingsStore_PathHelpers);

            Console.WriteLine();
            Console.WriteLine("Passed: " + _passed.ToString(CultureInfo.InvariantCulture) + " / " + (_passed + _failed).ToString(CultureInfo.InvariantCulture));
            if (_failed > 0)
            {
                Console.WriteLine("FAILED:");
                for (int i = 0; i < _failures.Count; i++)
                {
                    Console.WriteLine("  - " + _failures[i]);
                }
                return 1;
            }
            Console.WriteLine("ALL TESTS PASSED");
            return 0;
        }

        private sealed class FakeClock
        {
            public DateTime Now;
            public FakeClock()
            {
                Now = new DateTime(2026, 1, 15, 9, 0, 0, DateTimeKind.Utc);
            }
            public DateTime GetUtcNow()
            {
                return Now;
            }
            public void Advance(TimeSpan delta)
            {
                Now = Now + delta;
            }
            public void AdvanceSeconds(double seconds)
            {
                Now = Now.AddSeconds(seconds);
            }
            public void AdvanceMinutes(double minutes)
            {
                Now = Now.AddMinutes(minutes);
            }
        }

        private static void Run(string name, Action test)
        {
            try
            {
                test();
                _passed++;
                Console.WriteLine("PASS  " + name);
            }
            catch (Exception ex)
            {
                _failed++;
                _failures.Add(name + " -> " + ex.Message);
                Console.WriteLine("FAIL  " + name + " -> " + ex.Message);
            }
        }

        private static void AssertTrue(bool condition, string message)
        {
            if (!condition)
            {
                throw new Exception(message);
            }
        }

        private static void AssertFalse(bool condition, string message)
        {
            AssertTrue(!condition, message);
        }

        private static void AssertEqual<T>(T expected, T actual, string message)
        {
            if (!EqualityComparer<T>.Default.Equals(expected, actual))
            {
                throw new Exception(message + " (expected=" + expected + ", actual=" + actual + ")");
            }
        }

        private static BreakEngine NewEngine(FakeClock clock)
        {
            return new BreakEngine(TimeSpan.FromMinutes(57), TimeSpan.FromMinutes(17), clock.GetUtcNow);
        }

        private static void StartBreak(FakeClock clock, BreakEngine engine, double workMinutes)
        {
            clock.AdvanceMinutes(workMinutes);
            TickOutcome outcome = engine.Tick();
            AssertEqual(TickOutcome.BreakStarted, outcome, "expected break to start");
            AssertEqual(Phase.OnBreak, engine.Phase, "phase should be OnBreak");
        }

        private static void Defaults_Are57And17()
        {
            AppSettings a = new AppSettings();
            AssertEqual(57, a.WorkMinutes, "default work");
            AssertEqual(17, a.BreakMinutes, "default break");
            AssertEqual(57, AppSettings.DefaultWorkMinutes, "constant work");
            AssertEqual(17, AppSettings.DefaultBreakMinutes, "constant break");
            AssertEqual(TimeSpan.FromMinutes(57), a.WorkDuration, "work duration");
            AssertEqual(TimeSpan.FromMinutes(17), a.BreakDuration, "break duration");
            AssertTrue(AppSettings.Defaults().IsValid(), "defaults valid");
        }

        private static void Settings_NormalizationAndBounds()
        {
            AppSettings a = new AppSettings(0, 0).Normalized();
            AssertEqual(57, a.WorkMinutes, "zero work -> default");
            AssertEqual(17, a.BreakMinutes, "zero break -> default");
            a = new AppSettings(999, -1).Normalized();
            AssertEqual(57, a.WorkMinutes, "too large work -> default");
            AssertEqual(17, a.BreakMinutes, "negative break -> default");
            a = new AppSettings(60, 0).Normalized();
            AssertEqual(60, a.WorkMinutes, "valid work kept");
            AssertEqual(17, a.BreakMinutes, "invalid break defaulted");
            AssertTrue(new AppSettings(1, 1).IsValid(), "minimum boundaries valid");
            AssertTrue(new AppSettings(480, 240).IsValid(), "maximum boundaries valid");
            AssertFalse(new AppSettings(481, 240).IsValid(), "work above max invalid");
            AssertFalse(new AppSettings(480, 241).IsValid(), "break above max invalid");
            AssertFalse(new AppSettings(0, 17).IsValid(), "work below min invalid");
        }

        private static void Engine_StartsWorking()
        {
            FakeClock clock = new FakeClock();
            BreakEngine e = NewEngine(clock);
            AssertEqual(Phase.Working, e.Phase, "initial phase");
            AssertFalse(e.IsPaused, "initial paused");
            AssertEqual(TimeSpan.FromMinutes(57), e.Remaining, "initial remaining");
            AssertEqual(TimeSpan.FromMinutes(57), e.CurrentPhaseDuration, "initial phase duration");
            AssertEqual(TickOutcome.None, e.Tick(), "tick at t=0");
        }

        private static void Engine_WorkPhaseEndsAtDeadline()
        {
            FakeClock clock = new FakeClock();
            BreakEngine e = NewEngine(clock);
            clock.AdvanceMinutes(56);
            clock.AdvanceSeconds(59);
            AssertEqual(TickOutcome.None, e.Tick(), "still working 1 second before deadline");
            AssertEqual(Phase.Working, e.Phase, "phase before deadline");
            AssertEqual(TimeSpan.FromSeconds(1), e.Remaining, "one second remaining");
            clock.AdvanceSeconds(0.5);
            AssertEqual("00:01", BreakMath.Format(e.Remaining), "ceiling display at half second");
            clock.AdvanceSeconds(0.5);
            AssertEqual(TickOutcome.BreakStarted, e.Tick(), "break starts at deadline");
            AssertEqual(Phase.OnBreak, e.Phase, "phase after deadline");
            AssertEqual(TimeSpan.FromMinutes(17), e.Remaining, "full break remaining");
            AssertEqual(TickOutcome.None, e.Tick(), "synchronous second tick does nothing");
        }

        private static void Engine_BreakEndsAfterBreakDuration()
        {
            FakeClock clock = new FakeClock();
            BreakEngine e = NewEngine(clock);
            StartBreak(clock, e, 57);
            clock.AdvanceMinutes(16);
            clock.AdvanceSeconds(59.5);
            AssertEqual(TickOutcome.None, e.Tick(), "still on break just before end");
            AssertEqual(Phase.OnBreak, e.Phase, "still OnBreak");
            clock.AdvanceSeconds(0.5);
            AssertEqual(TickOutcome.BreakEnded, e.Tick(), "break ends at deadline");
            AssertEqual(Phase.Working, e.Phase, "phase after break");
            AssertEqual(TimeSpan.FromMinutes(57), e.Remaining, "full work remaining after break");
        }

        private static void Engine_ThreeFullCycles()
        {
            FakeClock clock = new FakeClock();
            BreakEngine e = NewEngine(clock);
            for (int i = 0; i < 3; i++)
            {
                clock.AdvanceMinutes(57);
                AssertEqual(TickOutcome.BreakStarted, e.Tick(), "cycle " + i + " break start");
                AssertEqual(TimeSpan.FromMinutes(17), e.Remaining, "cycle " + i + " break remaining");
                clock.AdvanceMinutes(17);
                AssertEqual(TickOutcome.BreakEnded, e.Tick(), "cycle " + i + " break end");
                AssertEqual(TimeSpan.FromMinutes(57), e.Remaining, "cycle " + i + " work remaining");
            }
        }

        private static void Engine_LongSleep()
        {
            FakeClock clock = new FakeClock();
            BreakEngine e = NewEngine(clock);
            clock.Advance(TimeSpan.FromHours(5));
            AssertEqual(TimeSpan.Zero, e.Remaining, "overdue remaining clamps to zero");
            AssertEqual(TickOutcome.BreakStarted, e.Tick(), "first tick after sleep starts one break");
            AssertEqual(TimeSpan.FromMinutes(17), e.Remaining, "break is full length, not catch-up");
            clock.AdvanceMinutes(17);
            AssertEqual(TickOutcome.BreakEnded, e.Tick(), "break ends normally");
            AssertEqual(TimeSpan.FromMinutes(57), e.Remaining, "work restarts full length");
        }

        private static void Engine_Snooze()
        {
            FakeClock clock = new FakeClock();
            BreakEngine e = NewEngine(clock);
            StartBreak(clock, e, 57);
            clock.AdvanceMinutes(1);
            AssertTrue(e.Snooze(TimeSpan.FromMinutes(5)), "snooze accepted during break");
            AssertEqual(Phase.Working, e.Phase, "working after snooze");
            AssertEqual(TimeSpan.FromMinutes(5), e.Remaining, "snooze remaining");
            clock.AdvanceMinutes(4);
            clock.AdvanceSeconds(59);
            AssertEqual(TickOutcome.None, e.Tick(), "still snoozed before delay");
            clock.AdvanceSeconds(1);
            AssertEqual(TickOutcome.BreakStarted, e.Tick(), "break returns after snooze");
            AssertEqual(TimeSpan.FromMinutes(17), e.Remaining, "full break after snooze");
        }

        private static void Engine_SnoozeGuards()
        {
            FakeClock clock = new FakeClock();
            BreakEngine e = NewEngine(clock);
            AssertFalse(e.Snooze(TimeSpan.FromMinutes(5)), "cannot snooze while working");
            StartBreak(clock, e, 57);
            bool threw = false;
            try
            {
                e.Snooze(TimeSpan.Zero);
            }
            catch (ArgumentOutOfRangeException)
            {
                threw = true;
            }
            AssertTrue(threw, "zero snooze should throw");
            threw = false;
            try
            {
                e.Snooze(TimeSpan.FromSeconds(-1));
            }
            catch (ArgumentOutOfRangeException)
            {
                threw = true;
            }
            AssertTrue(threw, "negative snooze should throw");
            AssertEqual(Phase.OnBreak, e.Phase, "phase unchanged after rejected snooze");
        }

        private static void Engine_SkipBreak()
        {
            FakeClock clock = new FakeClock();
            BreakEngine e = NewEngine(clock);
            AssertFalse(e.SkipBreak(), "cannot skip while working");
            StartBreak(clock, e, 57);
            clock.AdvanceMinutes(3);
            AssertTrue(e.SkipBreak(), "skip accepted during break");
            AssertEqual(Phase.Working, e.Phase, "working after skip");
            AssertEqual(TimeSpan.FromMinutes(57), e.Remaining, "full work after skip");
            clock.AdvanceMinutes(56);
            clock.AdvanceSeconds(59);
            AssertEqual(TickOutcome.None, e.Tick(), "work restarts from skip time");
            clock.AdvanceSeconds(1);
            AssertEqual(TickOutcome.BreakStarted, e.Tick(), "next break at full work interval");
        }

        private static void Engine_TakeBreakNow()
        {
            FakeClock clock = new FakeClock();
            BreakEngine e = NewEngine(clock);
            clock.AdvanceMinutes(10);
            AssertTrue(e.TakeBreakNow(), "take break from working");
            AssertEqual(Phase.OnBreak, e.Phase, "on break immediately");
            AssertEqual(TimeSpan.FromMinutes(17), e.Remaining, "full break length");
            AssertFalse(e.TakeBreakNow(), "already on break");
            AssertEqual(TimeSpan.FromMinutes(17), e.Remaining, "existing break not restarted");
            clock.AdvanceMinutes(17);
            AssertEqual(TickOutcome.BreakEnded, e.Tick(), "break ends");
            clock.AdvanceMinutes(5);
            AssertTrue(e.Pause(), "pause");
            int pausedEvents = 0;
            e.PausedChanged += delegate(bool p) { if (!p) pausedEvents++; };
            AssertTrue(e.TakeBreakNow(), "take break from paused");
            AssertFalse(e.IsPaused, "take break unpauses");
            AssertEqual(Phase.OnBreak, e.Phase, "on break from paused");
            AssertEqual(1, pausedEvents, "unpause event fired");
        }

        private static void Engine_PauseResume()
        {
            FakeClock clock = new FakeClock();
            BreakEngine e = NewEngine(clock);
            clock.AdvanceMinutes(10);
            AssertTrue(e.Pause(), "pause accepted");
            AssertTrue(e.IsPaused, "is paused");
            AssertFalse(e.Pause(), "double pause rejected");
            AssertEqual(TimeSpan.FromMinutes(47), e.Remaining, "remaining frozen at pause");
            clock.Advance(TimeSpan.FromHours(2));
            AssertEqual(TickOutcome.None, e.Tick(), "paused tick does not transition");
            AssertEqual(TimeSpan.FromMinutes(47), e.Remaining, "remaining still frozen");
            AssertTrue(e.Resume(), "resume accepted");
            AssertFalse(e.IsPaused, "not paused after resume");
            AssertFalse(e.Resume(), "double resume rejected");
            AssertEqual(TimeSpan.FromMinutes(47), e.Remaining, "remaining preserved after resume");
            clock.AdvanceMinutes(46);
            clock.AdvanceSeconds(59);
            AssertEqual(TickOutcome.None, e.Tick(), "still working one second before resumed deadline");
            clock.AdvanceSeconds(1);
            AssertEqual(TickOutcome.BreakStarted, e.Tick(), "break starts after resumed interval");
        }

        private static void Engine_PauseDuringBreak()
        {
            FakeClock clock = new FakeClock();
            BreakEngine e = NewEngine(clock);
            StartBreak(clock, e, 57);
            AssertFalse(e.Pause(), "pause rejected during break");
            AssertFalse(e.IsPaused, "not paused");
            AssertEqual(Phase.OnBreak, e.Phase, "still on break");
        }

        private static void Engine_ResetWork()
        {
            FakeClock clock = new FakeClock();
            BreakEngine e = NewEngine(clock);
            StartBreak(clock, e, 57);
            clock.AdvanceMinutes(4);
            int pausedEvents = 0;
            e.PausedChanged += delegate(bool p) { if (!p) pausedEvents++; };
            e.ResetWork();
            AssertEqual(Phase.Working, e.Phase, "reset closes break");
            AssertEqual(TimeSpan.FromMinutes(57), e.Remaining, "reset restarts work");
            AssertEqual(0, pausedEvents, "no pause event when not paused");

            clock.AdvanceMinutes(5);
            AssertTrue(e.Pause(), "pause for reset test");
            int unpauseEvents = 0;
            e.PausedChanged += delegate(bool p) { if (!p) unpauseEvents++; };
            e.ResetWork();
            AssertFalse(e.IsPaused, "reset clears pause");
            AssertEqual(TimeSpan.FromMinutes(57), e.Remaining, "reset after pause uses full work");
            AssertEqual(1, unpauseEvents, "unpause event on reset from pause");
        }

        private static void Engine_ApplyDurations()
        {
            FakeClock clock = new FakeClock();
            BreakEngine e = NewEngine(clock);
            clock.AdvanceMinutes(10);
            e.ApplyDurations(TimeSpan.FromMinutes(60), TimeSpan.FromMinutes(20));
            AssertEqual(TimeSpan.FromMinutes(60), e.WorkDuration, "work duration updated");
            AssertEqual(TimeSpan.FromMinutes(20), e.BreakDuration, "break duration updated");
            AssertEqual(Phase.Working, e.Phase, "still working");
            AssertEqual(TimeSpan.FromMinutes(60), e.Remaining, "current work phase restarts with new duration");
            clock.AdvanceMinutes(60);
            AssertEqual(TickOutcome.BreakStarted, e.Tick(), "new work duration honored");
            AssertEqual(TimeSpan.FromMinutes(20), e.Remaining, "new break duration honored");
            clock.AdvanceMinutes(5);
            e.ApplyDurations(TimeSpan.FromMinutes(50), TimeSpan.FromMinutes(10));
            AssertEqual(Phase.OnBreak, e.Phase, "break continues after settings change");
            AssertEqual(TimeSpan.FromMinutes(10), e.Remaining, "break phase restarts with new break duration");
            clock.AdvanceMinutes(10);
            AssertEqual(TickOutcome.BreakEnded, e.Tick(), "shortened break ends at new deadline");
            AssertEqual(TimeSpan.FromMinutes(50), e.Remaining, "new work starts");

            clock.AdvanceMinutes(20);
            AssertTrue(e.Pause(), "pause before settings change");
            AssertEqual(TimeSpan.FromMinutes(30), e.Remaining, "paused remaining");
            e.ApplyDurations(TimeSpan.FromMinutes(30), TimeSpan.FromMinutes(10));
            AssertTrue(e.IsPaused, "still paused after settings change");
            AssertEqual(TimeSpan.FromMinutes(30), e.Remaining, "paused remaining capped to new work");
            AssertTrue(e.Resume(), "resume after settings change");
            AssertEqual(TimeSpan.FromMinutes(30), e.Remaining, "resumed with capped remaining");
        }

        private static void Engine_InvalidDurations()
        {
            FakeClock clock = new FakeClock();
            AssertThrows(delegate { new BreakEngine(TimeSpan.Zero, TimeSpan.FromMinutes(17), clock.GetUtcNow); }, "zero work");
            AssertThrows(delegate { new BreakEngine(TimeSpan.FromMinutes(57), TimeSpan.Zero, clock.GetUtcNow); }, "zero break");
            AssertThrows(delegate { new BreakEngine(TimeSpan.FromSeconds(-1), TimeSpan.FromMinutes(17), clock.GetUtcNow); }, "negative work");
            AssertThrows(delegate { new BreakEngine(TimeSpan.FromHours(25), TimeSpan.FromMinutes(17), clock.GetUtcNow); }, "work over 24h");
            BreakEngine e = NewEngine(clock);
            AssertThrows(delegate { e.ApplyDurations(TimeSpan.Zero, TimeSpan.FromMinutes(17)); }, "apply zero");
            AssertThrows(delegate { e.ApplyDurations(TimeSpan.FromMinutes(57), TimeSpan.FromMinutes(-5)); }, "apply negative");
        }

        private static void AssertThrows(Action action, string message)
        {
            bool threw = false;
            try
            {
                action();
            }
            catch (ArgumentOutOfRangeException)
            {
                threw = true;
            }
            AssertTrue(threw, message + " should throw ArgumentOutOfRangeException");
        }

        private static void Engine_Events()
        {
            FakeClock clock = new FakeClock();
            BreakEngine e = NewEngine(clock);
            List<Phase> phases = new List<Phase>();
            List<bool> pauses = new List<bool>();
            e.PhaseChanged += delegate(Phase p) { phases.Add(p); };
            e.PausedChanged += delegate(bool p) { pauses.Add(p); };
            StartBreak(clock, e, 57);
            clock.AdvanceMinutes(17);
            e.Tick();
            AssertEqual(2, phases.Count, "two phase events for cycle");
            AssertEqual(Phase.OnBreak, phases[0], "first event OnBreak");
            AssertEqual(Phase.Working, phases[1], "second event Working");
            AssertEqual(0, pauses.Count, "no pause events");
            e.Pause();
            e.Resume();
            AssertEqual(2, pauses.Count, "two pause events");
            AssertTrue(pauses[0], "first pause true");
            AssertFalse(pauses[1], "second pause false");
            int before = phases.Count;
            e.ApplyDurations(TimeSpan.FromMinutes(57), TimeSpan.FromMinutes(17));
            AssertEqual(before + 1, phases.Count, "settings apply emits phase event for UI refresh");
        }

        private static void Engine_RemainingClamped()
        {
            FakeClock clock = new FakeClock();
            BreakEngine e = NewEngine(clock);
            clock.Advance(TimeSpan.FromDays(2));
            AssertEqual(TimeSpan.Zero, e.Remaining, "remaining clamped");
            AssertEqual("00:00", BreakMath.Format(e.Remaining), "format zero");
        }

        private static void Formatting()
        {
            AssertEqual("17:00", BreakMath.Format(TimeSpan.FromMinutes(17)), "17 minutes");
            AssertEqual("57:00", BreakMath.Format(TimeSpan.FromMinutes(57)), "57 minutes");
            AssertEqual("00:05", BreakMath.Format(TimeSpan.FromSeconds(5)), "5 seconds");
            AssertEqual("00:00", BreakMath.Format(TimeSpan.Zero), "zero");
            AssertEqual("00:00", BreakMath.Format(TimeSpan.FromSeconds(-3)), "negative");
            AssertEqual("00:01", BreakMath.Format(TimeSpan.FromMilliseconds(100)), "sub-second rounds up");
            AssertEqual("01:00", BreakMath.Format(TimeSpan.FromSeconds(59.1)), "ceiling to 60s");
            AssertEqual("1:00:00", BreakMath.Format(TimeSpan.FromHours(1)), "one hour");
            AssertEqual("1:02:03", BreakMath.Format(new TimeSpan(1, 2, 3)), "hours minutes seconds");
            AssertEqual("57 min", BreakMath.FormatMinutes(TimeSpan.FromMinutes(57)), "format minutes integer");
            AssertEqual("17.5 min", BreakMath.FormatMinutes(TimeSpan.FromMinutes(17.5)), "format minutes fraction");
            AssertEqual("2 s", BreakMath.FormatMinutes(TimeSpan.FromSeconds(2)), "format sub-minute seconds");
        }

        private static string NewTempDir()
        {
            string dir = Path.Combine(Path.GetTempPath(), "breakreminder-tests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            return dir;
        }

        private static void DeleteDir(string dir)
        {
            try
            {
                if (Directory.Exists(dir)) Directory.Delete(dir, true);
            }
            catch
            {
            }
        }

        private static void SettingsStore_RoundTrip()
        {
            string dir = NewTempDir();
            try
            {
                string path = Path.Combine(dir, "BreakReminder.settings.ini");
                SettingsStore.Save(new AppSettings(60, 20), path);
                AssertTrue(File.Exists(path), "settings file created");
                AppSettings loaded = SettingsStore.Load(path);
                AssertEqual(60, loaded.WorkMinutes, "work loaded");
                AssertEqual(20, loaded.BreakMinutes, "break loaded");
                byte[] bytes = File.ReadAllBytes(path);
                AssertTrue(bytes.Length > 0 && bytes[0] != 0xEF, "saved without UTF-8 BOM");

                SettingsStore.Save(new AppSettings(45, 15), path);
                loaded = SettingsStore.Load(path);
                AssertEqual(45, loaded.WorkMinutes, "overwritten work");
                AssertEqual(15, loaded.BreakMinutes, "overwritten break");
                string[] leftovers = Directory.GetFiles(dir, "*.tmp-*");
                AssertEqual(0, leftovers.Length, "no temp files left behind");
            }
            finally
            {
                DeleteDir(dir);
            }
        }

        private static void SettingsStore_MissingFile()
        {
            string dir = NewTempDir();
            try
            {
                AppSettings loaded = SettingsStore.Load(Path.Combine(dir, "does-not-exist.ini"));
                AssertEqual(57, loaded.WorkMinutes, "missing file work default");
                AssertEqual(17, loaded.BreakMinutes, "missing file break default");
                AssertEqual(57, SettingsStore.Load((string)null).WorkMinutes, "null path defaults");
            }
            finally
            {
                DeleteDir(dir);
            }
        }

        private static void SettingsStore_Parsing()
        {
            string dir = NewTempDir();
            try
            {
                string path = Path.Combine(dir, "custom.ini");
                string content = "\uFEFF# comment\r\n; another comment\r\n WORK_MINUTES = 60 \r\nbreak_minutes=20\r\nunknown=123\r\nnoequals\r\n";
                File.WriteAllText(path, content, new UTF8Encoding(true));
                AppSettings loaded = SettingsStore.Load(path);
                AssertEqual(60, loaded.WorkMinutes, "work parsed case-insensitively");
                AssertEqual(20, loaded.BreakMinutes, "break parsed");
            }
            finally
            {
                DeleteDir(dir);
            }
        }

        private static void SettingsStore_InvalidValues()
        {
            string dir = NewTempDir();
            try
            {
                string path = Path.Combine(dir, "invalid.ini");
                File.WriteAllText(path, "work_minutes=0\r\nbreak_minutes=999\r\n", Encoding.UTF8);
                AppSettings loaded = SettingsStore.Load(path);
                AssertEqual(57, loaded.WorkMinutes, "invalid work defaulted");
                AssertEqual(17, loaded.BreakMinutes, "invalid break defaulted");

                File.WriteAllText(path, "work_minutes=75\r\nbreak_minutes=abc\r\n", Encoding.UTF8);
                loaded = SettingsStore.Load(path);
                AssertEqual(75, loaded.WorkMinutes, "valid work kept");
                AssertEqual(17, loaded.BreakMinutes, "non-numeric break defaulted");

                File.WriteAllText(path, "work_minutes=480\r\nbreak_minutes=240\r\n", Encoding.UTF8);
                loaded = SettingsStore.Load(path);
                AssertEqual(480, loaded.WorkMinutes, "max work kept");
                AssertEqual(240, loaded.BreakMinutes, "max break kept");
            }
            finally
            {
                DeleteDir(dir);
            }
        }

        private static void SettingsStore_SaveNormalizes()
        {
            string dir = NewTempDir();
            try
            {
                string path = Path.Combine(dir, "normalize.ini");
                SettingsStore.Save(new AppSettings(999, 0), path);
                AppSettings loaded = SettingsStore.Load(path);
                AssertEqual(57, loaded.WorkMinutes, "out-of-range work normalized on save");
                AssertEqual(17, loaded.BreakMinutes, "out-of-range break normalized on save");
            }
            finally
            {
                DeleteDir(dir);
            }
        }

        private static void SettingsStore_PathHelpers()
        {
            string portable = SettingsStore.PortablePath();
            string fallback = SettingsStore.FallbackPath();
            AssertTrue(portable.EndsWith(SettingsStore.FileName, StringComparison.OrdinalIgnoreCase), "portable path filename");
            AssertTrue(fallback.EndsWith("settings.ini", StringComparison.OrdinalIgnoreCase), "fallback path filename");
            AssertTrue(fallback.IndexOf("LinuxSME", StringComparison.OrdinalIgnoreCase) >= 0, "fallback under LinuxSME");
            string active = SettingsStore.ResolveActivePath();
            AssertTrue(!string.IsNullOrEmpty(active), "active path resolved");
        }
    }
}
