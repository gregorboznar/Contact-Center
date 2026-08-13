namespace ContactCenter.Services;

public sealed record YeastarSmsStatusEvent(
    string ProviderMessageId,
    bool WasSent,
    string RawProviderEvent);

public static class YeastarSmsStatusEventParser
{
    public static bool TryParse(
        string rawProviderEvent,
        out YeastarSmsStatusEvent? statusEvent,
        out string? error)
    {
        statusEvent = null;
        error = null;

        var fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (var line in rawProviderEvent.Split(["\r\n", "\n"], StringSplitOptions.None))
        {
            var separatorIndex = line.IndexOf(':');

            if (separatorIndex <= 0)
            {
                continue;
            }

            fields[line[..separatorIndex].Trim()] = line[(separatorIndex + 1)..].Trim();
        }

        if (!fields.TryGetValue("Event", out var eventName) ||
            !eventName.Equals("UpdateSMSSend", StringComparison.OrdinalIgnoreCase))
        {
            error = "Event";
            return false;
        }

        if (!fields.TryGetValue("ID", out var providerMessageId) ||
            string.IsNullOrWhiteSpace(providerMessageId))
        {
            error = "ID";
            return false;
        }

        if (!fields.TryGetValue("Status", out var status) || status is not ("0" or "1"))
        {
            error = "Status";
            return false;
        }

        statusEvent = new YeastarSmsStatusEvent(
            providerMessageId,
            status == "1",
            rawProviderEvent);
        return true;
    }
}
