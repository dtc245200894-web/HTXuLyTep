using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using FileProcessing.Api.Models;
using FileProcessing.Application;
using FileProcessing.Domain;
using FileProcessing.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using SkiaSharp;

namespace FileProcessing.IntegrationTests;

public sealed class FilesApiTests
{
    [Fact]
    public async Task UploadPersistsMetadataAndContentAndRejectsEmptyFiles()
    {
        var dataDirectory = CreateTemporaryDirectory();
        var publisher = new RecordingJobMessagePublisher();
        const string dataDirectoryVariable = "FileProcessing__DataDirectory";
        var previousDataDirectory = Environment.GetEnvironmentVariable(dataDirectoryVariable);
        Environment.SetEnvironmentVariable(dataDirectoryVariable, dataDirectory);

        try
        {
            using var factory = CreateFactory(publisher);
            using var client = factory.CreateClient();
            using var openApiResponse = await client.GetAsync("/openapi/v1.json");
            Assert.Equal(HttpStatusCode.OK, openApiResponse.StatusCode);
            using var openApi = await JsonDocument.ParseAsync(
                await openApiResponse.Content.ReadAsStreamAsync());
            Assert.True(
                openApi.RootElement.GetProperty("paths")
                    .TryGetProperty("/jobs", out var jobsPath));
            Assert.True(jobsPath.TryGetProperty("post", out _));

            var expectedContent = "file contents to persist"u8.ToArray();
            using var form = new MultipartFormDataContent();
            using var fileContent = new ByteArrayContent(expectedContent);
            fileContent.Headers.ContentType = new MediaTypeHeaderValue("text/plain");
            form.Add(fileContent, "File", @"..\..\sample.png");

            using var response = await client.PostAsync("/files", form);

            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
            Assert.NotNull(response.Headers.Location);
            var file = await response.Content.ReadFromJsonAsync<FileResponse>();
            Assert.NotNull(file);
            Assert.Equal("sample.png", file.OriginalName);
            Assert.Equal("text/plain", file.ContentType);
            Assert.Equal(expectedContent.Length, file.SizeBytes);

            using var metadataResponse = await client.GetAsync(response.Headers.Location);
            Assert.Equal(HttpStatusCode.OK, metadataResponse.StatusCode);
            var metadata = await metadataResponse.Content.ReadFromJsonAsync<FileResponse>();
            Assert.Equal(file, metadata);

            var storedFilePath = Path.Combine(
                dataDirectory,
                "files",
                "originals",
                $"{file.Id:N}.bin");
            Assert.Equal(expectedContent, await File.ReadAllBytesAsync(storedFilePath));
            Assert.True(File.Exists(Path.Combine(dataDirectory, "file-processing.db")));

            await using var scope = factory.Services.CreateAsyncScope();
            var database = scope.ServiceProvider.GetRequiredService<FileProcessingDbContext>();
            Assert.Equal(1, await database.Files.CountAsync());

            using var unsupportedOperationResponse = await client.PostAsJsonAsync(
                "/jobs",
                new CreateJobRequest
                {
                    FileId = file.Id,
                    Operation = "resize"
                });
            Assert.Equal(HttpStatusCode.BadRequest, unsupportedOperationResponse.StatusCode);

            using var missingFileResponse = await client.PostAsJsonAsync(
                "/jobs",
                new CreateJobRequest
                {
                    FileId = Guid.NewGuid(),
                    Operation = "thumbnail"
                });
            Assert.Equal(HttpStatusCode.NotFound, missingFileResponse.StatusCode);

            using var invalidOptionsResponse = await client.PostAsJsonAsync(
                "/jobs",
                new CreateJobRequest
                {
                    FileId = file.Id,
                    Operation = "thumbnail",
                    Options = new ThumbnailOptionsRequest { Width = 5000 }
                });
            Assert.Equal(HttpStatusCode.BadRequest, invalidOptionsResponse.StatusCode);

            using var jobResponseMessage = await client.PostAsJsonAsync(
                "/jobs",
                new CreateJobRequest
                {
                    FileId = file.Id,
                    Operation = "thumbnail",
                    Options = new ThumbnailOptionsRequest { Width = 640, Height = 480 }
                });

            Assert.Equal(HttpStatusCode.Accepted, jobResponseMessage.StatusCode);
            var jobResponse = await jobResponseMessage.Content.ReadFromJsonAsync<JobResponse>();
            Assert.NotNull(jobResponse);
            Assert.Equal(file.Id, jobResponse.FileId);
            Assert.Equal("thumbnail", jobResponse.Operation);
            Assert.Equal("Pending", jobResponse.Status);
            Assert.Equal(new ProcessJobMessage(jobResponse.Id), Assert.Single(publisher.Messages));

            var storedJob = await database.Jobs.SingleAsync();
            Assert.Equal(jobResponse.Id, storedJob.Id);
            Assert.Equal(JobStatus.Pending, storedJob.Status);
            Assert.Equal("{\"width\":640,\"height\":480}", storedJob.OptionsJson);

            var processingHandler = scope.ServiceProvider
                .GetRequiredService<IProcessingJobHandler>();
            await processingHandler.ProcessAsync(
                new ProcessJobMessage(jobResponse.Id),
                CancellationToken.None);
            Assert.Equal(
                JobStatus.Failed,
                (await database.Jobs.SingleAsync()).Status);

            publisher.ShouldFail = true;
            using var queueFailureResponse = await client.PostAsJsonAsync(
                "/jobs",
                new CreateJobRequest
                {
                    FileId = file.Id,
                    Operation = "thumbnail"
                });
            Assert.Equal(HttpStatusCode.ServiceUnavailable, queueFailureResponse.StatusCode);
            Assert.Equal(
                2,
                await database.Jobs.CountAsync(job => job.Status == JobStatus.Failed));

            var appliedMigrations = await database.Database.GetAppliedMigrationsAsync();
            Assert.Equal(2, appliedMigrations.Count());
            Assert.Contains(
                appliedMigrations,
                migration => migration.EndsWith("AddProcessingJobs", StringComparison.Ordinal));

            using var emptyForm = new MultipartFormDataContent();
            using var emptyFileContent = new ByteArrayContent([]);
            emptyFileContent.Headers.ContentType =
                new MediaTypeHeaderValue("application/octet-stream");
            emptyForm.Add(emptyFileContent, "File", "empty.txt");

            using var emptyResponse = await client.PostAsync("/files", emptyForm);

            Assert.Equal(HttpStatusCode.BadRequest, emptyResponse.StatusCode);
            Assert.DoesNotContain(
                Directory.GetFiles(Path.Combine(dataDirectory, "files", "originals")),
                path => !path.EndsWith($"{file.Id:N}.bin", StringComparison.Ordinal));
        }
        finally
        {
            Environment.SetEnvironmentVariable(dataDirectoryVariable, previousDataDirectory);
            SqliteConnection.ClearAllPools();
            Directory.Delete(dataDirectory, recursive: true);
        }
    }

