namespace FileProcessing.Application;

public interface IJobMessagePublisher
{
    Task PublishAsync(ProcessJobMessage message, CancellationToken cancellationToken);
}

public sealed record ProcessJobMessage(Guid JobId)
{
    public const string QueueName = "file-processing-jobs";
}
