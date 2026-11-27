namespace FileProcessing.Infrastructure;

public sealed class FileStoragePaths
{
    public FileStoragePaths(string rootDirectory)
    {
        RootDirectory = Path.GetFullPath(rootDirectory);
        DatabasePath = Path.Combine(RootDirectory, "file-processing.db");
        OriginalFilesDirectory = Path.Combine(RootDirectory, "files", "originals");
        ResultsDirectory = Path.Combine(RootDirectory, "files", "results");

        Directory.CreateDirectory(RootDirectory);
        Directory.CreateDirectory(OriginalFilesDirectory);
        Directory.CreateDirectory(ResultsDirectory);
    }

    public string RootDirectory { get; }

    public string DatabasePath { get; }

    public string OriginalFilesDirectory { get; }

    public string ResultsDirectory { get; }
}