    [Fact]
    public async Task ProcessingJobCreatesJpegThumbnailAndIgnoresDuplicateDelivery()
    {
        var dataDirectory = CreateTemporaryDirectory();
        const string dataDirectoryVariable = "FileProcessing__DataDirectory";
        var previousDataDirectory = Environment.GetEnvironmentVariable(dataDirectoryVariable);
        Environment.SetEnvironmentVariable(dataDirectoryVariable, dataDirectory);

        try
        {
            using var factory = CreateFactory(new RecordingJobMessagePublisher());
            using var client = factory.CreateClient();
            using var bitmap = new SKBitmap(128, 64);
            bitmap.Erase(SKColors.CornflowerBlue);
            using var image = SKImage.FromBitmap(bitmap);
            using var encodedImage = image.Encode(SKEncodedImageFormat.Png, 100);
            using var form = new MultipartFormDataContent();
            using var fileContent = new ByteArrayContent(encodedImage.ToArray());
            fileContent.Headers.ContentType = new MediaTypeHeaderValue("image/png");
            form.Add(fileContent, "File", "thumbnail-source.png");

            using var uploadResponse = await client.PostAsync("/files", form);
            Assert.Equal(HttpStatusCode.Created, uploadResponse.StatusCode);
            var uploadedFile = await uploadResponse.Content.ReadFromJsonAsync<FileResponse>();
            Assert.NotNull(uploadedFile);

            using var jobResponse = await client.PostAsJsonAsync(
                "/jobs",
                new CreateJobRequest
                {
                    FileId = uploadedFile.Id,
                    Operation = "thumbnail",
                    Options = new ThumbnailOptionsRequest { Width = 320, Height = 320 }
                });
            Assert.Equal(HttpStatusCode.Accepted, jobResponse.StatusCode);
            var job = await jobResponse.Content.ReadFromJsonAsync<JobResponse>();
            Assert.NotNull(job);

            await using var scope = factory.Services.CreateAsyncScope();
            var handler = scope.ServiceProvider.GetRequiredService<IProcessingJobHandler>();
            var message = new ProcessJobMessage(job.Id);
            await handler.ProcessAsync(message, CancellationToken.None);

            var database = scope.ServiceProvider.GetRequiredService<FileProcessingDbContext>();
            var completedJob = await database.Jobs
                .AsNoTracking()
                .SingleAsync(candidate => candidate.Id == job.Id);
            Assert.Equal(JobStatus.Completed, completedJob.Status);
            Assert.NotNull(completedJob.StartedAt);
            Assert.NotNull(completedJob.CompletedAt);
            Assert.NotNull(completedJob.ResultFileName);
            Assert.Equal($"{job.Id:N}.jpg", completedJob.ResultFileName);

            var thumbnailPath = Path.Combine(
                dataDirectory,
                "files",
                "results",
                completedJob.ResultFileName);
            using var thumbnail = SKBitmap.Decode(thumbnailPath);
            Assert.NotNull(thumbnail);
            Assert.Equal(320, thumbnail.Width);
            Assert.Equal(160, thumbnail.Height);

            await handler.ProcessAsync(message, CancellationToken.None);
            Assert.Equal(
                JobStatus.Completed,
                (await database.Jobs.AsNoTracking().SingleAsync(candidate => candidate.Id == job.Id)).Status);
        }
        finally
        {
            Environment.SetEnvironmentVariable(dataDirectoryVariable, previousDataDirectory);
            SqliteConnection.ClearAllPools();
            Directory.Delete(dataDirectory, recursive: true);
        }
    }

