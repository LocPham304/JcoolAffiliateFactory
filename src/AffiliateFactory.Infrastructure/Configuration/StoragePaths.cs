namespace AffiliateFactory.Infrastructure.Configuration;

public sealed record StoragePaths(
    string BaseDirectory,
    string DatabasePath,
    string CredentialDirectory,
    string AiStateDirectory,
    string LogDirectory,
    string ProductMediaDirectory)
{
    public static StoragePaths CreateDefault()
    {
        var baseDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "JcoolAffiliateFactory",
            "App");
        return CreateForDirectory(baseDir);
    }

    public static StoragePaths CreateForDirectory(string baseDir) => new(
        BaseDirectory: baseDir,
        DatabasePath: Path.Combine(baseDir, "jcool.db"),
        CredentialDirectory: Path.Combine(baseDir, "credentials"),
        AiStateDirectory: Path.Combine(baseDir, "ai-state"),
        LogDirectory: Path.Combine(baseDir, "logs"),
        ProductMediaDirectory: Path.Combine(baseDir, "media", "products"));
}
