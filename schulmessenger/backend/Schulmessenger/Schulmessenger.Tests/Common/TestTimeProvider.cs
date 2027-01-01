namespace Schulmessenger.Tests.Common;

/// <summary>
/// Steuerbarer TimeProvider für deterministische Zeit- und Timer-Tests ohne echte Wartezeiten.
/// </summary>
public sealed class TestTimeProvider : TimeProvider
{
    private readonly Lock _lock = new();
    private readonly TimeZoneInfo _localTimeZone;
    private readonly List<TestTimer> _timers = [];
    private readonly List<TimeSpan> _recordedDelays = [];
    private readonly List<(int TargetCount, TaskCompletionSource Tcs)> _waiters = [];
    private DateTimeOffset _utcNow;

    public TestTimeProvider(DateTimeOffset utcNow, TimeZoneInfo? localTimeZone = null)
    {
        _utcNow = utcNow;
        _localTimeZone = localTimeZone ?? TimeZoneInfo.Utc;
    }

    public override TimeZoneInfo LocalTimeZone => _localTimeZone;

    public override DateTimeOffset GetUtcNow()
    {
        lock (_lock)
        {
            return _utcNow;
        }
    }

    public IReadOnlyList<TimeSpan> RecordedDelays
    {
        get
        {
            lock (_lock)
            {
                return _recordedDelays.ToList().AsReadOnly();
            }
        }
    }

    /// <summary>
    /// Setzt die simulierte UTC-Zeit direkt und löst alle bis dahin fälligen Timer-Callbacks aus.
    /// </summary>
    /// <param name="utcNow">Neue simulierte UTC-Zeit.</param>
    public void SetUtcNow(DateTimeOffset utcNow)
    {
        List<(TimerCallback Callback, object? State)> dueCallbacks = [];

        lock (_lock)
        {
            _utcNow = utcNow;
            CollectDueCallbacksLocked(dueCallbacks);
        }

        InvokeCallbacks(dueCallbacks);
    }

    /// <summary>
    /// Spult die simulierte Uhrzeit um eine positive Zeitspanne vor und führt fällige Timer aus.
    /// </summary>
    /// <param name="delta">Positive Zeitspanne zum Vorspulen.</param>
    /// <exception cref="ArgumentOutOfRangeException">Das Zeit-Delta ist negativ.</exception>
    public void Advance(TimeSpan delta)
    {
        if (delta < TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(delta), "Delta darf nicht negativ sein.");

        List<(TimerCallback Callback, object? State)> dueCallbacks = [];

        lock (_lock)
        {
            _utcNow = _utcNow.Add(delta);
            CollectDueCallbacksLocked(dueCallbacks);
        }

        InvokeCallbacks(dueCallbacks);
    }

    /// <summary>
    /// Wartet asynchron, bis die erwartete Anzahl Timer-Verzögerungen registriert wurde.
    /// </summary>
    /// <param name="expectedCount">Erwartete Anzahl geplanter Timer-Wartezeiten.</param>
    /// <param name="timeout">Optionales Zeitlimit bis zum Abbruch (Standard 5 Sekunden).</param>
    /// <returns>Task, der beim Erreichen der Timer-Anzahl abschließt.</returns>
    public Task WaitForTimerCountAsync(int expectedCount, TimeSpan? timeout = null)
    {
        Task waitTask;
        lock (_lock)
        {
            if (_recordedDelays.Count >= expectedCount)
                return Task.CompletedTask;

            var tcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            _waiters.Add((expectedCount, tcs));
            waitTask = tcs.Task;
        }

        var effectiveTimeout = timeout ?? TimeSpan.FromSeconds(5);
        return waitTask.WaitAsync(effectiveTimeout);
    }

    /// <summary>
    /// Erstellt einen steuerbaren Test-Timer und protokolliert geplante Wartezeiten.
    /// </summary>
    /// <param name="callback">Auszuführender Callback bei Fälligkeit.</param>
    /// <param name="state">Optionales Zustandsobjekt für den Callback.</param>
    /// <param name="dueTime">Wartezeit bis zur ersten Ausführung.</param>
    /// <param name="period">Wiederholungsintervall für periodische Timer.</param>
    /// <returns>Erstellter steuerbarer Test-Timer.</returns>
    /// <exception cref="ArgumentNullException">Der übergebene Callback ist null.</exception>
    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        ArgumentNullException.ThrowIfNull(callback);

