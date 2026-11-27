namespace FileProcessing.Infrastructure;

public sealed record FileProcessingDependencyStatus(
    bool Ready,
    bool Database,
    bool FileStorage,
    bool RabbitMq);
