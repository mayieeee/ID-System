using System.Threading;
using System.Windows;
using SchoolIdManagementSystem;
using SchoolIdManagementSystem.Services;
using SchoolIdManagementSystem.ViewModels;
using SchoolIdManagementSystem.Views;
using Xunit;

namespace SchoolIdManagementSystem.Tests;

public sealed class PrimaryModuleSmokeTests
{
    [Fact]
    public void PrimaryViews_LoadTheirXamlAndViewModelsAgainstDisposableData()
    {
        using var fixture = new TestDatabaseFixture();
        Exception? failure = null;
        var loadedModules = new List<string>();

        var thread = new Thread(() =>
        {
            try
            {
                var app = new App
                {
                    ShutdownMode = ShutdownMode.OnExplicitShutdown
                };
                app.InitializeComponent();
                AssertCriticalDesignResources(app);
                AssertNoDuplicateThemeKeys(app.Resources);

                var mainWindow = new MainWindow();
                mainWindow.ApplyTemplate();
                var shellViewModel = Assert.IsType<MainWindowViewModel>(mainWindow.DataContext);
                Assert.True(shellViewModel.NavigateCommand.CanExecute("dashboard"));
                mainWindow.Show();
                mainWindow.UpdateLayout();
                Assert.True(mainWindow.IsVisible);
                mainWindow.Close();
                loadedModules.Add("Main Window");

                Load("Dashboard", new DashboardView(_ => { }));
                Load("Import Excel", new ImportExcelView());
                Load("Student Records", new StudentRecordsExplorerView());
                Load("Photo Management", new PhotoManagementView());
                Load("Template Manager", new TemplateManagementView());
                Load("ID Preview and Printing", new IdPreviewPrintingView());
                Load("Backup and Restore", new BackupRestoreView());
                Load("Storage Manager", new StorageManagerView());
                Load("Audit Log", new AuditLogView());
                Load("Settings", new SettingsView());

                var template = TemplateService.GetAllTemplates().First();
                var templateMaker = new TemplateFieldEditorWindow(template);
                templateMaker.Show();
                templateMaker.UpdateLayout();
                Assert.True(templateMaker.IsVisible);
                templateMaker.Close();
                loadedModules.Add("Template Maker");

                void Load(string name, FrameworkElement view)
                {
                    var host = new Window
                    {
                        Width = 1080,
                        Height = 600,
                        Content = view,
                        ShowInTaskbar = false
                    };
                    host.Show();
                    host.UpdateLayout();
                    Assert.True(view.IsVisible);
                    host.Content = null;
                    host.Close();
                    loadedModules.Add(name);
                }
            }
            catch (Exception ex)
            {
                failure = ex;
            }
        });

        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(30)), "The WPF module smoke-test thread did not finish.");
        Assert.Null(failure);
        Assert.Equal(12, loadedModules.Count);
    }

    private static void AssertCriticalDesignResources(Application app)
    {
        var requiredKeys = new[]
        {
            "PrimaryBrush",
            "BackgroundBrush",
            "SurfaceBrush",
            "TextPrimaryBrush",
            "TextSecondaryBrush",
            "BorderBrush",
            "PrimaryButtonStyle",
            "SecondaryButtonStyle",
            "DangerButtonStyle",
            "PageTitleStyle",
            "CardStyle",
            "NavigationButtonStyle",
            "SuccessBadgeStyle",
            "WarningBadgeStyle",
            "ErrorBadgeStyle"
        };

        foreach (var key in requiredKeys)
        {
            Assert.NotNull(app.TryFindResource(key));
        }
    }

    private static void AssertNoDuplicateThemeKeys(ResourceDictionary resources)
    {
        var keys = new HashSet<object>();
        Visit(resources);
        return;

        void Visit(ResourceDictionary dictionary)
        {
            foreach (var key in dictionary.Keys.Cast<object>())
            {
                Assert.True(keys.Add(key), $"Duplicate design resource key: {key}");
            }

            foreach (var merged in dictionary.MergedDictionaries)
            {
                Visit(merged);
            }
        }
    }
}
