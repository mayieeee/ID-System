using System.Collections.ObjectModel;
using System.Windows.Input;
using SchoolIdManagementSystem.Helpers;
using SchoolIdManagementSystem.Models;
using SchoolIdManagementSystem.Services;

namespace SchoolIdManagementSystem.ViewModels;

public sealed class IdPreviewPrintingViewModel : ViewModelBase
{
    public const int PreviewBitmapCacheLimit = 3;

    private readonly Action<string>? _navigateTo;
    private string _studentSearchText = string.Empty;
    private string _selectedSchoolYear = "All";
    private string _selectedYearLevel = "All";
    private string _selectedSection = "All";
    private IdTemplate? _selectedTemplate;
    private string _selectedPrintType = "Print Front Only";
    private int _selectedIdsPerPage = 10;
    private string? _selectedPrinter;
    private PaperSizeOption _selectedPaperSize = PrintLayoutService.PaperSizes[0];
    private string _selectedPaperOrientation = PrintLayoutService.PaperPortrait;
    private string _selectedIdPlacement = PrintLayoutService.RotateForPrinting;
    private string _spacingBetweenIdsCm = PrintLayoutService.IdSpacingCm.ToString("0.##");
    private double _previewZoom = 1.0;
    private PrintPreviewPage? _selectedPreviewPage;
    private int _selectedPageNumber = 1;
    private int _lastClickedStudentIndex = -1;
    private string _statusMessage = "Select students, choose print settings, then generate the print preview.";
    private CancellationTokenSource? _previewCancellation;
    private CancellationTokenSource? _pageRenderCancellation;
    private PreviewJob? _previewJob;
    private int _previewVersion;
    private bool _isPreviewLoading;
    private bool _suppressPageRender;

    public IdPreviewPrintingViewModel(Action<string>? navigateTo = null)
    {
        _navigateTo = navigateTo;
        Students = new ObservableCollection<SelectableStudent>();
        FilteredStudents = new ObservableCollection<SelectableStudent>();
        Templates = new ObservableCollection<IdTemplate>();
        SchoolYears = new ObservableCollection<string>();
        YearLevels = new ObservableCollection<string>();
        Sections = new ObservableCollection<string>();
        PrintTypes = new ObservableCollection<string>
        {
            "Print Front Only",
            "Print Back Only",
            "Print Front and Back"
        };
        IdsPerPageOptions = new ObservableCollection<int>(Enumerable.Range(1, 10));
        Printers = new ObservableCollection<string>();
        PaperSizes = new ObservableCollection<PaperSizeOption>(PrintLayoutService.PaperSizes);
        PaperOrientations = new ObservableCollection<string>
        {
            PrintLayoutService.PaperPortrait,
            PrintLayoutService.PaperLandscape
        };
        IdPlacementOptions = new ObservableCollection<string>
        {
            PrintLayoutService.KeepTemplateOrientation,
            PrintLayoutService.RotateForPrinting
        };
        PreviewPages = new ObservableCollection<PrintPreviewPage>();

        GeneratePreviewCommand = new RelayCommand(_ => _ = GeneratePreviewAsync());
        RefreshTemplatePreviewCommand = new RelayCommand(_ => _ = RefreshTemplatePreviewAsync());
        PrintCommand = new RelayCommand(_ => Print());
        ClearPreviewCommand = new RelayCommand(_ => ClearPreview());
        BackToStudentRecordsCommand = new RelayCommand(_ => BackToStudentRecords());
        PreviousPageCommand = new RelayCommand(_ => GoToPreviousPage());
        NextPageCommand = new RelayCommand(_ => GoToNextPage());
        ZoomOutCommand = new RelayCommand(_ => PreviewZoom = Math.Max(0.25, PreviewZoom - 0.1));
        ZoomInCommand = new RelayCommand(_ => PreviewZoom = Math.Min(3.0, PreviewZoom + 0.1));
        ResetZoomCommand = new RelayCommand(_ => PreviewZoom = 1.0);

        LoadData();
    }

    public event EventHandler? PreviewGenerated;

    public ObservableCollection<SelectableStudent> Students { get; }
    public ObservableCollection<SelectableStudent> FilteredStudents { get; }
    public ObservableCollection<IdTemplate> Templates { get; }
    public ObservableCollection<string> SchoolYears { get; }
    public ObservableCollection<string> YearLevels { get; }
    public ObservableCollection<string> Sections { get; }
    public ObservableCollection<string> PrintTypes { get; }
    public ObservableCollection<int> IdsPerPageOptions { get; }
    public ObservableCollection<string> Printers { get; }
    public ObservableCollection<PaperSizeOption> PaperSizes { get; }
    public ObservableCollection<string> PaperOrientations { get; }
    public ObservableCollection<string> IdPlacementOptions { get; }
    public ObservableCollection<PrintPreviewPage> PreviewPages { get; }

    public int CachedPreviewBitmapCount => PreviewPages.Count(page => page.Image is not null);

