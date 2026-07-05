using System.Diagnostics;
using System.Windows;
using SchoolIdManagementSystem.Services;

namespace SchoolIdManagementSystem;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        try
        {
            DatabaseService.InitializeDatabase();
            StudentService.EnsureMissingPhotoPreviews();
            Debug.WriteLine(DatabaseService.GetDatabaseStatusMessage());
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                $"The local database could not be prepared.\n\n{ex.Message}",
                "Database Error",
                MessageBoxButton.OK,
                MessageBoxImage.Error);

            Shutdown();
        }
    }
}
