using System.Collections.ObjectModel;
using AzMud.Core.Scripting;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AzMud.App.ViewModels;

/// <summary>
/// The timers editor (the toolbar's Timers button, a timer's pencil): the session's countdown timers, each with its name,
/// duration, what runs when it is done and the window it is shown in, and that window's font. The window stays open beside
/// the session. Save keeps the timer shown; a running timer runs on.
/// </summary>
public sealed partial class TimersViewModel : ViewModelBase
{
    /// <summary>The first choice of <see cref="Fonts"/>: the session's output font.</summary>
    public const string SessionFont = "As the session's output";

    private readonly SessionViewModel _session;

    public TimersViewModel(SessionViewModel session)
    {
        _session = session;
        Fonts = [SessionFont, .. session.Shell.FontNames()];
        if (Timers.Count > 0) Selected = Timers[0];
        else New();
    }

    public string Title => $"Timers — {_session.SessionName}";

    public ObservableCollection<CountdownViewModel> Timers => _session.Countdowns;

    public IReadOnlyList<string> Fonts { get; }

    /// <summary>The timer edited, or null for a new one.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Heading))]
    [NotifyCanExecuteChangedFor(nameof(DeleteCommand))]
    public partial CountdownViewModel? Selected { get; set; }

    public string Heading => Selected is { } timer ? $"Timer {timer.Name}" : "New timer";

    [ObservableProperty] public partial string Name { get; set; } = "";
    [ObservableProperty] public partial string Duration { get; set; } = "";
    [ObservableProperty] public partial string Action { get; set; } = "";
    [ObservableProperty] public partial string Window { get; set; } = CountdownViewModel.DefaultWindow;

    /// <summary>The window's font: a family, or <see cref="SessionFont"/>.</summary>
    [ObservableProperty] public partial string? Font { get; set; } = SessionFont;

    /// <summary>The window's font size, or null for the session's.</summary>
    [ObservableProperty] public partial decimal? FontSize { get; set; }

    /// <summary>What is wrong with the timer (Save did nothing), or what was saved.</summary>
    [ObservableProperty] public partial string Message { get; set; } = "";

    /// <summary>Raised when the editor should close (Close, or the session closes).</summary>
    public event EventHandler? CloseRequested;

    /// <summary>Raised when its window has closed.</summary>
    public event EventHandler? Closed;

    public void RequestClose() => CloseRequested?.Invoke(this, EventArgs.Empty);

    public void OnClosed() => Closed?.Invoke(this, EventArgs.Empty);

    partial void OnSelectedChanged(CountdownViewModel? value)
    {
        Name = value?.Name ?? "";
        Duration = value?.Duration ?? "";
        Action = value?.Action ?? "";
        Window = value?.Window ?? CountdownViewModel.DefaultWindow;
        ShowFont();
        Message = "";
    }

    partial void OnWindowChanged(string value) => ShowFont();

    private void ShowFont()
    {
        var (font, size) = _session.NamedWindowFont(Window);
        Font = font.Length == 0 ? SessionFont : Fonts.FirstOrDefault(f => string.Equals(f, font, StringComparison.OrdinalIgnoreCase)) ?? font;
        FontSize = size > 0 ? (decimal)size : null;
    }

    [RelayCommand]
    private void New()
    {
        if (Selected is null) OnSelectedChanged(null);
        else Selected = null;
    }

    [RelayCommand]
    private void Save() => TrySave();

    [RelayCommand]
    private void SaveAndStart()
    {
        if (!TrySave() || Selected is not { } timer) return;
        timer.Stop();
        if (timer.TryStart()) Message = $"{timer.Name} started.";
    }

    private bool TrySave()
    {
        var name = Name.Trim();
        var window = Window.Trim().Length > 0 ? Window.Trim() : CountdownViewModel.DefaultWindow;
        if (name.Length == 0) return Refuse("Give the timer a name.");
        if (_session.FindCountdown(name) is { } other && !ReferenceEquals(other, Selected)) return Refuse($"There is already a timer called {other.Name}.");
        // A variable may not have its value yet: it is read when the timer starts.
        if (_session.ReadDuration(Duration) is null && !Duration.Contains('@') && !Duration.Contains('%'))
            return Refuse("The duration is not a time: write 90 (seconds), 1:30, 1:00:00, 60m, 1h 30m, a time of day (5:30pm or at 17:30) or a variable such as @BuffTime.");

        _session.SetNamedWindowFont(window, Font is null or SessionFont ? "" : Font, (double)(FontSize ?? 0));
        if (Selected is { } timer)
        {
            var newDuration = timer.Duration != Duration.Trim();
            timer.Name = name;
            timer.Duration = Duration.Trim();
            timer.Action = Action;
            timer.Window = window;
            if (newDuration && timer.State == CountdownState.Stopped) timer.ShowFull();
            _session.PlaceCountdown(timer);
            _session.SaveCountdowns();
            OnPropertyChanged(nameof(Heading));
        }
        else Selected = _session.AddCountdown(name, Duration, Action, window);
        Message = $"{name} saved.";
        return true;

        bool Refuse(string why)
        {
            Message = why;
            return false;
        }
    }

    private bool HasSelected => Selected is not null;

    [RelayCommand(CanExecute = nameof(HasSelected))]
    private void Delete()
    {
        if (Selected is not { } timer) return;
        _session.RemoveCountdown(timer); // which selects another
        Message = $"{timer.Name} deleted.";
    }

    [RelayCommand]
    private void Close() => RequestClose();
}
