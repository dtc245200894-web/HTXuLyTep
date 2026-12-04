using Microsoft.EntityFrameworkCore;
using FileProcessing.Domain;

namespace FileProcessing.Infrastructure;

public sealed class FileProcessingDbContext(DbContextOptions<FileProcessingDbContext> options)
    : DbContext(options)
{
    public DbSet<StoredFile> Files => Set<StoredFile>();

    public DbSet<ProcessingJob> Jobs => Set<ProcessingJob>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<StoredFile>(entity =>
        {
            entity.HasKey(file => file.Id);
            entity.Property(file => file.OriginalName)
                .HasMaxLength(255)
                .IsRequired();
            entity.Property(file => file.ContentType)
                .HasMaxLength(255)
                .IsRequired();
            entity.Property(file => file.SizeBytes)
                .IsRequired();
            entity.Property(file => file.StorageFileName)
                .HasMaxLength(64)
                .IsRequired();
            entity.HasIndex(file => file.StorageFileName)
                .IsUnique();
            entity.Property(file => file.UploadedAt)
                .IsRequired();
        });

        modelBuilder.Entity<ProcessingJob>(entity =>
        {
            entity.HasKey(job => job.Id);
            entity.Property(job => job.Operation)
                .HasMaxLength(50)
                .IsRequired();
            entity.Property(job => job.OptionsJson)
                .HasMaxLength(16_384)
                .IsRequired();
            entity.Property(job => job.Status)
                .HasConversion<string>()
                .HasMaxLength(32)
                .IsRequired();
            entity.Property(job => job.CreatedAt)
                .IsRequired();
            entity.HasIndex(job => job.Status);
            entity.HasOne<StoredFile>()
                .WithMany()
                .HasForeignKey(job => job.FileId)
                .OnDelete(DeleteBehavior.Restrict);
        });
    }
}
