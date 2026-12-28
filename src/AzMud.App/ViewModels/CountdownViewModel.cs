using AzMud.App.Session;
using AzMud.Core.Scripting;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AzMud.App.ViewModels;

/// <summary>
/// One countdown timer: a row of a named window (its name, the time left and, under them, its buttons). Made in the Timers
/// editor or by <c>#COUNTDOWN</c>; the session ticks it (<see cref="Tick"/>) and runs its action when it is done.
/// </summary>
public sealed partial class CountdownViewModel : ViewModelBase
{
    /// <summary>The window a timer is shown in unless it names another.</summary>
    public const string DefaultWindow = "Timers";

    private readonly Func<DateTimeOffset> _now;
    private readonly Func<string, TimeSpan?> _resolve;
    private readonly Func<string, bool> _isTimeOfDay;
    private DateTimeOffset _endsAt;
    private TimeSpan _remaining;

    /// <param name="resolve">Reads a duration as it is written (which may name a variable).</param>
    /// <param name="isTimeOfDay">Whether it is a time of day (<c>5:30pm</c>) to count down to.</param>
    public CountdownViewModel(string name, string duration, string action, string window, Func<string, TimeSpan?> resolve, Func<string, bool> isTimeOfDay, Func<DateTimeOffset> now)
    {
        _now = now;
        _resolve = resolve;
        _isTimeOfDay = isTimeOfDay;
        Name = name;
        Duration = duration;
        Action = action;
        Window = window.Trim().Length > 0 ? window.Trim() : DefaultWindow;
        ShowFull();
    }

    [ObservableProperty] public partial string Name { get; set; }

    /// <summary>The duration as written: <c>60:00</c>, <c>60m</c>, <c>3600</c>, a time of day (<c>5:30pm</c>) or a variable (<c>@BuffTime</c>), read when it starts.</summary>
    [ObservableProperty] public partial string Duration { get; set; }

    /// <summary>The script that runs when it reaches zero.</summary>
    [ObservableProperty] public partial string Action { get; set; }

