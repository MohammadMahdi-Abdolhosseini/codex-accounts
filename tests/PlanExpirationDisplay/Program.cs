var now = new DateTimeOffset(2026, 12, 27, 10, 0, 0, TimeSpan.Zero);

var cases = new (string Name, string Value, string Expected)[]
{
    ("past date", now.AddDays(-7).ToString("O"), "Expiry needs verification"),
    ("exact expiry", now.ToString("O"), "Expiry needs verification"),
    ("future days", now.AddDays(2).AddHours(3).ToString("O"), "Expires in 2d 3h"),
    ("future hours", now.AddHours(4).AddMinutes(12).ToString("O"), "Expires in 4h 12m"),
    ("future minutes", now.AddMinutes(25).ToString("O"), "Expires in 25m"),
    ("future seconds", now.AddSeconds(25).ToString("O"), "Expires in <1m"),
    ("missing date", "-", "Expiry unavailable"),
    ("empty date", "", "Expiry unavailable"),
    ("invalid date", "not a date", "Expiry unavailable"),
    ("different offset", now.AddHours(4).ToOffset(TimeSpan.FromHours(5)).ToString("O"), "Expires in 4h 0m")
};

foreach (var (name, value, expected) in cases)
{
    var actual = PlanExpirationDisplay.Format(value, now);
    if (actual != expected)
        throw new Exception($"{name}: expected '{expected}', got '{actual}'");
    Console.WriteLine($"PASS {name}");
}

var countdowns = new (TimeSpan Left, string Expected)[]
{
    (TimeSpan.Zero, "Due now"),
    (TimeSpan.FromSeconds(30), "<1m"),
    (TimeSpan.FromMinutes(8), "8m"),
    (TimeSpan.FromMinutes(65), "1h 5m"),
    (TimeSpan.FromHours(26), "1d 2h")
};
foreach (var (left, expected) in countdowns)
{
    var actual = PlanExpirationDisplay.Remaining(left);
    if (actual != expected)
        throw new Exception($"Countdown {left}: expected '{expected}', got '{actual}'");
    Console.WriteLine($"PASS reset countdown {left}");
}
Console.WriteLine($"{cases.Length + countdowns.Length} tests passed");
