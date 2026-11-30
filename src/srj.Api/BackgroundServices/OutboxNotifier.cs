using System.Threading.Channels;
using srj.Application.Interface.Services;

namespace TheSRJProject.BackgroundServices;

public sealed class OutboxNotifier : IOutboxNotifier
{
    private readonly Channel<byte> _channel = Channel.CreateBounded<byte>(
        new BoundedChannelOptions(1)
        {
            FullMode = BoundedChannelFullMode.DropWrite,
            SingleReader = true,
            SingleWriter = false,
        }
    );

    public void Notify()
    {
        _channel.Writer.TryWrite(1);
    }

    public ChannelReader<byte> Reader => _channel.Reader;
}