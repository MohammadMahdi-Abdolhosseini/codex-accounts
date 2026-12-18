using System.Text.Json;

sealed record Account(string Key, int Number, string Email, string Alias, string Workspace,
    string Plan, bool Active, string PlanExpiry, string TokenExpiry, string LastUsed,
    string PrimaryUsage, string SecondaryUsage, string UsageSource, string Updated, string Refresh)
{
    internal static Account Read(JsonElement row)
    {
        var usage = row.Field("usage");
        return new(row.Field("account_key").Text(), row.Field("number").GetInt32(),
            row.Field("email").Text(), row.Field("alias").Text(), row.Field("account_name").Text(),
            row.Field("plan").Text(), row.Field("active").ValueKind == JsonValueKind.True,
            Date(row.Field("plan_expires_at")), Date(row.Field("access_token_expires_at")),
            Date(row.Field("last_used_at")), Window(usage.Field("primary")), Window(usage.Field("secondary")),
            usage.Field("source").Text(), Date(usage.Field("updated_at")),
            usage.Field("refresh").Field("status").Text());
    }

    static string Date(JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out long time)
            && time > 0 && time <= 253402300799)
            return DateTimeOffset.FromUnixTimeSeconds(time).ToLocalTime().ToString("g");
        return "—";
    }

    static string Window(JsonElement value)
    {
        var percent = value.Field("used_percent");
        if (percent.ValueKind != JsonValueKind.Number) return "—";
        string minutes = value.Field("window_minutes").Text();
        return $"{percent.GetDouble():0.#}% used · {minutes} min · resets {Date(value.Field("resets_at"))}";
    }
}

static class JsonFields
{
    internal static JsonElement Field(this JsonElement value, string name) =>
        value.ValueKind == JsonValueKind.Object && value.TryGetProperty(name, out var field) ? field : default;

    internal static string Text(this JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.String => value.GetString() ?? "",
        JsonValueKind.Number => value.GetRawText(),
        _ => ""
    };
}
