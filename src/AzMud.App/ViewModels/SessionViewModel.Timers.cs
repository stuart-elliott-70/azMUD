using System.Collections.ObjectModel;
using System.Text.Json;
using AzMud.App.Docking;
using AzMud.App.Services;
using AzMud.App.Session;
using AzMud.Core.Model;
using AzMud.Core.Scripting;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.Input;

namespace AzMud.App.ViewModels;

/// <summary>
/// The session's countdown timers: made with the toolbar's Timers button or <c>#COUNTDOWN</c>, shown at the top of the
/// named window each one names (its own window "Timers" by default, a dock tool like any other), and kept in the session's
/// folder (<see cref="CountdownStore"/>).
/// </summary>
public sealed partial class SessionViewModel
{
    private DispatcherTimer? _countdownTimer;
    private TimersViewModel? _timersEditor;

    /// <summary>Tests: the clock the timers run by.</summary>
    internal Func<DateTimeOffset> CountdownClock { get; set; } = () => DateTimeOffset.UtcNow;

    /// <summary>Tests: the time zone a time of day is read in.</summary>
    internal TimeZoneInfo CountdownZone { get; set; } = TimeZoneInfo.Local;

    /// <summary>The session's timers, in the order they were made.</summary>
    public ObservableCollection<CountdownViewModel> Countdowns { get; } = [];

    public CountdownViewModel? FindCountdown(string name) =>
        Countdowns.FirstOrDefault(t => string.Equals(t.Name, name.Trim(), StringComparison.OrdinalIgnoreCase));

    /// <summary>The toolbar's Timers button (and Tools › Timers…): the timers editor.</summary>
    [RelayCommand]
    private void ShowTimers() => EditTimer(null);

    internal void EditTimer(CountdownViewModel? timer)
    {
        if (_session is null)
        {
            LocalLine("Timers: open a session first (File › Open Session…).", error: true);
            return;
        }
        if (_timersEditor is null)
        {
            var editor = _timersEditor = new TimersViewModel(this);
            editor.Closed += (_, _) => { if (ReferenceEquals(_timersEditor, editor)) _timersEditor = null; };
        }
        if (timer is not null) _timersEditor.Selected = timer;
        Shell.Windows.ShowTimers(_timersEditor);
    }

    /// <summary>Adds a timer (stopped) and shows it in its window.</summary>
    internal CountdownViewModel AddCountdown(string name, string duration, string action, string window)
    {
        var timer = CreateCountdown(name.Trim(), duration.Trim(), action, window);
        Countdowns.Add(timer);
        PlaceCountdown(timer);
        SaveCountdowns();
        return timer;
    }

    private CountdownViewModel CreateCountdown(string name, string duration, string action, string window)
    {
        var timer = new CountdownViewModel(name, duration, action, window, ReadDuration, IsTimeOfDay, () => CountdownClock());
        timer.Changed += OnCountdownChanged;
        timer.EditRequested += EditTimer;
        timer.DeleteRequested += RemoveCountdown;
        return timer;
    }

    /// <summary>A duration as written, with its variables and functions expanded, or the time until a time of day; null when it is neither.</summary>
    internal TimeSpan? ReadDuration(string text)
    {
        var value = ExpandCaption(text);
        if (CountdownDuration.TryParseTimeOfDay(value, out var time)) return CountdownDuration.Until(time, CountdownClock(), CountdownZone);
        return CountdownDuration.TryParse(value, out var duration) ? duration : null;
    }

    /// <summary>The text (its variables expanded) is a time of day, not a duration.</summary>
    internal bool IsTimeOfDay(string text) => CountdownDuration.TryParseTimeOfDay(ExpandCaption(text), out _);

    internal void RemoveCountdown(CountdownViewModel timer)
    {
        Countdowns.Remove(timer);
        if (_timersEditor is { } editor && ReferenceEquals(editor.Selected, timer)) editor.Selected = Countdowns.FirstOrDefault();
        foreach (var window in NamedWindows) window.Timers.Remove(timer);
        SaveCountdowns();
        RunCountdownClock();
    }

    /// <summary>Puts a timer in the window it names, opening that window when it is closed.</summary>
    internal void PlaceCountdown(CountdownViewModel timer)
    {
        foreach (var window in NamedWindows)
            if (!string.Equals(window.Name, timer.Window, StringComparison.OrdinalIgnoreCase)) window.Timers.Remove(timer);
        EnsureNamedWindow(timer.Window); // a new window takes its timers itself (ConfigureNamedWindow)
        if (FindNamedWindow(timer.Window) is { } home && !home.Timers.Contains(timer)) home.Timers.Add(timer);
    }

    /// <summary>A window that opens shows the timers that name it.</summary>
    private void AttachCountdowns(NamedWindowViewModel window)
    {
        foreach (var timer in Countdowns)
            if (string.Equals(window.Name, timer.Window, StringComparison.OrdinalIgnoreCase)) window.Timers.Add(timer);
        window.EditTimers = ShowTimers;
        window.WatchTimers();
    }

