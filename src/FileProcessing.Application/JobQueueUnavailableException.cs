namespace FileProcessing.Application;

public sealed class JobQueueUnavailableException(Exception innerException)
    : Exception("The processing job could not be published to the message queue.", innerException);

public sealed class JobDispatchException(Guid jobId, Exception innerException)
    : Exception("The processing job could not be queued.", innerException)
{
    public Guid JobId { get; } = jobId;
}
