using System.Security.Cryptography;
using SchoolIdManagementSystem.Services;
using Xunit;

namespace SchoolIdManagementSystem.Tests;

public sealed class TemplateAssetPreservationTests : IDisposable
{
    private readonly TestDatabaseFixture _fixture = new();

    public void Dispose() => _fixture.Dispose();

    [Fact]
    public void FreshDataRoot_SeedsPackagedProposedAssets()
    {
        var managedFront = Path.Combine(AppStorageService.TemplateDirectory, "proposed_front.png");
        var managedBack = Path.Combine(AppStorageService.TemplateDirectory, "proposed_back.png");

        Assert.True(File.Exists(managedFront));
        Assert.True(File.Exists(managedBack));
        Assert.Equal(Hash(PackagedAsset("proposed_front.png")), Hash(managedFront));
        Assert.Equal(Hash(PackagedAsset("proposed_back.png")), Hash(managedBack));
    }

    [Fact]
    public void StartupAndTemplateManagerInitialization_PreserveEditedFrontAndBack()
    {
        var managedFront = Path.Combine(AppStorageService.TemplateDirectory, "proposed_front.png");
        var managedBack = Path.Combine(AppStorageService.TemplateDirectory, "proposed_back.png");
        var currentFront = Path.Combine(AppStorageService.TemplateDirectory, "current_front.png");
        var currentFrontHash = Hash(currentFront);

        File.Copy(PackagedAsset("proposed_back.png"), managedFront, overwrite: true);
        File.Copy(PackagedAsset("proposed_front.png"), managedBack, overwrite: true);
        var editedFrontHash = Hash(managedFront);
        var editedBackHash = Hash(managedBack);

        DatabaseService.InitializeDatabase();
        TemplateService.EnsureBuiltInTemplateFiles();

        Assert.Equal(editedFrontHash, Hash(managedFront));
        Assert.Equal(editedBackHash, Hash(managedBack));
        Assert.Equal(currentFrontHash, Hash(currentFront));
    }

    [Theory]
    [InlineData("proposed_front.png")]
    [InlineData("proposed_back.png")]
    public void MissingManagedProposedAsset_IsRepairedFromPackagedDefault(string fileName)
    {
        var managedPath = Path.Combine(AppStorageService.TemplateDirectory, fileName);
        File.Delete(managedPath);

        DatabaseService.InitializeDatabase();

        Assert.True(File.Exists(managedPath));
        Assert.Equal(Hash(PackagedAsset(fileName)), Hash(managedPath));
    }

    private static string PackagedAsset(string fileName)
    {
        var currentDirectoryPath = Path.Combine(Environment.CurrentDirectory, "Templates", fileName);
        return File.Exists(currentDirectoryPath)
            ? currentDirectoryPath
            : Path.Combine(AppContext.BaseDirectory, "Templates", fileName);
    }

    private static string Hash(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream));
    }
}