    [Fact]
    public async Task JobsCanBeQueriedAndCompletedResultsDownloaded()
    {
        var dataDirectory = CreateTemporaryDirectory();
        const string dataDirectoryVariable = "FileProcessing__DataDirectory";
        var previousDataDirectory = Environment.GetEnvironmentVariable(dataDirectoryVariable);
        Environment.SetEnvironmentVariable(dataDirectoryVariable, dataDirectory);

        try
        {
            using var factory = CreateFactory(new RecordingJobMessagePublisher());
            using var client = factory.CreateClient();
            using var bitmap = new SKBitmap(32, 24);
            bitmap.Erase(SKColors.DarkSeaGreen);
            using var image = SKImage.FromBitmap(bitmap);
            using var png = image.Encode(SKEncodedImageFormat.Png, 100);
            using var form = new MultipartFormDataContent();
            using var fileContent = new ByteArrayContent(png.ToArray());
            fileContent.Headers.ContentType = new MediaTypeHeaderValue("image/png");
            form.Add(fileContent, "File", "download-source.png");

            using var uploadResponse = await client.PostAsync("/files", form);
            var file = await uploadResponse.Content.ReadFromJsonAsync<FileResponse>();
            Assert.NotNull(file);

            using var createResponse = await client.PostAsJsonAsync(
                "/jobs",
                new CreateJobRequest
                {
                    FileId = file.Id,
                    Operation = "thumbnail"
                });
            var createdJob = await createResponse.Content.ReadFromJsonAsync<JobResponse>();
            Assert.NotNull(createdJob);

            await using var scope = factory.Services.CreateAsyncScope();
            await scope.ServiceProvider
                .GetRequiredService<IProcessingJobHandler>()
                .ProcessAsync(
                    new ProcessJobMessage(createdJob.Id),
                    CancellationToken.None);

            using var jobResponse = await client.GetAsync($"/jobs/{createdJob.Id:D}");
            Assert.Equal(HttpStatusCode.OK, jobResponse.StatusCode);
            var job = await jobResponse.Content.ReadFromJsonAsync<JobResponse>();
            Assert.NotNull(job);
            Assert.Equal("Completed", job.Status);
            Assert.Equal($"/jobs/{createdJob.Id:D}/result", job.ResultUrl);
            Assert.NotNull(job.StartedAt);
            Assert.NotNull(job.CompletedAt);

            using var listResponse = await client.GetAsync("/jobs?limit=10&offset=0");
            Assert.Equal(HttpStatusCode.OK, listResponse.StatusCode);
            var list = await listResponse.Content.ReadFromJsonAsync<JobListResponse>();
            Assert.NotNull(list);
            Assert.Equal(1, list.TotalCount);
            Assert.Equal(createdJob.Id, Assert.Single(list.Items).Id);

            using var invalidPageResponse = await client.GetAsync("/jobs?limit=101");
            Assert.Equal(HttpStatusCode.BadRequest, invalidPageResponse.StatusCode);

            using var downloadResponse = await client.GetAsync(job.ResultUrl);
            Assert.Equal(HttpStatusCode.OK, downloadResponse.StatusCode);
            Assert.Equal("image/jpeg", downloadResponse.Content.Headers.ContentType?.MediaType);
            Assert.Equal(
                $"{createdJob.Id:N}.jpg",
                downloadResponse.Content.Headers.ContentDisposition?.FileNameStar ??
                downloadResponse.Content.Headers.ContentDisposition?.FileName?.Trim('"'));
            var downloadedBytes = await downloadResponse.Content.ReadAsByteArrayAsync();
            Assert.True(downloadedBytes.Length > 0);
            Assert.Equal(0xFF, downloadedBytes[0]);
            Assert.Equal(0xD8, downloadedBytes[1]);

            using var secondCreateResponse = await client.PostAsJsonAsync(
                "/jobs",
                new CreateJobRequest
                {
                    FileId = file.Id,
                    Operation = "thumbnail"
                });
            Assert.Equal(HttpStatusCode.Accepted, secondCreateResponse.StatusCode);
            var secondJob = await secondCreateResponse.Content.ReadFromJsonAsync<JobResponse>();
            Assert.NotNull(secondJob);
            await scope.ServiceProvider
                .GetRequiredService<IProcessingJobHandler>()
                .ProcessAsync(
                    new ProcessJobMessage(secondJob.Id),
                    CancellationToken.None);

            using var firstJobDownload = await client.GetAsync(job.ResultUrl);
            Assert.Equal(HttpStatusCode.OK, firstJobDownload.StatusCode);
            Assert.Equal(
                $"{createdJob.Id:N}.jpg",
                firstJobDownload.Content.Headers.ContentDisposition?.FileNameStar ??
                firstJobDownload.Content.Headers.ContentDisposition?.FileName?.Trim('"'));

            using var latestFileDownload = await client.GetAsync(
                $"/files/{file.Id:D}/result");
            Assert.Equal(HttpStatusCode.OK, latestFileDownload.StatusCode);
            Assert.Equal(
                $"{secondJob.Id:N}.jpg",
                latestFileDownload.Content.Headers.ContentDisposition?.FileNameStar ??
                latestFileDownload.Content.Headers.ContentDisposition?.FileName?.Trim('"'));

            using var updatedListResponse = await client.GetAsync("/jobs?limit=1&offset=0");
            var updatedList = await updatedListResponse.Content.ReadFromJsonAsync<JobListResponse>();
            Assert.NotNull(updatedList);
            Assert.Equal(2, updatedList.TotalCount);
            Assert.Single(updatedList.Items);

            using var missingResultResponse = await client.GetAsync(
                $"/files/{Guid.NewGuid():D}/result");
            Assert.Equal(HttpStatusCode.NotFound, missingResultResponse.StatusCode);

            using var missingJobResponse = await client.GetAsync($"/jobs/{Guid.NewGuid():D}");
            Assert.Equal(HttpStatusCode.NotFound, missingJobResponse.StatusCode);
        }
        finally
        {
            Environment.SetEnvironmentVariable(dataDirectoryVariable, previousDataDirectory);
            SqliteConnection.ClearAllPools();
            Directory.Delete(dataDirectory, recursive: true);
        }
    }

