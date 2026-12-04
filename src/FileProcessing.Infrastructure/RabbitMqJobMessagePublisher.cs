using System.IO;
using System.Text.Json;
using FileProcessing.Application;
using Microsoft.Extensions.Logging;
using RabbitMQ.Client;
using RabbitMQ.Client.Exceptions;

namespace FileProcessing.Infrastructure;

public sealed class RabbitMqJobMessagePublisher(
    RabbitMqConnectionProvider rabbitMq,
    ILogger<RabbitMqJobMessagePublisher> logger) : IJobMessagePublisher
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async Task PublishAsync(
        ProcessJobMessage message,
        CancellationToken cancellationToken)
    {
        try
        {
            await using var connection = await rabbitMq.ConnectAsync(cancellationToken);
            var channelOptions = new CreateChannelOptions(
                publisherConfirmationsEnabled: true,
                publisherConfirmationTrackingEnabled: true);
            await using var channel = await connection.CreateChannelAsync(
                channelOptions,
                cancellationToken);

            await channel.QueueDeclareAsync(
                queue: ProcessJobMessage.QueueName,
                durable: true,
                exclusive: false,
                autoDelete: false,
                arguments: null,
                passive: false,
                cancellationToken: cancellationToken);

            var properties = new BasicProperties
            {
                ContentType = "application/json",
                DeliveryMode = DeliveryModes.Persistent,
                MessageId = message.JobId.ToString("D"),
                Type = "process-job"
            };
            var body = JsonSerializer.SerializeToUtf8Bytes(message, JsonOptions);

            await channel.BasicPublishAsync(
                exchange: string.Empty,
                routingKey: ProcessJobMessage.QueueName,
                mandatory: true,
                basicProperties: properties,
                body: body,
                cancellationToken: cancellationToken);
        }
        catch (Exception exception) when (
            exception is BrokerUnreachableException or
                ConnectFailureException or
                AuthenticationFailureException or
                PossibleAuthenticationFailureException or
                OperationInterruptedException or
                AlreadyClosedException or
                PublishException or
                IOException or
                TimeoutException)
        {
            logger.LogError(exception, "Could not publish job {JobId}.", message.JobId);
            throw new JobQueueUnavailableException(exception);
        }
    }
}
