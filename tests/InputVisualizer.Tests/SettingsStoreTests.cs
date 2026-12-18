using InputVisualizer.Core.Settings;

namespace InputVisualizer.Tests;

public sealed class SettingsStoreTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "InputVisualizerTests-" + Guid.NewGuid().ToString("N"));
    private string FilePath => Path.Combine(_dir, "settings.json");

    public void Dispose()
    {
        if (Directory.Exists(_dir))
            Directory.Delete(_dir, recursive: true);
    }

    [Fact]
    public void Load_MissingFile_ReturnsDefaults() =>
        Assert.Equal(AppSettings.Default, new SettingsStore(FilePath).Load());

    [Fact]
    public void Save_ThenLoad_RoundTrips_AndCreatesFolder()
    {
        var store = new SettingsStore(FilePath);
        Assert.Null(store.Save(new AppSettings(ThemeChoice.Dark)));

        Assert.Equal(ThemeChoice.Dark, store.Load().Theme);
        Assert.Contains("\"Dark\"", File.ReadAllText(FilePath)); // readable enum names, not numbers
        Assert.False(File.Exists(FilePath + ".tmp"));
    }

    [Fact]
    public void Save_Overwrites()
    {
        var store = new SettingsStore(FilePath);
        store.Save(new AppSettings(ThemeChoice.Dark));
        store.Save(new AppSettings(ThemeChoice.Light));
        Assert.Equal(ThemeChoice.Light, store.Load().Theme);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("null")]
    [InlineData("{\"Theme\": \"Purple\"}")]
    [InlineData("{\"Theme\": 42}")]
    [InlineData("[]")]
    public void Load_DamagedFile_ReturnsDefaults(string content)
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(FilePath, content);
        Assert.Equal(AppSettings.Default, new SettingsStore(FilePath).Load());
    }

    [Fact]
    public void Load_OversizedFile_ReturnsDefaults()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(FilePath, "{\"Theme\": \"Dark\"" + new string(' ', SettingsStore.MaxFileBytes) + "}");
        Assert.Equal(AppSettings.Default, new SettingsStore(FilePath).Load());
    }

    [Fact]
    public void Load_UnknownExtraProperties_Ignored()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(FilePath, "{\"Theme\": \"Dark\", \"Future\": 1}");
        Assert.Equal(ThemeChoice.Dark, new SettingsStore(FilePath).Load().Theme);
    }

    [Fact]
    public void Save_FolderIsAFile_ReturnsErrorInsteadOfThrowing()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_dir)!);
        File.WriteAllText(_dir, "blocking file");
        try
        {
            Assert.NotNull(new SettingsStore(FilePath).Save(new AppSettings(ThemeChoice.Dark)));
        }
        finally
        {
            File.Delete(_dir);
        }
    }
}
