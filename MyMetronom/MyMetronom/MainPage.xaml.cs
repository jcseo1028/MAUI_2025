using CommunityToolkit.Maui.Extensions;
using CommunityToolkit.Maui.Views;
using MyMetronom.Pages;
using MyMetronom.Services;
using MyMetronom.Utils;

namespace MyMetronom
{
    public partial class MainPage : ContentPage
    {
        private const string PrefBpm = "pref_bpm";
        private const string PrefSubdivision = "pref_subdivision";
        private const string PrefFlash = "pref_flash";
        private const string PrefAccumMs = "pref_accum_ms";
        private const string PrefLastDate = "pref_last_date";

        private readonly IMetronomeService _metronome;
        private readonly IRunStatsService _stats;
        private readonly IBeepService _beep;
        private bool _flash;
        private bool _flashEnabled;

        private DateTimeOffset? _sessionStartUtc;
        private long _accumulatedMs;

        private IDispatcherTimer? _countdownTimer;
        private DateTimeOffset? _timerEndUtc;
        private bool _timerStartedMetronome;
        private CancellationTokenSource? _alarmCts;

        public MainPage()
        {
            InitializeComponent();
            _metronome = ServiceHelper.GetRequiredService<IMetronomeService>();
            _stats = ServiceHelper.GetRequiredService<IRunStatsService>();
            _beep = ServiceHelper.GetRequiredService<IBeepService>();

            // restore
            var bpm = Preferences.Get(PrefBpm, _metronome.Bpm);
            _metronome.SetBpm(bpm);
            BpmSlider.Value = bpm;
            UpdateBpmLabel(bpm);

            var subIndex = Preferences.Get(PrefSubdivision, 0);
            SetSubdivisionByIndex(subIndex);

            _flashEnabled = Preferences.Get(PrefFlash, true);
            TickIndicator.IsVisible = _flashEnabled;

            // restore accumulated runtime
            _accumulatedMs = Preferences.Get(PrefAccumMs, 0L);
            UpdateRuntimeLabel();

            _metronome.Tick += OnTick;
        }

        private void SetSubdivisionByIndex(int index)
        {
            index = Math.Clamp(index, 0, 3);
            QuarterRadio.IsChecked = index == 0;
            EighthRadio.IsChecked = index == 1;
            TripletRadio.IsChecked = index == 2;
            SixteenthRadio.IsChecked = index == 3;

            var s = index switch
            {
                0 => Subdivision.Quarter,
                1 => Subdivision.Eighth,
                2 => Subdivision.Triplet,
                3 => Subdivision.Sixteenth,
                _ => Subdivision.Quarter
            };
            _metronome.SetSubdivision(s);
            Preferences.Set(PrefSubdivision, index);
        }

        private void UpdateRuntimeLabel()
        {
            var ts = TimeSpan.FromMilliseconds(_accumulatedMs + CurrentSessionMs());
            RuntimeLabel.Text = $"Run: {ts:hh\\:mm\\:ss}";
        }

        private long CurrentSessionMs()
            => _sessionStartUtc is null ? 0L : (long)(DateTimeOffset.UtcNow - _sessionStartUtc.Value).TotalMilliseconds;

        protected override void OnAppearing()
        {
            base.OnAppearing();
            Dispatcher.Dispatch(() =>
            {
                this.ForceLayout();
                this.InvalidateMeasure();
                var prev = TickIndicator.Opacity;
                TickIndicator.Opacity = prev + 0.001;
                TickIndicator.Opacity = prev;
                UpdateRuntimeLabel();
            });

            _ = LoadHeatmapAsync();
        }

        private async Task LoadHeatmapAsync()
        {
            try
            {
                var end = DateOnly.FromDateTime(DateTime.UtcNow.Date);
                var start = end.AddDays(-7 * 12 + 1); // ~12 weeks
                var data = await _stats.GetTotalsForRangeAsync(start, end);
                ActivityHeatmap.StartDate = start;
                ActivityHeatmap.EndDate = end;
                ActivityHeatmap.Data = data;
            }
            catch { }
        }

        private void OnBpmChanged(object sender, ValueChangedEventArgs e)
        {
            var bpm = (int)Math.Round(e.NewValue);
            _metronome.SetBpm(bpm);
            UpdateBpmLabel(bpm);
            Preferences.Set(PrefBpm, bpm);
        }

