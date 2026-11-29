using System.Globalization;

namespace Chess.Web.Components.Pages.Broadcast;

/// <summary>Display helpers of the planner page. Every time is UTC: the list says so.</summary>
public static class PlanFormat
{
    public static string Utc(DateTimeOffset at) => at.ToUniversalTime().ToString("ddd HH:mm 'UTC'", CultureInfo.InvariantCulture);

    public static string Status(string status) => status switch
    {
        ScheduleStatuses.Draft => "Draft",
        ScheduleStatuses.Scheduled => "Scheduled",
        ScheduleStatuses.Running => "Running",
        ScheduleStatuses.Paused => "Paused",
        ScheduleStatuses.Finished => "Finished",
        ScheduleStatuses.Cancelled => "Cancelled",
        _ => status,
    };

    /// <summary>A pause between games in words: "30 min", "45 s", "1 h 30 min".</summary>
    public static string Gap(int seconds)
    {
        if (seconds < 60)
        {
            return $"{seconds} s";
        }

        var minutes = seconds / 60;
        return minutes < 60
            ? $"{minutes} min"
            : minutes % 60 == 0 ? $"{minutes / 60} h" : $"{minutes / 60} h {minutes % 60} min";
    }

    public static string SlotState(string state) => state switch
    {
        "pending" => "Waiting",
        "running" => "Playing",
        "finished" => "Finished",
        "skipped" => "Skipped",
        _ => state,
    };
}