        var timer = new TestTimer(this, callback, state);
        List<TaskCompletionSource> satisfiedWaiters = [];
        bool fireImmediately = false;

        lock (_lock)
        {
            _timers.Add(timer);
            ConfigureTimerLocked(timer, dueTime, period, out fireImmediately);

            if (dueTime > TimeSpan.Zero && dueTime != Timeout.InfiniteTimeSpan)
            {
                _recordedDelays.Add(dueTime);
                for (var i = _waiters.Count - 1; i >= 0; i--)
                {
                    if (_recordedDelays.Count >= _waiters[i].TargetCount)
                    {
                        satisfiedWaiters.Add(_waiters[i].Tcs);
                        _waiters.RemoveAt(i);
                    }
                }
            }
        }

        foreach (var waiter in satisfiedWaiters)
        {
            waiter.TrySetResult();
        }

        if (fireImmediately)
        {
            callback(state);
        }

        return timer;
    }

    private void ConfigureTimerLocked(TestTimer timer, TimeSpan dueTime, TimeSpan period, out bool fireImmediately)
    {
        fireImmediately = false;
        timer.Period = period;

        if (timer.IsDisposed || dueTime == Timeout.InfiniteTimeSpan)
        {
            timer.NextFireUtc = null;
            return;
        }

        if (dueTime <= TimeSpan.Zero)
        {
            fireImmediately = true;
            timer.NextFireUtc = period > TimeSpan.Zero && period != Timeout.InfiniteTimeSpan
                ? _utcNow.Add(period)
                : null;
            return;
        }

        timer.NextFireUtc = _utcNow.Add(dueTime);
    }

    private void CollectDueCallbacksLocked(List<(TimerCallback Callback, object? State)> dueCallbacks)
    {
        foreach (var timer in _timers)
        {
            if (timer.IsDisposed || timer.NextFireUtc is null || timer.NextFireUtc > _utcNow)
                continue;

            dueCallbacks.Add((timer.Callback, timer.State));

            if (timer.Period > TimeSpan.Zero && timer.Period != Timeout.InfiniteTimeSpan)
            {
                timer.NextFireUtc = timer.NextFireUtc.Value.Add(timer.Period);
            }
            else
            {
                timer.NextFireUtc = null;
            }
        }
    }

    private static void InvokeCallbacks(List<(TimerCallback Callback, object? State)> dueCallbacks)
    {
        foreach (var (callback, state) in dueCallbacks)
        {
            callback(state);
        }
    }

    private bool ChangeTimer(TestTimer timer, TimeSpan dueTime, TimeSpan period)
    {
        bool fireImmediately = false;
        lock (_lock)
        {
            if (timer.IsDisposed)
                return false;

            ConfigureTimerLocked(timer, dueTime, period, out fireImmediately);
        }

        if (fireImmediately)
        {
            timer.Callback(timer.State);
        }

        return true;
    }

    private void DisposeTimer(TestTimer timer)
    {
        lock (_lock)
        {
            timer.IsDisposed = true;
            timer.NextFireUtc = null;
            _timers.Remove(timer);
        }
    }

    private sealed class TestTimer(TestTimeProvider owner, TimerCallback callback, object? state) : ITimer
    {
        public TimerCallback Callback { get; } = callback;
        public object? State { get; } = state;
        public DateTimeOffset? NextFireUtc { get; set; }
        public TimeSpan Period { get; set; }
        public bool IsDisposed { get; set; }

        public bool Change(TimeSpan dueTime, TimeSpan period) => owner.ChangeTimer(this, dueTime, period);

        public void Dispose() => owner.DisposeTimer(this);

        public ValueTask DisposeAsync()
        {
            Dispose();
            return ValueTask.CompletedTask;
        }
    }
}