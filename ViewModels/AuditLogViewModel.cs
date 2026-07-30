using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows.Input;
using Microsoft.Win32;
using SchoolIdManagementSystem.Helpers;
using SchoolIdManagementSystem.Models;
using SchoolIdManagementSystem.Services;

namespace SchoolIdManagementSystem.ViewModels;

public sealed class AuditLogViewModel : ViewModelBase
{
    private string _fromDate = DateTime.Today.AddDays(-7).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    private string _toDate = DateTime.Today.AddDays(1).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    private string _eventFilter = string.Empty;
    private string _resultFilter = string.Empty;
    private string _searchText = string.Empty;
    private AuditLog? _selectedAuditLog;
    private string _statusMessage = "Audit logs are read-only and intentionally avoid passwords and unnecessary student details.";

    public AuditLogViewModel()
    {
        AuditLogs = new ObservableCollection<AuditLog>();
        Results = new ObservableCollection<string> { string.Empty, AuditLogService.ResultSuccess, AuditLogService.ResultFailure, AuditLogService.ResultCancelled };
        RefreshCommand = new RelayCommand(_ => Refresh());
        ExportCsvCommand = new RelayCommand(_ => ExportCsv());
        Refresh();
    }

    public ObservableCollection<AuditLog> AuditLogs { get; }
    public ObservableCollection<string> Results { get; }
    public ICommand RefreshCommand { get; }
    public ICommand ExportCsvCommand { get; }

    public string FromDate { get => _fromDate; set { _fromDate = value; OnPropertyChanged(); } }
    public string ToDate { get => _toDate; set { _toDate = value; OnPropertyChanged(); } }
    public string EventFilter { get => _eventFilter; set { _eventFilter = value; OnPropertyChanged(); } }
    public string ResultFilter { get => _resultFilter; set { _resultFilter = value; OnPropertyChanged(); } }
    public string SearchText { get => _searchText; set { _searchText = value; OnPropertyChanged(); } }
    public string StatusMessage { get => _statusMessage; private set { _statusMessage = value; OnPropertyChanged(); } }
    public AuditLog? SelectedAuditLog { get => _selectedAuditLog; set { _selectedAuditLog = value; OnPropertyChanged(); } }

    private void Refresh()
    {
        DateTime? from = DateTime.TryParse(FromDate, out var parsedFrom) ? parsedFrom : null;
        DateTime? to = DateTime.TryParse(ToDate, out var parsedTo) ? parsedTo : null;

        AuditLogs.Clear();
        foreach (var log in AuditLogService.Search(from, to, EventFilter, ResultFilter, SearchText))
        {
            AuditLogs.Add(log);
        }

        StatusMessage = $"Loaded {AuditLogs.Count:N0} audit event(s).";
    }

    private void ExportCsv()
    {
        var answer = DialogService.ShowConfirmation(
            "Export Audit Log",
            "Export the filtered audit log to CSV?",
            "The file may contain operator names and operational details. Store it in a secure location.",
            "Export",
            "Cancel",
            DialogType.Warning);

        if (!answer.Confirmed)
        {
            AuditLogService.Record("AuditExport", "Audit", AuditLogService.ResultCancelled, "Audit CSV export cancelled.");
            StatusMessage = "Audit export cancelled.";
            return;
        }

        var dialog = new SaveFileDialog
        {
            Title = "Export audit log",
            Filter = "CSV files (*.csv)|*.csv",
            FileName = $"SchoolID_AuditLog_{DateTime.Now:yyyyMMdd_HHmmss}.csv"
        };

        if (dialog.ShowDialog() != true)
        {
            AuditLogService.Record("AuditExport", "Audit", AuditLogService.ResultCancelled, "Audit CSV export cancelled.");
            StatusMessage = "Audit export cancelled.";
            return;
        }

        var builder = new StringBuilder();
        builder.AppendLine("TimestampUtc,EventType,Category,Result,EntityType,EntityId,Actor,Summary,CorrelationId");
        foreach (var log in AuditLogs)
        {
            builder.AppendLine(string.Join(",", new[]
            {
                Csv(log.TimestampUtc),
                Csv(log.EventType),
                Csv(log.Category),
                Csv(log.Result),
                Csv(log.EntityType),
                Csv(log.EntityId),
                Csv(log.Actor),
                Csv(log.Summary),
                Csv(log.CorrelationId)
            }));
        }

        File.WriteAllText(dialog.FileName, builder.ToString(), Encoding.UTF8);
        AuditLogService.Record("AuditExport", "Audit", AuditLogService.ResultSuccess, "Audit CSV export completed.");
        StatusMessage = $"Audit log exported: {dialog.FileName}";
    }

    private static string Csv(string? value)
    {
        value ??= string.Empty;
        return "\"" + value.Replace("\"", "\"\"") + "\"";
    }
}