        private void UpdateBpmLabel(int bpm)
        {
            BpmLabel.Text = $"{bpm} BPM";
        }

        private async void OnStartStopClicked(object sender, EventArgs e)
        {
            if (_metronome.IsRunning)
            {
                // Stop: finalize session
                _metronome.Stop();
                StartStopButton.Text = "Start";
                TickIndicator.Opacity = 0.29;

                var end = DateTimeOffset.UtcNow;
                if (_sessionStartUtc is DateTimeOffset start)
                {
                    var durMs = (long)(end - start).TotalMilliseconds;
                    if (durMs > 0)
                    {
                        _accumulatedMs += durMs;
                        Preferences.Set(PrefAccumMs, _accumulatedMs);
                        // persist per-day splits
                        try { await _stats.AddAsync(start, end); } catch { }
                    }
                }
                _sessionStartUtc = null;
                UpdateRuntimeLabel();
                await LoadHeatmapAsync();
            }
            else
            {
                // Start: begin session
                var bpm = (int)Math.Round(BpmSlider.Value);
                _metronome.Start(bpm);
                StartStopButton.Text = "Stop";
                _sessionStartUtc = DateTimeOffset.UtcNow;
                UpdateRuntimeLabel();
            }
        }

        private void OnBpmUpClicked(object sender, EventArgs e)
        {
            var bpm = Math.Min(300, (int)Math.Round(BpmSlider.Value) + 1);
            BpmSlider.Value = bpm;
        }

        private void OnBpmDownClicked(object sender, EventArgs e)
        {
            var bpm = Math.Max(30, (int)Math.Round(BpmSlider.Value) - 1);
            BpmSlider.Value = bpm;
        }

        private void OnSubdivisionRadioCheckedChanged(object? sender, CheckedChangedEventArgs e)
        {
            if (sender is not RadioButton rb || !e.Value)
                return;

            int index = rb == QuarterRadio ? 0 : rb == EighthRadio ? 1 : rb == TripletRadio ? 2 : 3;
            SetSubdivisionByIndex(index);
        }

        private void OnTick(object? sender, EventArgs e)
        {
            if (_flashEnabled && TickIndicator.IsVisible)
            {
                MainThread.BeginInvokeOnMainThread(() =>
                {
                    _flash = !_flash;
                    TickIndicator.Opacity = _flash ? 0.24 : 0.34;
                });
            }

            // update runtime label live while running
            if (_sessionStartUtc is not null)
            {
                MainThread.BeginInvokeOnMainThread(UpdateRuntimeLabel);
            }
        }

        private void OnTimerPresetClicked(object sender, EventArgs e)
        {
            if (sender is not Button btn || btn.CommandParameter is not string paramStr ||
                !int.TryParse(paramStr, out var minutes))
                return;

            StartTimer(TimeSpan.FromMinutes(minutes));
        }

        private void StartTimer(TimeSpan duration)
        {
            // Cancel any previous alarm/timer state
            StopAlarmSound();
            _countdownTimer?.Stop();

            _timerEndUtc = DateTimeOffset.Now.Add(duration);
            TimerEndLabel.Text = $"\uc885\ub8cc \uc608\uc815: {_timerEndUtc.Value.LocalDateTime:HH:mm}";
            TimerCancelButton.IsEnabled = true;

            // Start metronome together with the timer at the currently selected BPM
            if (!_metronome.IsRunning)
            {
                var bpm = (int)Math.Round(BpmSlider.Value);
                _metronome.Start(bpm);
                StartStopButton.Text = "Stop";
                _sessionStartUtc = DateTimeOffset.UtcNow;
                _timerStartedMetronome = true;
            }
            else
            {
                _timerStartedMetronome = false;
            }

            _countdownTimer = Dispatcher.CreateTimer();
            _countdownTimer.Interval = TimeSpan.FromSeconds(1);
            _countdownTimer.Tick += OnCountdownTick;
            _countdownTimer.Start();

            UpdateCountdownLabel();
        }

        private void OnCountdownTick(object? sender, EventArgs e)
        {
            if (_timerEndUtc is null)
                return;

            var remaining = _timerEndUtc.Value - DateTimeOffset.Now;
            if (remaining <= TimeSpan.Zero)
            {
                TimerCountdownLabel.Text = "00:00";
                OnTimerElapsed();
                return;
            }

            UpdateCountdownLabel(remaining);
        }

