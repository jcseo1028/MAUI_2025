using CommunityToolkit.Maui.Views;
using MyMetronom.Services;

namespace MyMetronom.Pages;

public partial class SessionsPopup : Popup
{
    public SessionsPopup(DateOnly date, IReadOnlyList<RunSession> sessions)
    {
        InitializeComponent();

        TitleLabel.Text = $"{date:yyyy-MM-dd} Sessions";

        var total = TimeSpan.Zero;
        var items = new List<SessionItem>();
        foreach (var s in sessions)
        {
            total += s.Duration;
            items.Add(new SessionItem
            {
                TimeRangeText = $"{s.StartUtc.ToLocalTime():HH:mm} - {s.EndUtc.ToLocalTime():HH:mm}",
                DurationText = FormatDuration(s.Duration)
            });
        }

        TotalLabel.Text = items.Count > 0
            ? $"Total: {FormatDuration(total)} ({items.Count} session{(items.Count == 1 ? "" : "s")})"
            : "No sessions recorded for this day.";

        SessionsList.ItemsSource = items;
    }

    private static string FormatDuration(TimeSpan ts)
    {
        if (ts.TotalHours >= 1)
            return $"{(int)ts.TotalHours}h {ts.Minutes}m {ts.Seconds}s";
        if (ts.TotalMinutes >= 1)
            return $"{(int)ts.TotalMinutes}m {ts.Seconds}s";
        return $"{ts.Seconds}s";
    }

    private void OnCloseClicked(object? sender, EventArgs e)
    {
        this.CloseAsync();
    }

    private sealed class SessionItem
    {
        public string TimeRangeText { get; set; } = string.Empty;
        public string DurationText { get; set; } = string.Empty;
    }
}
