using Microsoft.EntityFrameworkCore;

namespace FileProcessing.Infrastructure;

public sealed class FileProcessingDbContext(DbContextOptions<FileProcessingDbContext> options)
    : DbContext(options);
