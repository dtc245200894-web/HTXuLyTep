using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FileProcessing.Infrastructure.Migrations;

/// <inheritdoc />
public partial class _20261204084604_InitialFileSchema : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "Files",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "TEXT", nullable: false),
                OriginalName = table.Column<string>(type: "TEXT", maxLength: 255, nullable: false),
                ContentType = table.Column<string>(type: "TEXT", maxLength: 255, nullable: false),
                SizeBytes = table.Column<long>(type: "INTEGER", nullable: false),
                StorageFileName = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                UploadedAt = table.Column<DateTimeOffset>(type: "TEXT", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Files", x => x.Id);
            });

        migrationBuilder.CreateIndex(
            name: "IX_Files_StorageFileName",
            table: "Files",
            column: "StorageFileName",
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "Files");
    }
}
