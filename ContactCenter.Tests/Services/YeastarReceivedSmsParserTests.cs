using ContactCenter.Services;
using Xunit;

namespace ContactCenter.Tests.Services;

public sealed class YeastarReceivedSmsParserTests
{
    private const string RawEvent =
        "Event: ReceivedSMS\r\n" +
        "Privilege: all,smscommand\r\n" +
        "ID:\r\n" +
        "GsmSpan: 2\r\n" +
        "Sender: +38669693194\r\n" +
        "Recvtime: 2026-08-09 21:33:03\r\n" +
        "Index: 1\r\n" +
        "Total: 1\r\n" +
        "Smsc: +3864044100040\r\n" +
        "Content: e\r\n" +
        "--END SMS EVENT--";

    [Fact]
    public void TryParse_RealTg100EventWithEmptyId_UsesFallbacksAndPreservesRawEvent()
    {
        var success = YeastarReceivedSmsParser.TryParse(
            RawEvent,
            out var message,
            out var missingField
        );

        Assert.True(success);
        Assert.Null(missingField);
        Assert.NotNull(message);
        Assert.Equal("+38669693194", message.Sender);
        Assert.Equal("e", message.Content);
        Assert.Equal("e", message.RawContent);
        Assert.Equal(2, message.GsmPort);
        Assert.Equal(1, message.Index);
        Assert.Equal(1, message.Total);
        Assert.Equal("+3864044100040", message.SmsCenter);
        Assert.Equal(DateTimeKind.Utc, message.ReceivedAt.Kind);
        Assert.Equal(new DateTime(2026, 8, 9, 19, 33, 3, DateTimeKind.Utc), message.ReceivedAt);
        Assert.StartsWith(
            "+38669693194|2026-08-09 21:33:03|2|",
            message.ExternalMessageId,
            StringComparison.Ordinal
        );
        Assert.Equal(RawEvent, message.RawProviderEvent);
    }
}
