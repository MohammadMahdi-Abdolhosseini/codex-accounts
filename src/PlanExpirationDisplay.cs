static class PlanExpirationDisplay
{
    internal static string Format(string value, DateTimeOffset now)
    {
        if (!DateTimeOffset.TryParse(value, out var end)) return "Expiry unavailable";
        var left = end - now;
        // A stored expiry can be stale even while the subscription remains active.
        if (left <= TimeSpan.Zero) return "Expiry needs verification";
        return $"Expires in {Remaining(left)}";
    }

    internal static string Remaining(TimeSpan left)
    {
        if (left <= TimeSpan.Zero) return "Due now";
        if (left.TotalDays >= 1) return $"{left.Days}d {left.Hours}h";
        if (left.TotalHours >= 1) return $"{left.Hours}h {left.Minutes}m";
        return left.TotalMinutes >= 1 ? $"{left.Minutes}m" : "<1m";
    }
}