    [Fact]
    public async Task CompressDocxJobProducesDownloadableGzipArchive()
    {
        var dataDirectory = CreateTemporaryDirectory();
        const string dataDirectoryVariable = "FileProcessing__DataDirectory";
        var previousDataDirectory = Environment.GetEnvironmentVariable(dataDirectoryVariable);
        Environment.SetEnvironmentVariable(dataDirectoryVariable, dataDirectory);
        var originalDocument = CreateMinimalDocx("Hello from a compressed DOCX.");

        try
        {
            using var factory = CreateFactory(new RecordingJobMessagePublisher());
            using var client = factory.CreateClient();
            using var form = new MultipartFormDataContent();
            using var content = new ByteArrayContent(originalDocument);
            content.Headers.ContentType = new MediaTypeHeaderValue(
                "application/vnd.openxmlformats-officedocument.wordprocessingml.document");
            form.Add(content, "File", "sample.docx");

            using var uploadResponse = await client.PostAsync("/files", form);
            Assert.Equal(HttpStatusCode.Created, uploadResponse.StatusCode);
            var file = await uploadResponse.Content.ReadFromJsonAsync<FileResponse>();
            Assert.NotNull(file);

            using var createResponse = await client.PostAsJsonAsync(
                "/jobs",
                new CreateJobRequest
                {
                    FileId = file.Id,
                    Operation = "compress-docx"
                });
            Assert.Equal(HttpStatusCode.Accepted, createResponse.StatusCode);
            var createdJob = await createResponse.Content.ReadFromJsonAsync<JobResponse>();
            Assert.NotNull(createdJob);

            await using var scope = factory.Services.CreateAsyncScope();
            await scope.ServiceProvider
                .GetRequiredService<IProcessingJobHandler>()
                .ProcessAsync(
                    new ProcessJobMessage(createdJob.Id),
                    CancellationToken.None);

            using var downloadResponse = await client.GetAsync(
                $"/files/{file.Id:D}/result");
            Assert.Equal(HttpStatusCode.OK, downloadResponse.StatusCode);
            Assert.Equal("application/gzip", downloadResponse.Content.Headers.ContentType?.MediaType);
            await using var compressedStream = await downloadResponse.Content.ReadAsStreamAsync();
            await using var gzip = new GZipStream(compressedStream, CompressionMode.Decompress);
            using var restored = new MemoryStream();
            await gzip.CopyToAsync(restored);
            Assert.Equal(originalDocument, restored.ToArray());
        }
        finally
        {
            Environment.SetEnvironmentVariable(dataDirectoryVariable, previousDataDirectory);
            SqliteConnection.ClearAllPools();
            Directory.Delete(dataDirectory, recursive: true);
        }
    }

