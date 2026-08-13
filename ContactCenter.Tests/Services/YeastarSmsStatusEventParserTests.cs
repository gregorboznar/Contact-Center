using ContactCenter.Services;
using Xunit;

namespace ContactCenter.Tests.Services;

public sealed class YeastarSmsStatusEventParserTests
{
    [Fact]
    public void TryParse_SuccessEvent_ReturnsSentAndPreservesRawEvent()
    {
        const string rawEvent =
            "Event: UpdateSMSSend\r\n" +
            "Privilege: all,smscommand\r\n" +
            "ID: sms-123\r\n" +
            "Status: 1\r\n" +
            "--END SMS EVENT--";

        var success = YeastarSmsStatusEventParser.TryParse(
            rawEvent,
            out var statusEvent,
            out var error);

        Assert.True(success);
        Assert.Null(error);
        Assert.NotNull(statusEvent);
        Assert.Equal("sms-123", statusEvent.ProviderMessageId);
        Assert.True(statusEvent.WasSent);
        Assert.Equal(rawEvent, statusEvent.RawProviderEvent);
    }

    [Fact]
    public void TryParse_FailureEvent_ReturnsFailedAndPreservesRawEvent()
    {
        const string rawEvent =
            "Event: UpdateSMSSend\r\n" +
            "ID: sms-456\r\n" +
            "Status: 0\r\n" +
            "--END SMS EVENT--";

        var success = YeastarSmsStatusEventParser.TryParse(
            rawEvent,
            out var statusEvent,
            out var error);

        Assert.True(success);
        Assert.Null(error);
        Assert.NotNull(statusEvent);
        Assert.Equal("sms-456", statusEvent.ProviderMessageId);
        Assert.False(statusEvent.WasSent);
        Assert.Equal(rawEvent, statusEvent.RawProviderEvent);
    }
}