    /// <summary>The named window it is shown in.</summary>
    [ObservableProperty] public partial string Window { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsRunning), nameof(IsPaused), nameof(IsDone), nameof(StartTip))]
    [NotifyCanExecuteChangedFor(nameof(StartCommand), nameof(PauseCommand), nameof(StopCommand))]
    public partial CountdownState State { get; private set; }

    /// <summary>What the row shows: the time left, or Done.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TimeShape))]
    public partial string TimeText { get; private set; } = "";

    /// <summary>The time with every digit the same: the row keeps its size as the digits change, in any font.</summary>
    public string TimeShape => string.Concat(TimeText.Select(c => char.IsAsciiDigit(c) ? '0' : c));

    public bool IsRunning => State == CountdownState.Running;
    public bool IsPaused => State == CountdownState.Paused;
    public bool IsDone => State == CountdownState.Done;
    public string StartTip => IsPaused ? "Resume" : "Start";

    public TimeSpan Remaining => IsRunning ? Later(_endsAt - _now()) : _remaining;

    /// <summary>A button (or a script) changed the timer: the session keeps it, shows its window and ticks it.</summary>
    public event Action<CountdownViewModel>? Changed;

    /// <summary>The pencil: the session opens the editor on this timer.</summary>
    public event Action<CountdownViewModel>? EditRequested;

    /// <summary>The bin: the session removes the timer.</summary>
    public event Action<CountdownViewModel>? DeleteRequested;

    public CountdownInfo Info => new(Name, State, Remaining, Duration, Window);

    private static TimeSpan Later(TimeSpan time) => time > TimeSpan.Zero ? time : TimeSpan.Zero;

    /// <summary>Starts it from its full duration, or goes on from where it was paused (one that runs until a time of day catches up with the clock). False when the duration can't be read.</summary>
    public bool TryStart()
    {
        if (IsRunning) return true;
        if (IsPaused && _remaining > TimeSpan.Zero && !_isTimeOfDay(Duration)) RunFor(_remaining);
        else if (_resolve(Duration) is { } full) RunFor(full);
        else
        {
            TimeText = "?";
            return false;
        }
        Changed?.Invoke(this);
        return true;
    }

    [RelayCommand(CanExecute = nameof(CanStart))]
    private void Start() => TryStart();

    private bool CanStart => !IsRunning;

    [RelayCommand(CanExecute = nameof(IsRunning))]
    public void Pause()
    {
        if (!IsRunning) return;
        _remaining = Remaining;
        State = CountdownState.Paused;
        Show();
        Changed?.Invoke(this);
    }

    private bool CanStop => State != CountdownState.Stopped;

    /// <summary>Back to the full duration, not running. The completion action does not run.</summary>
    [RelayCommand(CanExecute = nameof(CanStop))]
    public void Stop()
    {
        ShowFull();
        Changed?.Invoke(this);
    }

    /// <summary>Back to the full duration: a running timer runs on from there, a paused one stays paused.</summary>
    [RelayCommand]
    public void Reset()
    {
        if (IsRunning && _resolve(Duration) is { } full) RunFor(full);
        else if (IsPaused && _resolve(Duration) is { } paused)
        {
            _remaining = paused;
            Show();
        }
        else ShowFull();
        Changed?.Invoke(this);
    }

    [RelayCommand]
    private void Edit() => EditRequested?.Invoke(this);

    [RelayCommand]
    private void Delete() => DeleteRequested?.Invoke(this);

    /// <summary>Starts it again from <paramref name="full"/>, whatever it was doing.</summary>
    public void Restart(TimeSpan full)
    {
        RunFor(full);
        Changed?.Invoke(this);
    }

    /// <summary>Sets the time left (<c>%countdown(name, seconds)</c>): a stopped or finished timer starts with it.</summary>
    public void SetRemaining(TimeSpan remaining)
    {
        if (IsPaused)
        {
            _remaining = Later(remaining);
            Show();
        }
        else RunFor(Later(remaining));
        Changed?.Invoke(this);
    }

    private void RunFor(TimeSpan time)
    {
        _endsAt = _now() + time;
        State = CountdownState.Running;
        Show();
    }

    /// <summary>Stopped, at its full duration (as far as that can be read yet).</summary>
    public void ShowFull()
    {
        // Until it starts, one that runs until a time of day shows that time.
        _remaining = _isTimeOfDay(Duration) ? TimeSpan.Zero : _resolve(Duration) ?? TimeSpan.Zero;
        State = CountdownState.Stopped;
        Show();
    }

    /// <summary>Brings the shown time up to date. True when it has just reached zero (the session then runs its action).</summary>
    public bool Tick()
    {
        if (!IsRunning) return false;
        if (Remaining > TimeSpan.Zero)
        {
            Show();
            return false;
        }
        Finish();
        return true;
    }

    private void Finish()
    {
        _remaining = TimeSpan.Zero;
        State = CountdownState.Done;
        Show();
    }

    private void Show() => TimeText = IsDone ? "Done"
        : State == CountdownState.Stopped && _remaining <= TimeSpan.Zero ? Duration // a time of day, or a variable without a value yet
        : CountdownDuration.Format(Remaining);

    public SavedCountdown Save() =>
        new(Name, Duration, Action, Window, State, IsRunning ? 0 : _remaining.TotalSeconds, IsRunning ? _endsAt : null);

    /// <summary>The state it was saved in. One that ran out while azMUD was closed is done (its action does not run late).</summary>
    public void Restore(SavedCountdown saved)
    {
        switch (saved.State)
        {
            case CountdownState.Running when saved.EndsAt is { } ends && ends > _now():
                _endsAt = ends;
                State = CountdownState.Running;
                Show();
                break;
            case CountdownState.Running or CountdownState.Done:
                Finish();
                break;
            case CountdownState.Paused when saved.RemainingSeconds is > 0 and < 32_000_000:
                _remaining = TimeSpan.FromSeconds(saved.RemainingSeconds);
                State = CountdownState.Paused;
                Show();
                break;
        }
    }
}
