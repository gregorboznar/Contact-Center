using ContactCenter.Services;
using Xunit;

namespace ContactCenter.Tests.Services;

public sealed class AmiMessageTests
{
    [Fact]
    public async Task ReadAsync_ParsesFieldsCaseInsensitivelyAndPreservesColons()
    {
        using var reader = new StringReader(
            "Event: DialBegin\r\nlinkedID: 1787084629.36\r\nChannel: PJSIP/2001:5060\r\n\r\n");

        var message = await AmiMessage.ReadAsync(reader);

        Assert.NotNull(message);
        Assert.Equal("DialBegin", message.EventName);
        Assert.Equal("1787084629.36", message["Linkedid"]);
        Assert.Equal("PJSIP/2001:5060", message["channel"]);
    }
}
