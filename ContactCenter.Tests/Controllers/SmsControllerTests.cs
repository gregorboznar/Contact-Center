using ContactCenter.Configuration;
using ContactCenter.Contracts.Sms;
using ContactCenter.Controllers;
using ContactCenter.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Xunit;

namespace ContactCenter.Tests.Controllers;

public sealed class SmsControllerTests
{
    [Fact]
    public async Task Send_ValidRequest_CreatesPendingQueueRecord()
    {
        var databaseOptions = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        await using var dbContext = new AppDbContext(databaseOptions);
        var controller = new SmsController(
            dbContext,
            Options.Create(new YeastarOptions { SmsPort = 1 }));

        var result = await controller.Send(
            new SendSmsRequestDto("069 693-194", " Queue me "),
            CancellationToken.None);

        var okResult = Assert.IsType<OkObjectResult>(result.Result);
        var dto = Assert.IsType<SmsMessageDto>(okResult.Value);
        Assert.Equal("Pending", dto.Status);
        Assert.Equal("069693194", dto.PhoneNumber);
        Assert.Equal("Queue me", dto.Message);
        Assert.Equal(1, dto.GsmPort);
        Assert.Null(dto.ProviderMessageId);
        Assert.Single(await dbContext.SmsMessages.ToListAsync());
    }
}
