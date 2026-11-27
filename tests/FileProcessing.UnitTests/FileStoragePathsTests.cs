using FileProcessing.Infrastructure;

namespace FileProcessing.UnitTests;

public sealed class FileStoragePathsTests
{
    [Fact]
    public void ConstructorCreatesExpectedStorageDirectories()
    {
        var rootDirectory = Path.Combine(
            Path.GetTempPath(),
            $"file-processing-tests-{Guid.NewGuid():N}");

        try
        {
            var paths = new FileStoragePaths(rootDirectory);

            Assert.Equal(Path.GetFullPath(rootDirectory), paths.RootDirectory);
            Assert.True(Directory.Exists(paths.OriginalFilesDirectory));
            Assert.True(Directory.Exists(paths.ResultsDirectory));
            Assert.Equal(
                Path.Combine(paths.RootDirectory, "file-processing.db"),
                paths.DatabasePath);
        }
        finally
        {
            if (Directory.Exists(rootDirectory))
            {
                Directory.Delete(rootDirectory, recursive: true);
            }
        }
    }
}
