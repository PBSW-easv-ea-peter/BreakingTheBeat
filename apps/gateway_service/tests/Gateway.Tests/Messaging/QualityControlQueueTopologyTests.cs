using Gateway.Infrastructure.Messaging;
using NSubstitute;
using RabbitMQ.Client;

namespace Gateway.Tests.Messaging;

public class QualityControlQueueTopologyTests
{
    private static async Task<Dictionary<string, IDictionary<string, object?>?>> DeclaredQueues()
    {
        Dictionary<string, IDictionary<string, object?>?> declared = new();
        IChannel channel = Substitute.For<IChannel>();
        channel
            .QueueDeclareAsync(
                Arg.Any<string>(), Arg.Any<bool>(), Arg.Any<bool>(), Arg.Any<bool>(),
                Arg.Any<IDictionary<string, object?>?>(), Arg.Any<bool>(), Arg.Any<bool>(), Arg.Any<CancellationToken>())
            .Returns(ci =>
            {
                declared[ci.ArgAt<string>(0)] = ci.ArgAt<IDictionary<string, object?>?>(4);
                return Task.FromResult(new QueueDeclareOk(ci.ArgAt<string>(0), 0, 0));
            });

        await QualityControlQueueTopology.ConfigureAsync(channel);
        return declared;
    }

    [Fact]
    public async Task MainQueue_IsQuorumQueue_WithDeliveryLimit()
    {
        // #40: a message that keeps failing is dead-lettered instead of being requeued forever.
        IDictionary<string, object?> args = (await DeclaredQueues())[QualityControlQueueTopology.Name]!;

        Assert.Equal("quorum", args["x-queue-type"]);
        Assert.Equal(5, args["x-delivery-limit"]);
    }

    [Fact]
    public async Task MainQueue_DeadLettersToOwnDlq()
    {
        IDictionary<string, object?> args = (await DeclaredQueues())[QualityControlQueueTopology.Name]!;

        Assert.Equal(string.Empty, args["x-dead-letter-exchange"]);
        Assert.Equal(QualityControlQueueTopology.DeadLetterName, args["x-dead-letter-routing-key"]);
    }

    [Fact]
    public async Task DeadLetterQueue_IsDeclared()
    {
        Assert.Contains(QualityControlQueueTopology.DeadLetterName, (await DeclaredQueues()).Keys);
    }
}
