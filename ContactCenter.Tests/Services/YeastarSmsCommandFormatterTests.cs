using ContactCenter.Services;
using Xunit;

namespace ContactCenter.Tests.Services;

public sealed class YeastarSmsCommandFormatterTests
{
    [Fact]
    public void Build_PortOne_UsesSpanTwoAndEncodesMessage()
    {
        var command = YeastarSmsCommandFormatter.Build(
            1,
            "069693194",
            "Hello & goodbye",
            "sms-0123456789abcdef");

        Assert.Equal(
            "Action: smscommand\r\n" +
            "command: gsm send sms 2 069693194 \"Hello%20%26%20goodbye\" sms-0123456789abcdef\r\n\r\n",
            command);
    }
}