    /// <summary>The windows of timers that are not open (Layout › Panels lists them): Timers, and any other a timer names.</summary>
    internal IReadOnlyList<string> ClosedTimerWindows() => _session is null ? [] :
        Countdowns.Select(t => t.Window).Prepend(CountdownViewModel.DefaultWindow)
            .Distinct(StringComparer.OrdinalIgnoreCase).Where(name => FindNamedWindow(name) is null).ToList();

    /// <summary>Opens the closed timers' window whose tool id is <paramref name="toolId"/>.</summary>
    internal void OpenTimerWindow(string? toolId)
    {
        if (ClosedTimerWindows().FirstOrDefault(name => ToolIds.Window(name) == toolId) is { } window) EnsureNamedWindow(window);
    }

    private void OnCountdownChanged(CountdownViewModel timer)
    {
        if (timer.IsRunning) PlaceCountdown(timer);
        SaveCountdowns();
        RunCountdownClock();
    }

    /// <summary>The clock runs while a timer does.</summary>
    private void RunCountdownClock()
    {
        if (Countdowns.Any(t => t.IsRunning))
        {
            _countdownTimer ??= new DispatcherTimer(TimeSpan.FromMilliseconds(200), DispatcherPriority.Normal, (_, _) => TickCountdowns());
            _countdownTimer.Start();
        }
        else _countdownTimer?.Stop();
    }

    internal void TickCountdowns()
    {
        var done = Countdowns.Where(t => t.Tick()).ToList();
        if (done.Count == 0) return;
        SaveCountdowns();
        RunCountdownClock();
        // The actions last: they may start, change or delete timers.
        foreach (var timer in done)
            if (timer.Action.Trim().Length > 0) _session?.RunScript(timer.Action, ScriptLanguage.ZScript);
    }

    // ------------------------------------------------------------------ the session's file

    /// <summary>The session's timers file, or null for a session that is not saved.</summary>
    private string? CountdownFile => _session?.Profile is { } profile && Shell.Library.Profiles.Contains(profile)
        ? Path.Combine(SessionFolders.PathsFor(profile).Directory, CountdownStore.FileName)
        : null;

    /// <summary>The session opens: its timers, before its windows (which show them).</summary>
    private void LoadCountdowns()
    {
        if (CountdownFile is not { } file) return;
        try
        {
            foreach (var saved in CountdownStore.Load(file))
            {
                if (FindCountdown(saved.Name) is not null) continue;
                var timer = CreateCountdown(saved.Name, saved.Duration, saved.Action, saved.Window);
                timer.Restore(saved);
                Countdowns.Add(timer);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            LocalLine($"Timers: could not read {file}: {ex.Message}", error: true);
        }
    }

    /// <summary>After the layout is restored: the windows of the timers still going are open, and the clock runs.</summary>
    private void ShowRunningCountdowns()
    {
        foreach (var timer in Countdowns.Where(t => t.IsRunning || t.IsPaused).ToList()) PlaceCountdown(timer);
        RunCountdownClock();
    }

    internal void SaveCountdowns()
    {
        if (CountdownFile is not { } file || (Countdowns.Count == 0 && !File.Exists(file))) return;
        try { CountdownStore.Save(file, Countdowns.Select(t => t.Save())); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { StatusText = $"Could not save the timers: {ex.Message}"; }
    }

    /// <summary>The session closes: its timers go with it (a running one is in the file with the time it ends).</summary>
    private void CloseCountdowns()
    {
        _timersEditor?.RequestClose();
        _countdownTimer?.Stop();
        foreach (var window in NamedWindows) window.Timers.Clear();
        Countdowns.Clear();
    }

    // ------------------------------------------------------------------ scripts (#COUNTDOWN, %countdown)

    internal void StartCountdown(string name, TimeSpan duration, string? action, string? window, string? timeOfDay = null)
    {
        if (timeOfDay is not null) duration = ReadDuration(timeOfDay) ?? duration; // by the timers' clock
        var written = timeOfDay ?? CountdownDuration.Format(duration);
        if (FindCountdown(name) is { } timer)
        {
            if (timeOfDay is not null || IsTimeOfDay(timer.Duration) || ReadDuration(timer.Duration) != duration) timer.Duration = written; // keeps "@BuffTime" while it says the same
            if (action is not null) timer.Action = action;
            if (window is not null) timer.Window = window;
        }
        else timer = AddCountdown(name, written, action ?? "", window ?? "");
        timer.Restart(duration);
    }

    internal bool ControlCountdown(string name, CountdownAction action)
    {
        if (FindCountdown(name) is not { } timer) return false;
        switch (action)
        {
            case CountdownAction.Start: return timer.TryStart();
            case CountdownAction.Pause: timer.Pause(); break;
            case CountdownAction.Stop: timer.Stop(); break;
            case CountdownAction.Reset: timer.Reset(); break;
            case CountdownAction.Delete: RemoveCountdown(timer); break;
        }
        return true;
    }

    internal bool SetCountdownRemaining(string name, TimeSpan remaining)
    {
        if (FindCountdown(name) is not { } timer) return false;
        timer.SetRemaining(remaining);
        return true;
    }
}
