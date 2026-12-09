namespace FileProcessing.Domain;

public sealed class ProcessingJob
{
    private ProcessingJob()
    {
    }

    public ProcessingJob(
        Guid id,
        Guid fileId,
        string operation,
        string optionsJson,
        DateTimeOffset createdAt)
    {
        Id = id;
        FileId = fileId;
        Operation = operation;
        OptionsJson = optionsJson;
        Status = JobStatus.Pending;
        CreatedAt = createdAt;
    }

    public Guid Id { get; private set; }

    public Guid FileId { get; private set; }

    public string Operation { get; private set; } = string.Empty;

    public string OptionsJson { get; private set; } = string.Empty;

    public JobStatus Status { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset? StartedAt { get; private set; }

    public DateTimeOffset? CompletedAt { get; private set; }

    public string? ResultFileName { get; private set; }

    public string? ErrorMessage { get; private set; }

    public void MarkAsProcessing(DateTimeOffset startedAt)
    {
        Status = JobStatus.Processing;
        StartedAt ??= startedAt;
        ErrorMessage = null;
    }

    public void MarkAsCompleted(string resultFileName, DateTimeOffset completedAt)
    {
        Status = JobStatus.Completed;
        ResultFileName = resultFileName;
        CompletedAt = completedAt;
        ErrorMessage = null;
    }

    public void MarkAsFailed(string errorMessage, DateTimeOffset completedAt)
    {
        Status = JobStatus.Failed;
        ErrorMessage = errorMessage;
        CompletedAt = completedAt;
    }
}
