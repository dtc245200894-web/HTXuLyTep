using System.Text.Json;
using System.Diagnostics;
using System.ComponentModel;
using System.IO.Compression;
using FileProcessing.Application;
using FileProcessing.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SkiaSharp;

namespace FileProcessing.Infrastructure;

public sealed class ProcessingJobHandler(
    FileProcessingDbContext database,
    FileStoragePaths storagePaths,
    LibreOfficeOptions libreOfficeOptions,
    ILogger<ProcessingJobHandler> logger) : IProcessingJobHandler
{
    private const long MaxSourcePixels = 40_000_000;
    private static readonly TimeSpan DocumentConversionTimeout = TimeSpan.FromMinutes(2);
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async Task ProcessAsync(
        ProcessJobMessage message,
        CancellationToken cancellationToken)
    {
        var job = await database.Jobs.SingleOrDefaultAsync(
            candidate => candidate.Id == message.JobId,
            cancellationToken);
        if (job is null)
        {
            logger.LogWarning("Received a message for missing job {JobId}.", message.JobId);
            return;
        }

        if (job.Status is JobStatus.Completed or JobStatus.Failed)
        {
            logger.LogInformation(
                "Ignoring duplicate message for terminal job {JobId} ({Status}).",
                job.Id,
                job.Status);
            return;
        }

        job.MarkAsProcessing(DateTimeOffset.UtcNow);
        await database.SaveChangesAsync(cancellationToken);

        try
        {
            switch (job.Operation)
            {
                case "thumbnail":
                    await CreateThumbnailAsync(job, cancellationToken);
                    break;
                case "docx-to-pdf":
                    await ConvertDocxToPdfAsync(job, cancellationToken);
                    break;
                case "compress-docx":
                    await CompressDocxAsync(job, cancellationToken);
                    break;
                default:
                    throw new InvalidDataException("The job operation is not supported.");
            }
        }
        catch (Exception exception) when (
            exception is InvalidDataException or
                IOException or
                JsonException or
                ArgumentException)
        {
            job.MarkAsFailed(
                exception is LibreOfficeUnavailableException
                    ? "LibreOffice is required for DOCX-to-PDF conversion. Install it or configure FileProcessing:LibreOfficePath."
                    : "The input file could not be processed for this operation.",
                DateTimeOffset.UtcNow);
            await database.SaveChangesAsync(cancellationToken);
            logger.LogWarning(exception, "Job {JobId} failed while processing its input.", job.Id);
        }
    }

    private async Task CreateThumbnailAsync(
        ProcessingJob job,
        CancellationToken cancellationToken)
    {
        var file = await database.Files
            .AsNoTracking()
            .SingleOrDefaultAsync(candidate => candidate.Id == job.FileId, cancellationToken);
        if (file is null)
        {
            job.MarkAsFailed("The uploaded file record no longer exists.", DateTimeOffset.UtcNow);
            await database.SaveChangesAsync(cancellationToken);
            return;
        }

        var options = JsonSerializer.Deserialize<ThumbnailOptions>(job.OptionsJson, JsonOptions)
            ?? throw new JsonException("Thumbnail options were empty.");
        if (options.Width is < 1 or > 4096 || options.Height is < 1 or > 4096)
        {
            throw new ArgumentOutOfRangeException(nameof(options), "Thumbnail dimensions are invalid.");
        }

        var sourcePath = Path.Combine(storagePaths.OriginalFilesDirectory, file.StorageFileName);
        var resultFileName = $"{job.Id:N}.jpg";
        var resultPath = Path.Combine(storagePaths.ResultsDirectory, resultFileName);

        await using var sourceStream = new FileStream(
            Path.GetFullPath(sourcePath),
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read,
            bufferSize: 81920,
            FileOptions.Asynchronous | FileOptions.SequentialScan);
        using var codec = SKCodec.Create(sourceStream)
            ?? throw new InvalidDataException("The uploaded file is not a supported image.");
        var imageInfo = codec.Info;
        if (imageInfo.Width <= 0 ||
            imageInfo.Height <= 0 ||
            (long)imageInfo.Width * imageInfo.Height > MaxSourcePixels)
        {
            throw new InvalidDataException("The image dimensions exceed the processing limit.");
        }

        using var image = SKBitmap.Decode(codec)
            ?? throw new InvalidDataException("The uploaded file is not a supported image.");
        var scale = Math.Min(
            (double)options.Width / image.Width,
            (double)options.Height / image.Height);
        var outputSize = new SKImageInfo(
            Math.Max(1, (int)Math.Round(image.Width * scale)),
            Math.Max(1, (int)Math.Round(image.Height * scale)));
        using var thumbnail = image.Resize(
            outputSize,
            new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear))
            ?? throw new InvalidDataException("The image could not be resized.");
        using var flattenedThumbnail = new SKBitmap(outputSize);
        flattenedThumbnail.Erase(SKColors.White);
        using (var canvas = new SKCanvas(flattenedThumbnail))
        {
            canvas.DrawBitmap(
                thumbnail,
                new SKPoint(0, 0),
                new SKSamplingOptions(SKFilterMode.Nearest),
                paint: null);
        }

        using var encodedImage = SKImage.FromBitmap(flattenedThumbnail);
        using var encodedData = encodedImage.Encode(SKEncodedImageFormat.Jpeg, quality: 85)
            ?? throw new InvalidDataException("The thumbnail could not be encoded.");
        await File.WriteAllBytesAsync(
            Path.GetFullPath(resultPath),
            encodedData.ToArray(),
            cancellationToken);

        job.MarkAsCompleted(resultFileName, DateTimeOffset.UtcNow);
        await database.SaveChangesAsync(cancellationToken);
        logger.LogInformation("Job {JobId} completed and saved {ResultFileName}.", job.Id, resultFileName);
    }

    private async Task CompressDocxAsync(
        ProcessingJob job,
        CancellationToken cancellationToken)
    {
        var sourcePath = await GetSourcePathAsync(job, cancellationToken);
        ValidateDocx(sourcePath);
        var resultFileName = $"{job.Id:N}.docx.gz";
        var resultPath = Path.Combine(storagePaths.ResultsDirectory, resultFileName);

        await using (var source = new FileStream(
            sourcePath,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read,
            bufferSize: 81920,
            FileOptions.Asynchronous | FileOptions.SequentialScan))
        await using (var destination = new FileStream(
            resultPath,
            FileMode.Create,
            FileAccess.Write,
            FileShare.None,
            bufferSize: 81920,
            FileOptions.Asynchronous | FileOptions.SequentialScan))
        await using (var gzip = new GZipStream(destination, CompressionLevel.Optimal))
        {
            await source.CopyToAsync(gzip, cancellationToken);
        }

        job.MarkAsCompleted(resultFileName, DateTimeOffset.UtcNow);
        await database.SaveChangesAsync(cancellationToken);
        logger.LogInformation("Job {JobId} compressed the uploaded DOCX.", job.Id);
    }

    private async Task ConvertDocxToPdfAsync(
        ProcessingJob job,
        CancellationToken cancellationToken)
    {
        var sourcePath = await GetSourcePathAsync(job, cancellationToken);
        ValidateDocx(sourcePath);
        var workDirectory = Path.Combine(
            Path.GetTempPath(),
            $"file-processing-{job.Id:N}");
        var profileDirectory = Path.Combine(workDirectory, "profile");
        var outputDirectory = Path.Combine(workDirectory, "output");
        Directory.CreateDirectory(profileDirectory);
        Directory.CreateDirectory(outputDirectory);

        try
        {
            var inputPath = Path.Combine(workDirectory, "document.docx");
            File.Copy(sourcePath, inputPath, overwrite: true);

            var startInfo = new ProcessStartInfo
            {
                FileName = libreOfficeOptions.ExecutablePath,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
                WorkingDirectory = workDirectory
            };
            startInfo.ArgumentList.Add("--headless");
            startInfo.ArgumentList.Add($"-env:UserInstallation={new Uri(profileDirectory).AbsoluteUri}");
            startInfo.ArgumentList.Add("--convert-to");
            startInfo.ArgumentList.Add("pdf");
            startInfo.ArgumentList.Add("--outdir");
            startInfo.ArgumentList.Add(outputDirectory);
            startInfo.ArgumentList.Add(inputPath);

            using var process = new Process { StartInfo = startInfo };
            try
            {
                if (!process.Start())
                {
                    throw new LibreOfficeUnavailableException(
                        "LibreOffice could not be started. Check FileProcessing:LibreOfficePath.",
                        new InvalidOperationException("The process did not start."));
                }
            }
            catch (Win32Exception exception)
            {
                throw new LibreOfficeUnavailableException(
                    "LibreOffice is required for DOCX-to-PDF conversion. Install it or configure FileProcessing:LibreOfficePath.",
                    exception);
            }

            var standardOutput = process.StandardOutput.ReadToEndAsync();
            var standardError = process.StandardError.ReadToEndAsync();
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(DocumentConversionTimeout);
            try
            {
                await process.WaitForExitAsync(timeout.Token);
            }
            catch (OperationCanceledException)
            {
                if (!process.HasExited)
                {
                    process.Kill(entireProcessTree: true);
                }

                await process.WaitForExitAsync(CancellationToken.None);
                await Task.WhenAll(standardOutput, standardError);
                if (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }

                throw new InvalidDataException("DOCX-to-PDF conversion timed out.");
            }

            var outputText = await standardOutput;
            var errorText = await standardError;
            if (process.ExitCode != 0)
            {
                logger.LogWarning(
                    "LibreOffice failed to convert job {JobId}. Output: {Output}; error: {Error}",
                    job.Id,
                    outputText,
                    errorText);
                throw new InvalidDataException("LibreOffice could not convert this DOCX file.");
            }

            var convertedPath = Path.Combine(outputDirectory, "document.pdf");
            if (!File.Exists(convertedPath) || new FileInfo(convertedPath).Length == 0)
            {
                throw new InvalidDataException("LibreOffice did not produce a PDF result.");
            }

            var resultFileName = $"{job.Id:N}.pdf";
            var resultPath = Path.Combine(storagePaths.ResultsDirectory, resultFileName);
            File.Move(convertedPath, resultPath, overwrite: true);
            job.MarkAsCompleted(resultFileName, DateTimeOffset.UtcNow);
            await database.SaveChangesAsync(cancellationToken);
            logger.LogInformation("Job {JobId} converted DOCX to PDF.", job.Id);
        }
        finally
        {
            if (Directory.Exists(workDirectory))
            {
                Directory.Delete(workDirectory, recursive: true);
            }
        }
    }

    private async Task<string> GetSourcePathAsync(
        ProcessingJob job,
        CancellationToken cancellationToken)
    {
        var file = await database.Files
            .AsNoTracking()
            .SingleOrDefaultAsync(candidate => candidate.Id == job.FileId, cancellationToken);
        if (file is null)
        {
            throw new InvalidDataException("The uploaded file record no longer exists.");
        }

        var sourcePath = Path.GetFullPath(
            Path.Combine(storagePaths.OriginalFilesDirectory, file.StorageFileName));
        if (!File.Exists(sourcePath))
        {
            throw new FileNotFoundException("The uploaded file is missing from storage.", sourcePath);
        }

        return sourcePath;
    }

    private static void ValidateDocx(string sourcePath)
    {
        using var archive = ZipFile.OpenRead(sourcePath);
        if (archive.GetEntry("[Content_Types].xml") is null ||
            archive.GetEntry("word/document.xml") is null)
        {
            throw new InvalidDataException("The uploaded file is not a valid DOCX document.");
        }
    }

    private sealed class LibreOfficeUnavailableException(
        string message,
        Exception innerException) : IOException(message, innerException);

    private sealed record ThumbnailOptions(int Width, int Height);
}
