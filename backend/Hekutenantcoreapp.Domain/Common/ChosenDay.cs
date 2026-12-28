namespace Hekutenantcoreapp.Domain.Common;

// A day picked on screen (due on, expires on) is stored as the moment that day starts in the
// user's own time zone. The day is therefore over 24 hours later, whatever that time zone is.
public static class ChosenDay
{
    // A stored day at or before this moment is already over.
    public static DateTime OverCutoff(DateTime utcNow) => utcNow.AddDays(-1);
}
