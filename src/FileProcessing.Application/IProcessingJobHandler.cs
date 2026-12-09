namespace FileProcessing.Application;

public interface IProcessingJobHandler
{
    Task ProcessAsync(ProcessJobMessage message, CancellationToken cancellationToken);
}
