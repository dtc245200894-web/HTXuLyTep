using System.Text.Json;
using FileProcessing.Application;
using FileProcessing.Infrastructure;
using Microsoft.EntityFrameworkCore;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace FileProcessing.Worker;

public sealed class FileProcessingWorker(
    ILogger<FileProcessingWorker> logger,
    IServiceScopeFactory scopeFactory,
    RabbitMqConnectionProvider rabbitMq) : BackgroundService
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await using (var scope = scopeFactory.CreateAsyncScope())
        {
            var database = scope.ServiceProvider.GetRequiredService<FileProcessingDbContext>();
            await database.Database.OpenConnectionAsync(stoppingToken);
            await database.Database.CloseConnectionAsync();
        }

        await using var connection = await rabbitMq.ConnectAsync(stoppingToken);
        if (!connection.IsOpen)
        {
            throw new InvalidOperationException("The Worker could not open a RabbitMQ connection.");
        }

        await using var channel = await connection.CreateChannelAsync(cancellationToken: stoppingToken);
        await channel.QueueDeclareAsync(
            queue: ProcessJobMessage.QueueName,
            durable: true,
            exclusive: false,
            autoDelete: false,
            arguments: null,
            cancellationToken: stoppingToken);
        await channel.BasicQosAsync(
            prefetchSize: 0,
            prefetchCount: 1,
            global: false,
            cancellationToken: stoppingToken);

        var consumer = new AsyncEventingBasicConsumer(channel);
        consumer.ReceivedAsync += async (_, delivery) =>
        {
            ProcessJobMessage? message;
            try
            {
                message = JsonSerializer.Deserialize<ProcessJobMessage>(
                    delivery.Body.ToArray(),
                    JsonOptions);
            }
            catch (JsonException exception)
            {
                logger.LogError(exception, "Discarding malformed message from the job queue.");
                await channel.BasicAckAsync(delivery.DeliveryTag, multiple: false, stoppingToken);
                return;
            }

            if (message is null || message.JobId == Guid.Empty)
            {
                logger.LogError("Discarding a job-queue message with no valid jobId.");
                await channel.BasicAckAsync(delivery.DeliveryTag, multiple: false, stoppingToken);
                return;
            }

            try
            {
                await using var messageScope = scopeFactory.CreateAsyncScope();
                var handler = messageScope.ServiceProvider
                    .GetRequiredService<IProcessingJobHandler>();
                await handler.ProcessAsync(message, stoppingToken);
                await channel.BasicAckAsync(delivery.DeliveryTag, multiple: false, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                logger.LogInformation("Worker is stopping with job {JobId} unacknowledged.", message.JobId);
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "Job {JobId} failed unexpectedly and will be requeued.", message.JobId);
                await Task.Delay(TimeSpan.FromSeconds(1), stoppingToken);
                await channel.BasicNackAsync(
                    delivery.DeliveryTag,
                    multiple: false,
                    requeue: true,
                    stoppingToken);
            }
        };

        await channel.BasicConsumeAsync(
            queue: ProcessJobMessage.QueueName,
            autoAck: false,
            consumer: consumer,
            cancellationToken: stoppingToken);

        logger.LogInformation(
            "Worker is consuming jobs from RabbitMQ queue {QueueName}.",
            ProcessJobMessage.QueueName);
        await Task.Delay(Timeout.InfiniteTimeSpan, stoppingToken);
    }
}
