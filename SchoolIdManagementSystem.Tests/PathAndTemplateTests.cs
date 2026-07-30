using SchoolIdManagementSystem.Services;
using Xunit;

namespace SchoolIdManagementSystem.Tests;

public sealed class PathAndTemplateTests : IDisposable
{
    private readonly TestDatabaseFixture _fixture = new();

    public void Dispose() => _fixture.Dispose();

    [Fact]
    public void ManagedPath_AllowsAppStorage()
    {
        AppStorageService.EnsureStorageFolders();
        var path = Path.Combine(AppStorageService.PhotoOriginalDirectory, "photo.jpg");

        var resolved = PathSafetyService.ResolveManagedPath(path);

        Assert.EndsWith("photo.jpg", resolved);
    }

    [Fact]
    public void ManagedPath_RejectsOutsideStorage()
    {
        var outside = Path.Combine(Path.GetTempPath(), "outside-photo.jpg");

        Assert.Throws<UnauthorizedAccessException>(() => PathSafetyService.ResolveManagedPath(outside));
    }
}