    [Fact]
    public async Task DocxToPdfJobFailsClearlyWhenLibreOfficeIsUnavailable()
    {
        var dataDirectory = CreateTemporaryDirectory();
        const string dataDirectoryVariable = "FileProcessing__DataDirectory";
        const string libreOfficePathVariable = "FileProcessing__LibreOfficePath";
        var previousDataDirectory = Environment.GetEnvironmentVariable(dataDirectoryVariable);
        var previousLibreOfficePath = Environment.GetEnvironmentVariable(libreOfficePathVariable);
        Environment.SetEnvironmentVariable(dataDirectoryVariable, dataDirectory);
        Environment.SetEnvironmentVariable(
            libreOfficePathVariable,
            Path.Combine(dataDirectory, "missing-soffice.exe"));
        var originalDocument = CreateMinimalDocx("Conversion test.");

        try
        {
            using var factory = CreateFactory(new RecordingJobMessagePublisher());
            using var client = factory.CreateClient();
            using var form = new MultipartFormDataContent();
            using var content = new ByteArrayContent(originalDocument);
            content.Headers.ContentType = new MediaTypeHeaderValue(
                "application/vnd.openxmlformats-officedocument.wordprocessingml.document");
            form.Add(content, "File", "sample.docx");

            using var uploadResponse = await client.PostAsync("/files", form);
            Assert.Equal(HttpStatusCode.Created, uploadResponse.StatusCode);
            var file = await uploadResponse.Content.ReadFromJsonAsync<FileResponse>();
            Assert.NotNull(file);

            using var createResponse = await client.PostAsJsonAsync(
                "/jobs",
                new CreateJobRequest
                {
                    FileId = file.Id,
                    Operation = "docx-to-pdf"
                });
            Assert.Equal(HttpStatusCode.Accepted, createResponse.StatusCode);
            var createdJob = await createResponse.Content.ReadFromJsonAsync<JobResponse>();
            Assert.NotNull(createdJob);

            await using var scope = factory.Services.CreateAsyncScope();
            await scope.ServiceProvider
                .GetRequiredService<IProcessingJobHandler>()
                .ProcessAsync(
                    new ProcessJobMessage(createdJob.Id),
                    CancellationToken.None);

            var database = scope.ServiceProvider.GetRequiredService<FileProcessingDbContext>();
            var failedJob = await database.Jobs.SingleAsync(job => job.Id == createdJob.Id);
            Assert.Equal(JobStatus.Failed, failedJob.Status);
            Assert.Contains("LibreOffice is required", failedJob.ErrorMessage);
        }
        finally
        {
            Environment.SetEnvironmentVariable(dataDirectoryVariable, previousDataDirectory);
            Environment.SetEnvironmentVariable(libreOfficePathVariable, previousLibreOfficePath);
            SqliteConnection.ClearAllPools();
            Directory.Delete(dataDirectory, recursive: true);
        }
    }

