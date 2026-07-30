using SchoolIdManagementSystem.Services;

namespace SchoolIdManagementSystem.Tests;

public sealed class TestDatabaseFixture : IDisposable
{
    public TestDatabaseFixture()
    {
        Root = Path.Combine(Path.GetTempPath(), "SchoolIdTests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Root);
        DatabaseService.UseDatabaseDirectoryForTests(Root);
        DatabaseService.InitializeDatabase();
    }

    public string Root { get; }

    public void Dispose()
    {
        DatabaseService.ClearDatabaseDirectoryOverride();
        try
        {
            if (Directory.Exists(Root))
            {
                Directory.Delete(Root, recursive: true);
            }
        }
        catch
        {
        }
    }
}
