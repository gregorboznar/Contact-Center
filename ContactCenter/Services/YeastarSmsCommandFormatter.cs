namespace ContactCenter.Services;

public static class YeastarSmsCommandFormatter
{
    public static string Build(
        int gsmPort,
        string phoneNumber,
        string message,
        string providerMessageId)
    {
        if (gsmPort <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(gsmPort));
        }

        if (string.IsNullOrWhiteSpace(phoneNumber) ||
            string.IsNullOrWhiteSpace(providerMessageId))
        {
            throw new ArgumentException("Phone number and provider message ID are required.");
        }

        if (phoneNumber.IndexOfAny(['\r', '\n', ' ', '"']) >= 0 ||
            providerMessageId.IndexOfAny(['\r', '\n', ' ', '"']) >= 0)
        {
            throw new ArgumentException("SMS command fields contain invalid characters.");
        }

        var encodedMessage = Uri.EscapeDataString(message);
        var tgSpan = checked(gsmPort + 1);

        return
            "Action: smscommand\r\n" +
            $"command: gsm send sms {tgSpan} {phoneNumber} \"{encodedMessage}\" {providerMessageId}\r\n\r\n";
    }
}