    private static WebApplicationFactory<Program> CreateFactory(
        RecordingJobMessagePublisher publisher)
    {
        return new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IJobMessagePublisher>();
                services.AddSingleton<IJobMessagePublisher>(publisher);
            }));
    }

    private static string CreateTemporaryDirectory()
    {
        var path = Path.Combine(Path.GetTempPath(), $"file-processing-api-{Guid.NewGuid():N}");
        Directory.CreateDirectory(path);
        return path;
    }

    private static byte[] CreateMinimalDocx(string text)
    {
        using var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            WriteEntry(
                archive,
                "[Content_Types].xml",
                "<?xml version=\"1.0\"?><Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\"><Default Extension=\"xml\" ContentType=\"application/xml\"/></Types>");
            WriteEntry(
                archive,
                "word/document.xml",
                $"<?xml version=\"1.0\"?><w:document xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/main\"><w:body><w:p><w:r><w:t>{System.Security.SecurityElement.Escape(text)}</w:t></w:r></w:p></w:body></w:document>");
        }

        return stream.ToArray();
    }

    private static void WriteEntry(ZipArchive archive, string name, string content)
    {
        var entry = archive.CreateEntry(name);
        using var writer = new StreamWriter(entry.Open(), Encoding.UTF8);
        writer.Write(content);
    }

    private sealed class RecordingJobMessagePublisher : IJobMessagePublisher
    {
        public List<ProcessJobMessage> Messages { get; } = [];

        public bool ShouldFail { get; set; }

        public Task PublishAsync(
            ProcessJobMessage message,
            CancellationToken cancellationToken)
        {
            if (ShouldFail)
            {
                throw new JobQueueUnavailableException(new IOException("Test queue failure."));
            }

            Messages.Add(message);
            return Task.CompletedTask;
        }
    }
}
