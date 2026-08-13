using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;

namespace ContactCenter.Services;

internal sealed record ParsedInboundSms(
    string ExternalMessageId,
    int GsmPort,
    string Sender,
    string Content,
    string RawContent,
    string? SmsCenter,
    DateTime ReceivedAt,
    int Index,
    int Total,
    string RawProviderEvent
);

internal static class YeastarReceivedSmsParser
{
    private static readonly TimeZoneInfo Tg100TimeZone = ResolveTg100TimeZone();

    internal static bool TryParse(
        string rawProviderEvent,
        out ParsedInboundSms? parsedMessage,
        out string? missingField)
    {
        parsedMessage = null;
        missingField = null;

        var fields = ParseFields(rawProviderEvent);
        var sender = fields.GetValueOrDefault("Sender")?.Trim();

        if (string.IsNullOrWhiteSpace(sender))
        {
            missingField = "Sender";
            return false;
        }

        if (!fields.TryGetValue("Content", out var rawContent) ||
            string.IsNullOrWhiteSpace(rawContent))
        {
            missingField = "Content";
            return false;
        }

        rawContent = rawContent.Trim();
        var content = WebUtility.UrlDecode(rawContent);
        var gsmPort = GetPort(fields);
        var rawReceivedAt = fields.GetValueOrDefault("Recvtime")?.Trim();
        var receivedAt = ParseReceivedAtOrNow(rawReceivedAt);
        var index = GetPositiveIntegerOrDefault(fields, "Index", 1);
        var total = GetPositiveIntegerOrDefault(fields, "Total", 1);
        var externalMessageId = fields.GetValueOrDefault("ID")?.Trim();

        if (string.IsNullOrWhiteSpace(externalMessageId))
        {
            externalMessageId = BuildExternalMessageId(
                sender,
                rawReceivedAt,
                receivedAt,
                gsmPort,
                content
            );
        }

        var smsCenter = fields.GetValueOrDefault("Smsc")?.Trim();

        parsedMessage = new ParsedInboundSms(
            externalMessageId,
            gsmPort,
            sender,
            content,
            rawContent,
            string.IsNullOrWhiteSpace(smsCenter) ? null : smsCenter,
            receivedAt,
            index,
            total,
            rawProviderEvent
        );

        return true;
    }

    private static Dictionary<string, string> ParseFields(string rawProviderEvent)
    {
        var fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var lines = rawProviderEvent.Split(
            ["\r\n", "\n"],
            StringSplitOptions.None
        );

        foreach (var rawLine in lines)
        {
            var line = rawLine.Trim();
            var separatorIndex = line.IndexOf(':');

            if (separatorIndex <= 0)
            {
                continue;
            }

            var key = line[..separatorIndex].Trim();
            var value = line[(separatorIndex + 1)..].Trim();
            fields[key] = value;
        }

        return fields;
    }

    private static int GetPort(IReadOnlyDictionary<string, string> fields)
    {
        string[] portFieldNames = ["GsmPort", "GsmSpan", "Port", "Span"];

        foreach (var fieldName in portFieldNames)
        {
            if (fields.TryGetValue(fieldName, out var rawValue) &&
                int.TryParse(
                    rawValue.Trim(),
                    NumberStyles.None,
                    CultureInfo.InvariantCulture,
                    out var port
                ) &&
                port >= 0)
            {
                return port;
            }
        }

        return 0;
    }

    private static int GetPositiveIntegerOrDefault(
        IReadOnlyDictionary<string, string> fields,
        string key,
        int fallback)
    {
        return fields.TryGetValue(key, out var rawValue) &&
               int.TryParse(
                   rawValue.Trim(),
                   NumberStyles.None,
                   CultureInfo.InvariantCulture,
                   out var value
               ) &&
               value > 0
            ? value
            : fallback;
    }

    private static DateTime ParseReceivedAtOrNow(string? value)
    {
        if (!DateTime.TryParseExact(
                value,
                "yyyy-MM-dd HH:mm:ss",
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out var parsed))
        {
            return DateTime.UtcNow;
        }

        try
        {
            return TimeZoneInfo.ConvertTimeToUtc(
                DateTime.SpecifyKind(parsed, DateTimeKind.Unspecified),
                Tg100TimeZone
            );
        }
        catch (ArgumentException)
        {
            return DateTime.UtcNow;
        }
    }

    private static string BuildExternalMessageId(
        string sender,
        string? rawReceivedAt,
        DateTime receivedAt,
        int gsmPort,
        string content)
    {
        var contentHash = Convert.ToHexString(
            SHA256.HashData(Encoding.UTF8.GetBytes(content))
        )[..16];
        var receivedAtComponent = string.IsNullOrWhiteSpace(rawReceivedAt)
            ? receivedAt.ToString("O", CultureInfo.InvariantCulture)
            : rawReceivedAt;
        var externalMessageId =
            $"{sender}|{receivedAtComponent}|{gsmPort}|{contentHash}";

        return externalMessageId.Length <= 100
            ? externalMessageId
            : externalMessageId[..100];
    }

    private static TimeZoneInfo ResolveTg100TimeZone()
    {
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById("Europe/Ljubljana");
        }
        catch (TimeZoneNotFoundException)
        {
            return TimeZoneInfo.Utc;
        }
        catch (InvalidTimeZoneException)
        {
            return TimeZoneInfo.Utc;
        }
    }
}