        private void UpdateCountdownLabel(TimeSpan? remainingOverride = null)
        {
            var remaining = remainingOverride ?? (_timerEndUtc is DateTimeOffset end ? end - DateTimeOffset.Now : TimeSpan.Zero);
            if (remaining < TimeSpan.Zero) remaining = TimeSpan.Zero;
            TimerCountdownLabel.Text = remaining.TotalHours >= 1
                ? $"{(int)remaining.TotalHours:00}:{remaining.Minutes:00}:{remaining.Seconds:00}"
                : $"{remaining.Minutes:00}:{remaining.Seconds:00}";
        }

        private async void OnTimerElapsed()
        {
            _countdownTimer?.Stop();
            _countdownTimer = null;
            _timerEndUtc = null;
            TimerCancelButton.IsEnabled = false;
            TimerEndLabel.Text = string.Empty;

            // Stop metronome if the timer itself started it (or if still running)
            if (_metronome.IsRunning)
            {
                _metronome.Stop();
                StartStopButton.Text = "Start";
                TickIndicator.Opacity = 0.29;

                var end = DateTimeOffset.UtcNow;
                if (_sessionStartUtc is DateTimeOffset start)
                {
                    var durMs = (long)(end - start).TotalMilliseconds;
                    if (durMs > 0)
                    {
                        _accumulatedMs += durMs;
                        Preferences.Set(PrefAccumMs, _accumulatedMs);
                        try { await _stats.AddAsync(start, end); } catch { }
                    }
                }
                _sessionStartUtc = null;
                UpdateRuntimeLabel();
                await LoadHeatmapAsync();
            }
            _timerStartedMetronome = false;

            TriggerAlarm();
        }

        private void OnTimerCancelClicked(object sender, EventArgs e)
        {
            _countdownTimer?.Stop();
            _countdownTimer = null;
            _timerEndUtc = null;
            TimerCancelButton.IsEnabled = false;
            TimerEndLabel.Text = string.Empty;
            TimerCountdownLabel.Text = "00:00";

            if (_timerStartedMetronome && _metronome.IsRunning)
            {
                _metronome.Stop();
                StartStopButton.Text = "Start";
                TickIndicator.Opacity = 0.29;
                _sessionStartUtc = null;
                UpdateRuntimeLabel();
            }
            _timerStartedMetronome = false;
        }

        private void TriggerAlarm()
        {
            TimerStopAlarmButton.IsEnabled = true;

            try
            {
#if ANDROID || IOS
                Microsoft.Maui.Devices.Vibration.Default.Vibrate(TimeSpan.FromSeconds(1));
#endif
            }
            catch { }

            _alarmCts?.Cancel();
            _alarmCts = new CancellationTokenSource();
            var token = _alarmCts.Token;

            _ = Task.Run(async () =>
            {
                try
                {
                    while (!token.IsCancellationRequested)
                    {
                        _beep.Beep(200);
                        await Task.Delay(500, token);
                    }
                }
                catch (TaskCanceledException) { }
            }, token);
        }

        private void StopAlarmSound()
        {
            _alarmCts?.Cancel();
            _alarmCts = null;
            TimerStopAlarmButton.IsEnabled = false;
            try
            {
#if ANDROID || IOS
                Microsoft.Maui.Devices.Vibration.Default.Cancel();
#endif
            }
            catch { }
        }

        private void OnStopAlarmClicked(object sender, EventArgs e)
        {
            StopAlarmSound();
        }

        private async void OnActivityDaySelected(object? sender, DateOnly date)
        {
            try
            {
                var sessions = await _stats.GetSessionsForDateAsync(date);
                var popup = new SessionsPopup(date, sessions);
                await this.ShowPopupAsync(popup);
            }
            catch { }
        }

        private async void OnSettingsClicked(object sender, EventArgs e)
        {
            var popup = new SettingsPopup(initialFlashEnabled: _flashEnabled, onFlashChanged: val =>
            {
                _flashEnabled = val;
                TickIndicator.IsVisible = _flashEnabled;
                Preferences.Set(PrefFlash, _flashEnabled);
            });

            await this.ShowPopupAsync(popup);
        }
    }
}