    public bool IsPreviewLoading
    {
        get => _isPreviewLoading;
        private set
        {
            if (_isPreviewLoading == value)
            {
                return;
            }

            _isPreviewLoading = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(CanPrint));
        }
    }

    public ICommand GeneratePreviewCommand { get; }
    public ICommand RefreshTemplatePreviewCommand { get; }
    public ICommand PrintCommand { get; }
    public ICommand ClearPreviewCommand { get; }
    public ICommand BackToStudentRecordsCommand { get; }
    public ICommand PreviousPageCommand { get; }
    public ICommand NextPageCommand { get; }
    public ICommand ZoomOutCommand { get; }
    public ICommand ZoomInCommand { get; }
    public ICommand ResetZoomCommand { get; }
    public bool HasStudentRecordsReturnContext => NavigationContextService.HasStudentRecordsContext;

    public string StudentSearchText
    {
        get => _studentSearchText;
        set
        {
            _studentSearchText = value;
            OnPropertyChanged();
            ApplyStudentFilter();
        }
    }

    public string SelectedSchoolYear
    {
        get => _selectedSchoolYear;
        set
        {
            _selectedSchoolYear = value;
            OnPropertyChanged();
            RefreshSections();
            ApplyStudentFilter();
        }
    }

    public string SelectedYearLevel
    {
        get => _selectedYearLevel;
        set
        {
            _selectedYearLevel = value;
            OnPropertyChanged();
            RefreshSections();
            ApplyStudentFilter();
        }
    }

    public string SelectedSection
    {
        get => _selectedSection;
        set
        {
            _selectedSection = value;
            OnPropertyChanged();
            ApplyStudentFilter();
        }
    }

    public IdTemplate? SelectedTemplate
    {
        get => _selectedTemplate;
        set
        {
            if (Equals(_selectedTemplate, value))
            {
                return;
            }

            _selectedTemplate = value;
            OnPropertyChanged();
            InvalidatePreview();
            OnPropertyChanged(nameof(CanPrint));
        }
    }

    public string SelectedPrintType
    {
        get => _selectedPrintType;
        set
        {
            if (string.Equals(_selectedPrintType, value, StringComparison.Ordinal))
            {
                return;
            }

            _selectedPrintType = value;
            OnPropertyChanged();
            InvalidatePreview();
            OnPropertyChanged(nameof(CanPrint));
        }
    }

    public int SelectedIdsPerPage
    {
        get => _selectedIdsPerPage;
        set
        {
            if (_selectedIdsPerPage == value)
            {
                return;
            }

            _selectedIdsPerPage = value;
            OnPropertyChanged();
            InvalidatePreview();
            OnPropertyChanged(nameof(CanPrint));
        }
    }

    public string? SelectedPrinter
    {
        get => _selectedPrinter;
        set
        {
            if (string.Equals(_selectedPrinter, value, StringComparison.Ordinal))
            {
                return;
            }

            _selectedPrinter = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(CanPrint));
        }
    }

    public PaperSizeOption SelectedPaperSize
    {
        get => _selectedPaperSize;
        set
        {
            if (Equals(_selectedPaperSize, value))
            {
                return;
            }

            _selectedPaperSize = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(PrintPreviewTitle));
            InvalidatePreview();
            OnPropertyChanged(nameof(CanPrint));
        }
    }

    public string SelectedPaperOrientation
    {
        get => _selectedPaperOrientation;
        set
        {
            if (string.Equals(_selectedPaperOrientation, value, StringComparison.Ordinal))
            {
                return;
            }

            _selectedPaperOrientation = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(PrintPreviewTitle));
            InvalidatePreview();
            OnPropertyChanged(nameof(CanPrint));
        }
    }

    public string SelectedIdPlacement
    {
        get => _selectedIdPlacement;
        set
        {
            if (string.Equals(_selectedIdPlacement, value, StringComparison.Ordinal))
            {
                return;
            }

            _selectedIdPlacement = value;
            OnPropertyChanged();
            InvalidatePreview();
            OnPropertyChanged(nameof(CanPrint));
        }
    }

    public string SpacingBetweenIdsCm
    {
        get => _spacingBetweenIdsCm;
        set
        {
            if (string.Equals(_spacingBetweenIdsCm, value, StringComparison.Ordinal))
            {
                return;
            }

            _spacingBetweenIdsCm = value;
            OnPropertyChanged();
            InvalidatePreview();
            OnPropertyChanged(nameof(CanPrint));
        }
    }

    public double PreviewZoom
    {
        get => _previewZoom;
        set
        {
            _previewZoom = Math.Clamp(value, 0.25, 3.0);
            OnPropertyChanged();
            OnPropertyChanged(nameof(PreviewZoomPercent));
        }
    }

    public string PreviewZoomPercent => $"{PreviewZoom * 100:0}%";
    public string PrintPreviewTitle => "Print Preview";
    public string PageCountText => SelectedPreviewPage is null
        ? $"Page {SelectedPageNumber} of {Math.Max(PreviewPages.Count, 1)}"
        : $"Page {SelectedPageNumber} of {Math.Max(PreviewPages.Count, 1)} - {SelectedPreviewPage.SideLabel}";
    public bool CanGoPreviousPage => PreviewPages.Count > 1 && SelectedPageNumber > 1;
    public bool CanGoNextPage => PreviewPages.Count > 1 && SelectedPageNumber < PreviewPages.Count;
    public bool CanPrint =>
        !IsPreviewLoading &&
        PreviewPages.Count > 0 &&
        SelectedPreviewPage?.Image is not null &&
        Students.Any(item => item.IsSelected) &&
        SelectedTemplate is not null &&
        !string.IsNullOrWhiteSpace(SelectedPrintType) &&
        !string.IsNullOrWhiteSpace(SelectedPrinter) &&
        SelectedPaperSize is not null &&
        !string.IsNullOrWhiteSpace(SelectedPaperOrientation) &&
        TryGetSpacing(out _);

    public PrintPreviewPage? SelectedPreviewPage
    {
        get => _selectedPreviewPage;
        set
        {
            _selectedPreviewPage = value;
            if (value is not null && _selectedPageNumber != value.PageNumber)
            {
                _selectedPageNumber = value.PageNumber;
                OnPropertyChanged(nameof(SelectedPageNumber));
            }

            OnPropertyChanged();
            NotifyPageNavigationChanged();
            if (!_suppressPageRender && value is not null)
            {
                QueuePreviewWindowRender(value.PageNumber);
            }
        }
    }

    public int SelectedPageNumber
    {
        get => _selectedPageNumber;
        set
        {
            if (PreviewPages.Count == 0)
            {
                _selectedPageNumber = 1;
                OnPropertyChanged();
                NotifyPageNavigationChanged();
                return;
            }

            var safeValue = Math.Clamp(value, 1, PreviewPages.Count);
            if (_selectedPageNumber == safeValue)
            {
                return;
            }

            _selectedPageNumber = safeValue;
            _selectedPreviewPage = PreviewPages.FirstOrDefault(page => page.PageNumber == safeValue) ?? PreviewPages.FirstOrDefault();
            OnPropertyChanged();
            OnPropertyChanged(nameof(SelectedPreviewPage));
            NotifyPageNavigationChanged();
            if (!_suppressPageRender)
            {
                QueuePreviewWindowRender(safeValue);
            }
        }
    }

    public string StatusMessage
    {
        get => _statusMessage;
        private set
        {
            _statusMessage = value;
            OnPropertyChanged();
        }
    }

    private void LoadData()
    {
        Students.Clear();
        foreach (var student in StudentService.GetAllStudents().Where(student => !string.Equals(student.RecordStatus, "Archived", StringComparison.OrdinalIgnoreCase)))
        {
            var selectableStudent = new SelectableStudent(student);
            selectableStudent.PropertyChanged += (_, args) =>
            {
                if (args.PropertyName == nameof(SelectableStudent.IsSelected))
                {
                    InvalidatePreview();
                    OnPropertyChanged(nameof(SelectedCountText));
                    OnPropertyChanged(nameof(CanPrint));
                }
            };
            Students.Add(selectableStudent);
        }

        Templates.Clear();
        foreach (var template in TemplateService.GetActiveTemplates())
        {
            Templates.Add(template);
        }

        var savedTemplateId = SettingsService.GetSetting("DefaultTemplateId");
        SelectedTemplate = int.TryParse(savedTemplateId, out var templateId)
            ? Templates.FirstOrDefault(template => template.Id == templateId) ?? Templates.FirstOrDefault(template => template.IsDefault == 1) ?? Templates.FirstOrDefault()
            : Templates.FirstOrDefault(template => template.IsDefault == 1) ?? Templates.FirstOrDefault();

        SchoolYears.Clear();
        SchoolYears.Add("All");
        foreach (var schoolYear in Students.Select(item => item.Student.SchoolYear).Where(value => !string.IsNullOrWhiteSpace(value)).Select(value => value!).Distinct().OrderByDescending(value => value))
        {
            SchoolYears.Add(schoolYear);
        }

        YearLevels.Clear();
        YearLevels.Add("All");
        YearLevels.Add("Grade 11");
        YearLevels.Add("Grade 12");

        Printers.Clear();
        foreach (var printer in DirectPrintService.GetInstalledPrinters())
        {
            Printers.Add(printer);
        }

        var savedPrinter = SettingsService.GetSetting("DefaultPrinter");
        var systemDefaultPrinter = DirectPrintService.GetDefaultPrinter();
        SelectedPrinter = !string.IsNullOrWhiteSpace(savedPrinter) && Printers.Contains(savedPrinter)
            ? savedPrinter
            : !string.IsNullOrWhiteSpace(systemDefaultPrinter) && Printers.Contains(systemDefaultPrinter)
                ? systemDefaultPrinter
                : Printers.FirstOrDefault();

        RefreshSections();
        ApplyStudentFilter();
        SelectPendingPrintStudent();
    }

    private void RefreshSections()
    {
        var currentSection = SelectedSection;
        Sections.Clear();
        Sections.Add("All");

        foreach (var section in GetMatchingSections().Where(value => !string.IsNullOrWhiteSpace(value)).Select(value => value!).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(value => value))
        {
            Sections.Add(section);
        }

        SelectedSection = Sections.Contains(currentSection) ? currentSection : "All";
    }

    private void ApplyStudentFilter()
    {
        FilteredStudents.Clear();

        var filtered = Students.AsEnumerable();
        if (SelectedSchoolYear != "All")
        {
            filtered = filtered.Where(item => string.Equals(item.Student.SchoolYear, SelectedSchoolYear, StringComparison.OrdinalIgnoreCase));
        }

        if (SelectedYearLevel != "All")
        {
            filtered = filtered.Where(item => StudentHasYearLevel(item.Student, SelectedYearLevel));
        }

        if (SelectedSection != "All")
        {
            filtered = filtered.Where(item => StudentHasSection(item.Student, SelectedYearLevel, SelectedSection));
        }

        if (!string.IsNullOrWhiteSpace(StudentSearchText))
        {
            filtered = filtered.Where(item =>
                item.Student.Lrn.Contains(StudentSearchText, StringComparison.OrdinalIgnoreCase) ||
                item.Student.Fullname.Contains(StudentSearchText, StringComparison.OrdinalIgnoreCase));
        }

        foreach (var item in filtered
                     .OrderBy(item => StudentNameSorter.SortKey(item.Student.Fullname))
                     .ThenBy(item => item.Student.Fullname)
                     .Take(500))
        {
            FilteredStudents.Add(item);
        }

        OnPropertyChanged(nameof(SelectedCountText));
    }

    private void SelectPendingPrintStudent()
    {
        var pendingLrn = SettingsService.GetSetting("PendingPrintStudentLrn");
        if (string.IsNullOrWhiteSpace(pendingLrn))
        {
            return;
        }

        var match = Students.FirstOrDefault(item => string.Equals(item.Student.Lrn, pendingLrn, StringComparison.OrdinalIgnoreCase));
        if (match is null)
        {
            return;
        }

        match.IsSelected = true;
        StudentSearchText = pendingLrn;
        SettingsService.SetSetting("PendingPrintStudentLrn", null);
        OnPropertyChanged(nameof(SelectedCountText));
        StatusMessage = $"Selected {match.Fullname} for print preview.";
    }

    private void BackToStudentRecords()
    {
        if (!NavigationContextService.HasStudentRecordsContext)
        {
            StatusMessage = "There is no previous Student Records screen to return to.";
            OnPropertyChanged(nameof(HasStudentRecordsReturnContext));
            return;
        }

        _navigateTo?.Invoke("students");
    }

    public string SelectedCountText => $"{Students.Count(item => item.IsSelected)} selected";

    public void ToggleStudentSelection(SelectableStudent student, bool rangeSelection)
    {
        var currentIndex = FilteredStudents.IndexOf(student);
        if (currentIndex < 0)
        {
            return;
        }

        if (rangeSelection && _lastClickedStudentIndex >= 0 && _lastClickedStudentIndex < FilteredStudents.Count)
        {
            var start = Math.Min(_lastClickedStudentIndex, currentIndex);
            var end = Math.Max(_lastClickedStudentIndex, currentIndex);
            for (var index = start; index <= end; index++)
            {
                FilteredStudents[index].IsSelected = true;
            }
        }
        else
        {
            student.IsSelected = !student.IsSelected;
        }

        _lastClickedStudentIndex = currentIndex;
        OnPropertyChanged(nameof(SelectedCountText));
        OnPropertyChanged(nameof(CanPrint));
    }

    public void SetStudentPrintSelection(SelectableStudent student, bool selected)
    {
        student.IsSelected = selected;
        OnPropertyChanged(nameof(SelectedCountText));
        OnPropertyChanged(nameof(CanPrint));
    }

    private void ClearPreview()
    {
        CancelPreviewWork();
        ClearPreviewState();
        StatusMessage = "Preview cleared. Your selected students are still checked.";
    }

    private void InvalidatePreview()
    {
        CancelPreviewWork();
        if (PreviewPages.Count == 0 && SelectedPreviewPage is null)
        {
            return;
        }

        ClearPreviewState();
        StatusMessage = "Print settings changed. Please generate the print preview again before printing.";
    }

    private void ClearPreviewState()
    {
        foreach (var page in PreviewPages)
        {
            page.Image = null;
        }

        _previewJob = null;
        PreviewPages.Clear();
        _suppressPageRender = true;
        try
        {
            SelectedPreviewPage = null;
            SelectedPageNumber = 1;
        }
        finally
        {
            _suppressPageRender = false;
        }

        IsPreviewLoading = false;
        OnPropertyChanged(nameof(CachedPreviewBitmapCount));
        OnPropertyChanged(nameof(CanPrint));
        NotifyPageNavigationChanged();
    }

    private void CancelPreviewWork()
    {
        _previewVersion++;
        _pageRenderCancellation?.Cancel();
        _pageRenderCancellation?.Dispose();
        _pageRenderCancellation = null;
        _previewCancellation?.Cancel();
        _previewCancellation?.Dispose();
        _previewCancellation = null;
    }

    private void GoToPreviousPage()
    {
        if (CanGoPreviousPage)
        {
            SelectedPageNumber--;
        }
    }

    private void GoToNextPage()
    {
        if (CanGoNextPage)
        {
            SelectedPageNumber++;
        }
    }

    internal async Task NavigateToPreviewPageAsync(int pageNumber)
    {
        if (_previewJob is null || _previewCancellation is null || PreviewPages.Count == 0)
        {
            return;
        }

        var safePageNumber = Math.Clamp(pageNumber, 1, PreviewPages.Count);
        _suppressPageRender = true;
        try
        {
            SelectedPageNumber = safePageNumber;
            SelectedPreviewPage = PreviewPages[safePageNumber - 1];
        }
        finally
        {
            _suppressPageRender = false;
        }

        await RenderPreviewWindowAsync(safePageNumber, _previewVersion, _previewCancellation.Token);
    }

    private void NotifyPageNavigationChanged()
    {
        OnPropertyChanged(nameof(PageCountText));
        OnPropertyChanged(nameof(CanGoPreviousPage));
        OnPropertyChanged(nameof(CanGoNextPage));
    }

    public async Task GeneratePreviewAsync()
    {
        CancelPreviewWork();
        ClearPreviewState();

        var selectedStudents = Students.Where(item => item.IsSelected).Select(item => item.Student).ToList();
        if (selectedStudents.Count == 0)
        {
            ShowPrintWarning("Please select at least one student before generating the print preview.");
            return;
        }

        if (SelectedTemplate is null)
        {
            ShowPrintWarning("Please select a template before generating the print preview.");
            return;
        }

        if (string.IsNullOrWhiteSpace(SelectedPrintType))
        {
            ShowPrintWarning("Please select a print type before generating the print preview.");
            return;
        }

        if (SelectedPaperSize is null)
        {
            ShowPrintWarning("Please select a paper size before generating the print preview.");
            return;
        }

        if (string.IsNullOrWhiteSpace(SelectedPaperOrientation))
        {
            ShowPrintWarning("Please select a paper orientation before generating the print preview.");
            return;
        }

        if (!TryGetSpacing(out var spacingCm))
        {
            ShowPrintWarning("Please enter a valid spacing between IDs. Use a number greater than 0, such as 4.");
            return;
        }

        if (SelectedIdsPerPage < 1 || SelectedIdsPerPage > 10)
        {
            ShowPrintWarning("Please select IDs per page from 1 to 10.");
            return;
        }

        var version = _previewVersion;
        _previewCancellation = new CancellationTokenSource();
        var cancellationToken = _previewCancellation.Token;
        IsPreviewLoading = true;
        StatusMessage = "Preparing print preview...";

        try
        {
            var template = SelectedTemplate;
            var printType = SelectedPrintType;
            var idsPerPage = SelectedIdsPerPage;
            var paperSize = SelectedPaperSize;
            var paperOrientation = SelectedPaperOrientation;
            var idPlacement = SelectedIdPlacement;

            var preparation = await Task.Run(() =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                var validation = TemplateRendererService.ValidateTemplate(template);
                if (!validation.IsValid)
                {
                    return new PreviewPreparation(validation, new List<PrintPreviewPage>());
                }

                var includeFront = printType is "Print Front Only" or "Print Front and Back";
                var includeBack = printType is "Print Back Only" or "Print Front and Back";
                var frontIsPortrait = includeFront && TemplateRendererService.IsTemplateSidePortrait(template, "Front");
                var backIsPortrait = includeBack && TemplateRendererService.IsTemplateSidePortrait(template, "Back");
                cancellationToken.ThrowIfCancellationRequested();
                var descriptors = PrintLayoutService.CreatePreviewPageDescriptors(
                    selectedStudents.Count,
                    printType,
                    idsPerPage,
                    paperSize,
                    paperOrientation,
                    idPlacement,
                    spacingCm,
                    frontIsPortrait,
                    backIsPortrait);
                return new PreviewPreparation(validation, descriptors);
            }, cancellationToken);

            if (version != _previewVersion || cancellationToken.IsCancellationRequested)
            {
                return;
            }

            if (!preparation.Validation.IsValid)
            {
                ShowPrintError("The selected template cannot be rendered.", preparation.Validation.Message);
                return;
            }

            _previewJob = new PreviewJob(
                selectedStudents,
                template,
                printType,
                idsPerPage,
                paperSize,
                paperOrientation,
                idPlacement,
                spacingCm,
                preparation.Pages);

            foreach (var page in preparation.Pages)
            {
                PreviewPages.Add(page);
            }

            _suppressPageRender = true;
            try
            {
                SelectedPreviewPage = PreviewPages.FirstOrDefault();
                SelectedPageNumber = SelectedPreviewPage?.PageNumber ?? 1;
            }
            finally
            {
                _suppressPageRender = false;
            }

            OnPropertyChanged(nameof(CanPrint));
            NotifyPageNavigationChanged();
            await RenderPreviewWindowAsync(SelectedPageNumber, version, cancellationToken);

            if (version != _previewVersion || cancellationToken.IsCancellationRequested || SelectedPreviewPage?.Image is null)
            {
                return;
            }

            var debugInfo = SelectedPreviewPage.DebugInfo;
            StatusMessage = $"Preview ready: {selectedStudents.Count} student(s), {PreviewPages.Count} {paperSize.Name} page(s). Template: {template.TemplateName}. {debugInfo}";
            AuditLogService.Record("PrintPreviewGenerated", "Printing", AuditLogService.ResultSuccess, $"Virtualized print preview generated for {selectedStudents.Count:N0} student(s) using template '{template.TemplateName}'.", "Template", template.Id.ToString());
            PreviewGenerated?.Invoke(this, EventArgs.Empty);
        }
        catch (InvalidOperationException ex)
        {
            ShowPrintWarning(ex.Message);
        }
        catch (OperationCanceledException)
        {
            // Settings or selection changed while a preview was being prepared.
        }
        catch (Exception ex)
        {
            DiagnosticLogService.Error(nameof(IdPreviewPrintingViewModel), nameof(GeneratePreviewAsync), "Preview generation failed.", null, ex);
            ShowPrintError("The print preview could not be generated.", ex.Message);
        }
        finally
        {
            if (version == _previewVersion)
            {
                IsPreviewLoading = false;
            }
        }
    }

    private async Task RefreshTemplatePreviewAsync()
    {
        await GeneratePreviewAsync();
        if (PreviewPages.Count > 0)
        {
            StatusMessage += " Template preview refreshed from the latest JSON layout files.";
        }
    }

    private void QueuePreviewWindowRender(int pageNumber)
    {
        if (_previewJob is null || _previewCancellation is null)
        {
            return;
        }

        _ = RenderPreviewWindowSafelyAsync(pageNumber, _previewVersion, _previewCancellation.Token);
    }

    private async Task RenderPreviewWindowSafelyAsync(int pageNumber, int version, CancellationToken previewToken)
    {
        try
        {
            IsPreviewLoading = true;
            await RenderPreviewWindowAsync(pageNumber, version, previewToken);
            if (version == _previewVersion && !previewToken.IsCancellationRequested)
            {
                StatusMessage = $"Showing page {pageNumber:N0} of {PreviewPages.Count:N0}. Up to {PreviewBitmapCacheLimit} page bitmap(s) are retained.";
            }
        }
        catch (OperationCanceledException)
        {
            // A newer page or preview job superseded this render.
        }
        catch (Exception ex)
        {
            if (version == _previewVersion)
            {
                DiagnosticLogService.Error(nameof(IdPreviewPrintingViewModel), nameof(RenderPreviewWindowSafelyAsync), "Preview page rendering failed.", null, ex);
                StatusMessage = "The selected preview page could not be rendered.";
            }
        }
        finally
        {
            if (version == _previewVersion)
            {
                IsPreviewLoading = false;
            }
        }
    }

    private async Task RenderPreviewWindowAsync(int pageNumber, int version, CancellationToken previewToken)
    {
        var job = _previewJob;
        if (job is null || job.Pages.Count == 0)
        {
            return;
        }

        _pageRenderCancellation?.Cancel();
        _pageRenderCancellation?.Dispose();
        _pageRenderCancellation = CancellationTokenSource.CreateLinkedTokenSource(previewToken);
        var token = _pageRenderCancellation.Token;

        var pageNumbers = new[] { pageNumber, pageNumber - 1, pageNumber + 1 }
            .Where(number => number >= 1 && number <= job.Pages.Count)
            .Distinct()
            .Take(PreviewBitmapCacheLimit)
            .ToArray();
        var retainedNumbers = pageNumbers.ToHashSet();

        foreach (var page in job.Pages.Where(page => !retainedNumbers.Contains(page.PageNumber)))
        {
            page.Image = null;
        }
        OnPropertyChanged(nameof(CachedPreviewBitmapCount));

        foreach (var number in pageNumbers)
        {
            token.ThrowIfCancellationRequested();
            var descriptor = job.Pages[number - 1];
            if (descriptor.Image is not null)
            {
                continue;
            }

            var renderedPage = await Task.Run(() => RenderJobPage(job, descriptor, token), token);
            token.ThrowIfCancellationRequested();
            if (version != _previewVersion || !ReferenceEquals(job, _previewJob))
            {
                return;
            }

            descriptor.Image = renderedPage.Image;
            OnPropertyChanged(nameof(CachedPreviewBitmapCount));
        }

        if (CachedPreviewBitmapCount > PreviewBitmapCacheLimit)
        {
            throw new InvalidOperationException("The preview bitmap cache exceeded its configured limit.");
        }
    }

    private static PrintPreviewPage RenderJobPage(PreviewJob job, PrintPreviewPage descriptor, CancellationToken cancellationToken)
    {
        var cards = new List<RenderedIdCard>(descriptor.StudentCount);
        foreach (var student in job.Students.Skip(descriptor.StudentStartIndex).Take(descriptor.StudentCount))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var rendered = TemplateRendererService.RenderTemplateSide(job.Template, student, descriptor.SideLabel);
            cards.Add(new RenderedIdCard
            {
                Student = student,
                FrontImage = rendered.FrontImage,
                BackImage = rendered.BackImage,
                WarningMessage = rendered.WarningMessage
            });
        }

        cancellationToken.ThrowIfCancellationRequested();
        return PrintLayoutService.RenderPreviewPage(
            cards,
            descriptor,
            job.PaperSize,
            job.PaperOrientation,
            job.IdPlacement,
            job.SpacingCm);
    }

    private static System.Windows.Documents.DocumentPage RenderJobPrintPage(
        PreviewJob job,
        PrintPreviewPage descriptor,
        CancellationToken cancellationToken)
    {
        var cards = new List<RenderedIdCard>(descriptor.StudentCount);
        foreach (var student in job.Students.Skip(descriptor.StudentStartIndex).Take(descriptor.StudentCount))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var rendered = TemplateRendererService.RenderTemplateSide(
                job.Template,
                student,
                descriptor.SideLabel,
                PrintRenderOptions.FinalPrint);
            cards.Add(new RenderedIdCard
            {
                Student = student,
                FrontImage = rendered.FrontImage,
                BackImage = rendered.BackImage,
                WarningMessage = rendered.WarningMessage
            });
        }

        cancellationToken.ThrowIfCancellationRequested();
        return PrintLayoutService.RenderPrintPage(cards, descriptor);
    }

    private void Print()
    {
        var selectedStudents = Students.Where(item => item.IsSelected).Select(item => item.Student).ToList();
        if (selectedStudents.Count == 0)
        {
            ShowPrintWarning("Please select at least one student before printing.");
            return;
        }

        if (SelectedTemplate is null)
        {
            ShowPrintWarning("Please select a template before printing.");
            return;
        }

        if (string.IsNullOrWhiteSpace(SelectedPrintType))
        {
            ShowPrintWarning("Please select a print type before printing.");
            return;
        }

        if (string.IsNullOrWhiteSpace(SelectedPrinter))
        {
            ShowPrintWarning("Please select a printer before printing.");
            return;
        }

        if (SelectedPaperSize is null)
        {
            ShowPrintWarning("Please select a paper size before printing.");
            return;
        }

        if (string.IsNullOrWhiteSpace(SelectedPaperOrientation))
        {
            ShowPrintWarning("Please select a paper orientation before printing.");
            return;
        }

        if (!TryGetSpacing(out _))
        {
            ShowPrintWarning("Please enter a valid spacing between IDs. Use a number greater than 0, such as 4.");
            return;
        }

        var validation = TemplateRendererService.ValidateTemplate(SelectedTemplate);
        if (!validation.IsValid)
        {
            ShowPrintError("The selected template cannot be printed.", validation.Message);
            return;
        }

        if (PreviewPages.Count == 0 || _previewJob is null)
        {
            ShowPrintWarning("Please generate and check the print preview before printing.");
            return;
        }

        var photoWarning = BuildPhotoWarning(selectedStudents);
        if (!string.IsNullOrWhiteSpace(photoWarning))
        {
            var answer = DialogService.ShowConfirmation(
                "Photo Warning Before Printing",
                photoWarning,
                "You can still print, but it is better to crop or replace photos first if the ID photo does not look correct.",
                "Print Anyway",
                "Cancel",
                DialogType.Warning);

            if (!answer.Confirmed)
            {
                StatusMessage = "Printing cancelled. You can crop or replace photos before trying again.";
                return;
            }
        }

        try
        {
            _pageRenderCancellation?.Cancel();
            var printJob = _previewJob;
            StatusMessage = $"Preparing {PrintRenderOptions.FinalPrintDpi:0}-DPI print job. Pages will render on demand.";
            var printResult = DirectPrintService.PrintPagesOnDemand(
                printJob.Pages,
                pageIndex => RenderJobPrintPage(printJob, printJob.Pages[pageIndex], CancellationToken.None),
                SelectedPrinter,
                "School ID Print Job");
            if (!printResult.Submitted)
            {
                StatusMessage = printResult.Cancelled ? "Printing cancelled." : printResult.Message;
                AuditLogService.Record("CardsPrinted", "Printing", AuditLogService.ResultCancelled, printResult.Message, "Printer", SelectedPrinter);
                return;
            }

            foreach (var student in selectedStudents)
            {
                PrintLogService.AddPrintLog(new PrintLog
                {
                    StudentLrn = student.Lrn,
                    StudentName = student.Fullname,
                    Facilitator = "System",
                    TemplateUsed = SelectedTemplate.TemplateName,
                    PrintType = SelectedPrintType,
                    IdsPerPage = SelectedIdsPerPage,
                    PrintedAt = DateTime.UtcNow.ToString("O")
                });
            }

            StatusMessage = string.IsNullOrWhiteSpace(printResult.Message)
                ? $"Print job sent at {PrintRenderOptions.FinalPrintDpi:0} DPI."
                : $"Print job sent at {PrintRenderOptions.FinalPrintDpi:0} DPI. {printResult.Message}";
            AuditLogService.Record("CardsPrinted", "Printing", AuditLogService.ResultSuccess, $"Cards printed for {selectedStudents.Count:N0} student(s).", "Printer", SelectedPrinter);
            DialogService.ShowSuccess(
                "Print Job Sent",
                "Print job sent to printer at exact physical size.",
                string.IsNullOrWhiteSpace(printResult.Message)
                    ? $"Sent {selectedStudents.Count} selected ID(s) using {PrintRenderOptions.FinalPrintDpi:0}-DPI card rendering."
                    : $"Sent {selectedStudents.Count} selected ID(s) using {PrintRenderOptions.FinalPrintDpi:0}-DPI card rendering. {printResult.Message}");
        }
        catch (Exception ex)
        {
            StatusMessage = "Printing failed. Please check your printer connection and settings.";
            AuditLogService.Record("CardsPrinted", "Printing", AuditLogService.ResultFailure, "Card printing failed. See diagnostic logs for details.", "Printer", SelectedPrinter);
            DiagnosticLogService.Error(nameof(IdPreviewPrintingViewModel), nameof(Print), "Printing failed.", null, ex);
            DialogService.ShowError(
                "Printing Failed",
                "Printing failed. Please check your printer connection and settings.",
                ex.Message);
        }
    }

    private bool TryGetSpacing(out double spacingCm)
    {
        return double.TryParse(SpacingBetweenIdsCm, out spacingCm) && spacingCm > 0;
    }

    private void ShowPrintWarning(string message)
    {
        StatusMessage = message;
        DialogService.ShowWarning("Printing", message);
    }

    private void ShowPrintError(string mainMessage, string details)
    {
        StatusMessage = $"{mainMessage} {details}";
        DialogService.ShowError("Template Error", mainMessage, details);
    }

    private static string BuildPhotoWarning(IReadOnlyList<Student> students)
    {
        var noPhotoCount = students.Count(student =>
            string.IsNullOrWhiteSpace(student.PhotoProcessedPath) &&
            string.IsNullOrWhiteSpace(student.PhotoOriginalPath));
        var originalOnlyCount = students.Count(student =>
            string.IsNullOrWhiteSpace(student.PhotoProcessedPath) &&
            !string.IsNullOrWhiteSpace(student.PhotoOriginalPath));

        var parts = new List<string>();
        if (noPhotoCount > 0)
        {
            parts.Add($"{noPhotoCount} selected student(s) have no photo.");
        }

        if (originalOnlyCount > 0)
        {
            parts.Add($"{originalOnlyCount} selected student(s) have only an original photo and no cropped/processed photo.");
        }

        return string.Join(" ", parts);
    }

    private IEnumerable<string?> GetMatchingSections()
    {
        foreach (var item in Students)
        {
            var student = item.Student;
            if (SelectedSchoolYear != "All" && !string.Equals(student.SchoolYear, SelectedSchoolYear, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (SelectedYearLevel is "All" or "Grade 11") yield return student.Y1Section;
            if (SelectedYearLevel is "All" or "Grade 12") yield return student.Y2Section;
        }
    }

    private static bool StudentHasYearLevel(Student student, string yearLevel)
    {
        return yearLevel switch
        {
            "Grade 11" => !string.IsNullOrWhiteSpace(student.Year1) || !string.IsNullOrWhiteSpace(student.Y1Section),
            "Grade 12" => !string.IsNullOrWhiteSpace(student.Year2) || !string.IsNullOrWhiteSpace(student.Y2Section),
            _ => true
        };
    }

    private static bool StudentHasSection(Student student, string yearLevel, string section)
    {
        if (yearLevel == "All")
        {
            return string.Equals(student.Y1Section, section, StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(student.Y2Section, section, StringComparison.OrdinalIgnoreCase);
        }

        return yearLevel switch
        {
            "Grade 11" => string.Equals(student.Y1Section, section, StringComparison.OrdinalIgnoreCase),
            "Grade 12" => string.Equals(student.Y2Section, section, StringComparison.OrdinalIgnoreCase),
            _ => true
        };
    }

    private sealed record PreviewPreparation(
        TemplateValidationResult Validation,
        IReadOnlyList<PrintPreviewPage> Pages);

    private sealed record PreviewJob(
        IReadOnlyList<Student> Students,
        IdTemplate Template,
        string PrintType,
        int IdsPerPage,
        PaperSizeOption PaperSize,
        string PaperOrientation,
        string IdPlacement,
        double SpacingCm,
        IReadOnlyList<PrintPreviewPage> Pages);
}
