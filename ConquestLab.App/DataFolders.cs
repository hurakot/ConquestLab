namespace ConquestLab.App;

public static class DataFolders
{
    public static string Root { get; } = FindRoot();
    static string FindRoot()
    {
        string? configured = Environment.GetEnvironmentVariable("CONQUESTLAB_DATA_ROOT");
        if (!string.IsNullOrWhiteSpace(configured)) return Path.GetFullPath(configured);
        foreach (string start in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
            for (DirectoryInfo? dir = new(start); dir != null; dir = dir.Parent)
                if (File.Exists(Path.Combine(dir.FullName, "ConquestLab.sln")))
                    return dir.FullName;
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "ConquestLab");
    }
    public static string Images => Path.Combine(Root, "images");
    public static string Saves => Path.Combine(Root, "saves");
    public static string Tests => Path.Combine(Root, "tests");
    public static void Ensure()
    {
        Directory.CreateDirectory(Images);
        Directory.CreateDirectory(Tests);
        foreach (string category in new[] { "game", "completed_map", "uncompleted_map" })
            Directory.CreateDirectory(Path.Combine(Saves, category, "samples"));
    }
}
