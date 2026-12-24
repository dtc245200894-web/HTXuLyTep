namespace FileProcessing.Infrastructure;

public sealed class LibreOfficeOptions
{
    public const string ConfigurationKey = "FileProcessing:LibreOfficePath";

    public string ExecutablePath { get; set; } = "soffice";
}
