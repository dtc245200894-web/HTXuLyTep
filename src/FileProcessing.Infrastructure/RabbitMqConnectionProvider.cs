using Microsoft.Extensions.Options;
using RabbitMQ.Client;

namespace FileProcessing.Infrastructure;

public sealed class RabbitMqConnectionProvider
{
    private readonly ConnectionFactory _connectionFactory;

    public RabbitMqConnectionProvider(IOptions<RabbitMqOptions> options)
    {
        var settings = options.Value;
        _connectionFactory = new ConnectionFactory
        {
            HostName = settings.HostName,
            Port = settings.Port,
            UserName = settings.UserName,
            Password = settings.Password,
            VirtualHost = settings.VirtualHost
        };
    }

    public Task<IConnection> ConnectAsync(CancellationToken cancellationToken = default)
    {
        return _connectionFactory.CreateConnectionAsync(cancellationToken);
    }
}
