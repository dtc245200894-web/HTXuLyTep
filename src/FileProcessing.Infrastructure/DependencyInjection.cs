using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Options;
using FileProcessing.Application;

namespace FileProcessing.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddFileProcessingInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration,
        string contentRootPath)
    {
        var configuredDataDirectory = configuration["FileProcessing:DataDirectory"];
        var dataDirectory = string.IsNullOrWhiteSpace(configuredDataDirectory)
            ? Path.GetFullPath(Path.Combine(contentRootPath, "..", "..", "data"))
            : Path.IsPathRooted(configuredDataDirectory)
                ? Path.GetFullPath(configuredDataDirectory)
                : Path.GetFullPath(Path.Combine(contentRootPath, configuredDataDirectory));

        var storagePaths = new FileStoragePaths(dataDirectory);
        services.AddSingleton(storagePaths);
        var connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = storagePaths.DatabasePath
        }.ToString();
        services.AddDbContext<FileProcessingDbContext>(options =>
            options.UseSqlite(connectionString, sqlite =>
                sqlite.MigrationsAssembly(typeof(FileProcessingDbContext).Assembly.FullName)));

        var rabbitMqOptions = new RabbitMqOptions
        {
            HostName = configuration[$"{RabbitMqOptions.SectionName}:HostName"] ?? "localhost",
            UserName = configuration[$"{RabbitMqOptions.SectionName}:UserName"] ?? "guest",
            Password = configuration[$"{RabbitMqOptions.SectionName}:Password"] ?? "guest",
            VirtualHost = configuration[$"{RabbitMqOptions.SectionName}:VirtualHost"] ?? "/"
        };
        if (!int.TryParse(
                configuration[$"{RabbitMqOptions.SectionName}:Port"],
                out var rabbitMqPort))
        {
            rabbitMqPort = 5672;
        }

        if (string.IsNullOrWhiteSpace(rabbitMqOptions.HostName) ||
            rabbitMqPort is <= 0 or > 65535)
        {
            throw new InvalidOperationException("RabbitMQ host and port configuration is invalid.");
        }

        rabbitMqOptions.Port = rabbitMqPort;
        services.AddSingleton(Options.Create(rabbitMqOptions));

        services.AddSingleton<RabbitMqConnectionProvider>();
        services.AddScoped<FileProcessingDependencyCheck>();
        services.AddScoped<IFileService, FileService>();
        services.AddScoped<IJobService, JobService>();
        services.AddSingleton<IJobMessagePublisher, RabbitMqJobMessagePublisher>();
        services.AddScoped<IProcessingJobHandler, ProcessingJobHandler>();
        services.AddSingleton(new LibreOfficeOptions
        {
            ExecutablePath = configuration[LibreOfficeOptions.ConfigurationKey] ?? "soffice"
        });
        return services;
    }
}
