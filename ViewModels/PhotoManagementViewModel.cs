using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;
using OpenCvSharp;
using SchoolIdManagementSystem.Helpers;
using SchoolIdManagementSystem.Models;
using SchoolIdManagementSystem.Services;
using SchoolIdManagementSystem.Views;

namespace SchoolIdManagementSystem.ViewModels;

public sealed class PhotoManagementViewModel : ViewModelBase
{
    private readonly Action<string>? _navigateTo;
    private string _selectedFolder = "No photo folder selected yet.";
    private string _statusMessage = "Select a photo folder, then start Auto Match & Crop.";
    private string _autoMatchStateTitle = "Select a photo folder to begin.";
    private string _autoMatchStateDescription = "Choose a folder containing JPG, JPEG, or PNG photos named by student LRN.";
    private string _selectedPhotoStatusFilter = "All";
    private int _selectedTabIndex;
    private int _photoRefreshToken;
    private string _webcamSearchText = string.Empty;
    private string? _selectedWebcamSchoolYear;
    private string? _selectedWebcamYearLevel;
    private string? _selectedWebcamSection;
    private string? _selectedWebcamStudentYearLevel;
    private string? _selectedWebcamStudentSection;
    private Student? _selectedWebcamStudent;
    private WebcamDevice? _selectedWebcamDevice;
    private ImageSource? _cameraPreviewSource;
    private string? _capturedWebcamPhotoPath;
    private bool _isCameraRunning;
    private bool _isBatchProcessing;
    private int _batchExecutionGate;
    private CancellationTokenSource? _activeBatchCancellation;
    private readonly Func<string, CancellationToken, IProgress<PhotoBatchProgress>?, Task<PhotoBatchResult>> _batchProcessor;
    private readonly RelayCommand _selectFolderCommand;
    private readonly AsyncRelayCommand _startAutoMatchCropCommand;
    private readonly RelayCommand _cancelBatchCommand;
    private readonly RelayCommand _editCropCommand;
    private readonly RelayCommand _replacePhotoCommand;
    private readonly RelayCommand _proceedToCropCommand;
    private readonly RelayCommand _openSelectedCropEditorCommand;
    private readonly Func<CancellationToken, Task<IReadOnlyList<int>>> _webcamDetector;
    private readonly AsyncRelayCommand _refreshWebcamDevicesCommand;
    private readonly RelayCommand _initializeCameraCommand;
    private CancellationTokenSource? _webcamDetectionCancellation;
    private int _webcamDetectionGate;
    private bool _isDetectingWebcams;
    private bool _webcamDetectionAttempted;
    private PhotoMatchSummary _matchSummary = new();
    private SmartCropSummary _cropSummary = new();
    private readonly WebcamCaptureService _webcamService = new();
    private readonly DispatcherTimer _cameraTimer;

    public PhotoManagementViewModel(Action<string>? navigateTo = null)
        : this(navigateTo, PhotoBatchService.ProcessFolderAsync, loadInitialData: true, token => WebcamCaptureService.DetectDeviceIndexesAsync(token))
    {
    }

    internal PhotoManagementViewModel(
        Action<string>? navigateTo,
        Func<string, CancellationToken, IProgress<PhotoBatchProgress>?, Task<PhotoBatchResult>> batchProcessor,
        bool loadInitialData,
        Func<CancellationToken, Task<IReadOnlyList<int>>>? webcamDetector = null)
    {
        _navigateTo = navigateTo;
        _batchProcessor = batchProcessor;
        _webcamDetector = webcamDetector ?? (token => WebcamCaptureService.DetectDeviceIndexesAsync(token));
        PhotoCards = new ObservableCollection<SmartCropResultRow>();
        FilteredPhotoCards = new ObservableCollection<SmartCropResultRow>();
        WebcamSchoolYears = new ObservableCollection<string>();
        WebcamYearLevels = new ObservableCollection<string>();
        WebcamSections = new ObservableCollection<string>();
        WebcamStudents = new ObservableCollection<Student>();
        FilteredWebcamStudents = new ObservableCollection<Student>();
        WebcamSectionStudents = new ObservableCollection<Student>();
        WebcamDevices = new ObservableCollection<WebcamDevice>();
        PhotoStatusFilters = new ObservableCollection<string>
        {
            "All",
            "No Photo",
            "Cropped",
            "Needs Manual Fix",
            "Manual"
        };

        _selectFolderCommand = new RelayCommand(_ => SelectFolder(), _ => !IsBatchProcessing);
        _startAutoMatchCropCommand = new AsyncRelayCommand(
            _ => StartAutoMatchAndCropAsync(),
            _ => !IsBatchProcessing,
            HandleBatchCommandException);
        _cancelBatchCommand = new RelayCommand(_ => CancelActiveBatch(), _ => IsBatchProcessing);
        SelectFolderCommand = _selectFolderCommand;
        StartAutoMatchCropCommand = _startAutoMatchCropCommand;
        CancelBatchCommand = _cancelBatchCommand;
        _editCropCommand = new RelayCommand(parameter => EditCrop(parameter as SmartCropResultRow), _ => !IsBatchProcessing);
        _replacePhotoCommand = new RelayCommand(ReplacePhoto, _ => !IsBatchProcessing);
        EditCropCommand = _editCropCommand;
        ReplacePhotoCommand = _replacePhotoCommand;
        _refreshWebcamDevicesCommand = new AsyncRelayCommand(
            _ => DetectWebcamDevicesAsync(forceRefresh: true),
            _ => !IsDetectingWebcams,
            HandleWebcamDetectionException);
        _initializeCameraCommand = new RelayCommand(_ => InitializeCamera(), _ => !IsDetectingWebcams && SelectedWebcamDevice is not null);
        RefreshWebcamDevicesCommand = _refreshWebcamDevicesCommand;
        InitializeCameraCommand = _initializeCameraCommand;
        CapturePhotoCommand = new RelayCommand(_ => CaptureWebcamPhoto());
        RetakePhotoCommand = new RelayCommand(_ => RetakeWebcamPhoto());
        _proceedToCropCommand = new RelayCommand(_ => ProceedWithWebcamPhoto(), _ => !IsBatchProcessing);
        _openSelectedCropEditorCommand = new RelayCommand(_ => OpenSelectedCropEditor(), _ => !IsBatchProcessing);
        ProceedToCropCommand = _proceedToCropCommand;
        OpenSelectedCropEditorCommand = _openSelectedCropEditorCommand;
        ClearWebcamStudentSelectionCommand = new RelayCommand(_ => ClearWebcamStudentSelection());
        OpenStudentRecordsCommand = new RelayCommand(_ => OpenStudentRecords());

        _cameraTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(80)
        };
        _cameraTimer.Tick += (_, _) => UpdateCameraFrame();

        if (loadInitialData)
        {
            LoadPhotoManagementData();
        }
    }

    public ObservableCollection<SmartCropResultRow> PhotoCards { get; }
    public ObservableCollection<SmartCropResultRow> FilteredPhotoCards { get; }
    public ObservableCollection<string> WebcamSchoolYears { get; }
    public ObservableCollection<string> WebcamYearLevels { get; }
    public ObservableCollection<string> WebcamSections { get; }
    public ObservableCollection<Student> WebcamStudents { get; }
    public ObservableCollection<Student> FilteredWebcamStudents { get; }
    public ObservableCollection<Student> WebcamSectionStudents { get; }
    public ObservableCollection<WebcamDevice> WebcamDevices { get; }
    public ObservableCollection<string> PhotoStatusFilters { get; }

    public ICommand SelectFolderCommand { get; }
    public ICommand StartAutoMatchCropCommand { get; }
    public ICommand CancelBatchCommand { get; }
    public ICommand EditCropCommand { get; }
    public ICommand ReplacePhotoCommand { get; }
    public ICommand RefreshWebcamDevicesCommand { get; }
    public ICommand InitializeCameraCommand { get; }
    public ICommand CapturePhotoCommand { get; }
    public ICommand RetakePhotoCommand { get; }
    public ICommand ProceedToCropCommand { get; }
    public ICommand OpenSelectedCropEditorCommand { get; }
    public ICommand ClearWebcamStudentSelectionCommand { get; }
    public ICommand OpenStudentRecordsCommand { get; }

    public string SelectedFolder
    {
        get => _selectedFolder;
        private set
        {
            _selectedFolder = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(CanCaptureWebcamPhoto));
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

    public string SelectedPhotoStatusFilter
    {
        get => _selectedPhotoStatusFilter;
        set
        {
            _selectedPhotoStatusFilter = value;
            OnPropertyChanged();
            ApplyPhotoFilter();
        }
    }

    public int SelectedTabIndex
    {
        get => _selectedTabIndex;
        set
        {
            _selectedTabIndex = value;
            OnPropertyChanged();
            if (value == 1 && !_webcamDetectionAttempted)
            {
                _ = DetectWebcamDevicesAsync(forceRefresh: false);
            }
        }
    }

    public int PhotoRefreshToken
    {
        get => _photoRefreshToken;
        private set
        {
            _photoRefreshToken = value;
            OnPropertyChanged();
        }
    }

    public int TotalPhotosFound => _matchSummary.TotalPhotosFound;
    public int MatchedPhotos => _matchSummary.MatchedPhotos;
    public int UnmatchedPhotos => _matchSummary.UnmatchedPhotos;
    public int CopiedPhotos => _matchSummary.CopiedPhotos;
    public int Errors => _matchSummary.Errors;
    public int CroppedPhotos => _cropSummary.AutoCropped;
    public int NeedsManualFixPhotos => _cropSummary.NeedsReview;
    public int ManualPhotos => PhotoCards.Count(row => string.Equals(row.Status, "Manual", StringComparison.OrdinalIgnoreCase));
    public int NoPhotoStudents => PhotoCards.Count(row => string.Equals(row.Status, "No Photo", StringComparison.OrdinalIgnoreCase));
    public string AutoMatchStateTitle { get => _autoMatchStateTitle; private set { _autoMatchStateTitle = value; OnPropertyChanged(); } }
    public string AutoMatchStateDescription { get => _autoMatchStateDescription; private set { _autoMatchStateDescription = value; OnPropertyChanged(); } }

    public string WebcamSearchText
    {
        get => _webcamSearchText;
        set
        {
            _webcamSearchText = value;
            OnPropertyChanged();
            ApplyWebcamStudentFilter();
        }
    }

    public string? SelectedWebcamSchoolYear
    {
        get => _selectedWebcamSchoolYear;
        set
        {
            _selectedWebcamSchoolYear = value;
            OnPropertyChanged();
            LoadWebcamYearLevels();
            ApplyWebcamStudentFilter();
        }
    }

    public string? SelectedWebcamYearLevel
    {
        get => _selectedWebcamYearLevel;
        set
        {
            _selectedWebcamYearLevel = value;
            OnPropertyChanged();
            LoadWebcamSections();
            ApplyWebcamStudentFilter();
        }
    }

    public string? SelectedWebcamSection
    {
        get => _selectedWebcamSection;
        set
        {
            _selectedWebcamSection = value;
            OnPropertyChanged();
            LoadWebcamSectionStudents();
            ApplyWebcamStudentFilter();
        }
    }

    public Student? SelectedWebcamStudent
    {
        get => _selectedWebcamStudent;
        set
        {
            _selectedWebcamStudent = value;
            SetSelectedWebcamStudentContext(value);
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasSelectedWebcamStudent));
            OnPropertyChanged(nameof(SelectedWebcamStudentPhotoPath));
            OnPropertyChanged(nameof(SelectedWebcamStudentYearLevel));
            OnPropertyChanged(nameof(SelectedWebcamStudentSection));
            OnPropertyChanged(nameof(SelectedWebcamStudentHasPhoto));
            OnPropertyChanged(nameof(CanCaptureWebcamPhoto));
        }
    }

    public bool HasSelectedWebcamStudent => SelectedWebcamStudent is not null;
    public string? SelectedWebcamStudentPhotoPath => SelectedWebcamStudent?.DisplayPhotoPath;
    public string SelectedWebcamStudentYearLevel => GetDisplayYearLevel(SelectedWebcamStudent);
    public string SelectedWebcamStudentSection => GetDisplaySection(SelectedWebcamStudent);
    public bool SelectedWebcamStudentHasPhoto => !string.IsNullOrWhiteSpace(SelectedWebcamStudent?.PhotoOriginalPath) ||
                                                !string.IsNullOrWhiteSpace(SelectedWebcamStudent?.PhotoProcessedPath);

    public WebcamDevice? SelectedWebcamDevice
    {
        get => _selectedWebcamDevice;
        set
        {
            _selectedWebcamDevice = value;
            OnPropertyChanged();
            _initializeCameraCommand.RaiseCanExecuteChanged();
        }
    }

    public ImageSource? CameraPreviewSource
    {
        get => _cameraPreviewSource;
        private set
        {
            _cameraPreviewSource = value;
            OnPropertyChanged();
        }
    }

    public string? CapturedWebcamPhotoPath
    {
        get => _capturedWebcamPhotoPath;
        private set
        {
            _capturedWebcamPhotoPath = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasCapturedWebcamPhoto));
        }
    }

    public bool HasCapturedWebcamPhoto => !string.IsNullOrWhiteSpace(CapturedWebcamPhotoPath);

    public bool IsCameraRunning
    {
        get => _isCameraRunning;
        private set
        {
            _isCameraRunning = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(CanCaptureWebcamPhoto));
        }
    }

    public bool CanCaptureWebcamPhoto => HasSelectedWebcamStudent && IsCameraRunning;

    public bool IsDetectingWebcams
    {
        get => _isDetectingWebcams;
        private set
        {
            if (_isDetectingWebcams == value)
            {
                return;
            }

            _isDetectingWebcams = value;
            OnPropertyChanged();
            _refreshWebcamDevicesCommand.RaiseCanExecuteChanged();
            _initializeCameraCommand.RaiseCanExecuteChanged();
        }
    }

    public bool IsBatchProcessing
    {
        get => _isBatchProcessing;
        private set
        {
            if (_isBatchProcessing == value)
            {
                return;
            }

            _isBatchProcessing = value;
            OnPropertyChanged();
            _selectFolderCommand.RaiseCanExecuteChanged();
            _startAutoMatchCropCommand.RaiseCanExecuteChanged();
            _cancelBatchCommand.RaiseCanExecuteChanged();
            _editCropCommand.RaiseCanExecuteChanged();
            _replacePhotoCommand.RaiseCanExecuteChanged();
            _proceedToCropCommand.RaiseCanExecuteChanged();
            _openSelectedCropEditorCommand.RaiseCanExecuteChanged();
        }
    }

    private void SelectFolder()
    {
        var dialog = new OpenFolderDialog
        {
            Title = "Select the folder containing student photos named by LRN."
        };

        if (dialog.ShowDialog() != true)
        {
            return;
        }

        SelectedFolder = dialog.FolderName;
        StatusMessage = "Folder selected. Click Start Auto Match & Crop.";
        AutoMatchStateTitle = "Ready to start matching.";
        AutoMatchStateDescription = "Click Start Auto Match & Crop to process the selected folder.";
    }

    internal async Task<PhotoBatchResult?> StartAutoMatchAndCropAsync()
    {
        if (string.IsNullOrWhiteSpace(SelectedFolder) || !Directory.Exists(SelectedFolder))
        {
            StatusMessage = "Please select a valid photo folder first.";
            return null;
        }

        if (Interlocked.CompareExchange(ref _batchExecutionGate, 1, 0) != 0)
        {
            StatusMessage = "A photo batch is already running.";
            return null;
        }

        _activeBatchCancellation = new CancellationTokenSource();
        var cancellationToken = _activeBatchCancellation.Token;
        IsBatchProcessing = true;
        StatusMessage = "Processing photos...";
        AutoMatchStateTitle = "Processing photos...";
        AutoMatchStateDescription = "The system is matching filenames to LRNs and cropping matched photos.";

        try
        {
            var progress = new Progress<PhotoBatchProgress>(update =>
            {
                StatusMessage = update.ToDisplayText();
                AutoMatchStateDescription = StatusMessage;
            });
            var result = await _batchProcessor(SelectedFolder, cancellationToken, progress);

            _matchSummary = result.MatchSummary;
            _cropSummary = result.CropSummary;

            LoadPhotoManagementData();
            SelectedTabIndex = 0;
            StatusMessage = result.WasRejected
                ? result.ToDisplaySummary()
                : result.IsCanceled
                ? $"Photo processing canceled. {result.ToDisplaySummary()}"
                : _matchSummary.MatchedPhotos == 0
                ? "No matched photos were found. Make sure each photo filename is the student's LRN, such as 123456789012.jpg."
                : $"Photo batch finished. {result.ToDisplaySummary()} Review results in Student Records.";
            AutoMatchStateTitle = result.WasRejected ? "Batch already running" : result.IsCanceled ? "Canceled" : result.Failed > 0 ? "Finished with errors" : "Done";
            AutoMatchStateDescription = StatusMessage;
            return result;
        }
        catch (OperationCanceledException)
        {
            StatusMessage = "Photo processing canceled at a safe stopping point.";
            AutoMatchStateTitle = "Canceled";
            AutoMatchStateDescription = StatusMessage;
            return new PhotoBatchResult { IsCanceled = true };
        }
        catch (Exception ex)
        {
            StatusMessage = "Something went wrong while matching and cropping photos. Please check the selected folder and image files.";
            AutoMatchStateTitle = "Processing could not finish.";
            AutoMatchStateDescription = StatusMessage;
            DiagnosticLogService.Error(nameof(PhotoManagementViewModel), nameof(StartAutoMatchAndCropAsync), "Photo batch failed unexpectedly.", null, ex);
            return new PhotoBatchResult
            {
                MatchSummary = new PhotoMatchSummary { Errors = 1 }
            };
        }
        finally
        {
            var completedCancellation = _activeBatchCancellation;
            _activeBatchCancellation = null;
            Interlocked.Exchange(ref _batchExecutionGate, 0);
            IsBatchProcessing = false;
            completedCancellation?.Dispose();
        }
    }

    public void CancelActiveBatch()
    {
        if (!IsBatchProcessing)
        {
            return;
        }

        AutoMatchStateTitle = "Canceling...";
        AutoMatchStateDescription = "The current student operation will finish safely, then processing will stop.";
        StatusMessage = AutoMatchStateDescription;
        _activeBatchCancellation?.Cancel();
    }

    internal void SetSelectedFolderForTests(string folderPath)
    {
        SelectedFolder = folderPath;
    }

    private void HandleBatchCommandException(Exception ex)
    {
        DiagnosticLogService.Error(nameof(PhotoManagementViewModel), nameof(StartAutoMatchAndCropAsync), "The async photo command failed.", null, ex);
        StatusMessage = "Photo processing could not finish.";
        AutoMatchStateTitle = "Processing could not finish.";
        AutoMatchStateDescription = StatusMessage;
    }

    private void EditCrop(SmartCropResultRow? row)
    {
        if (row is null || string.IsNullOrWhiteSpace(row.Lrn))
        {
            StatusMessage = "Select a student photo first.";
            return;
        }

        var window = new CropEditorWindow(row.Lrn);
        window.PhotoSaved += (_, result) => RefreshPhotoCard(result.StudentLrn, "Manual crop saved.");
        window.ShowDialog();

        if (window.Result?.WasSaved == true)
        {
            RefreshPhotoCard(window.Result.StudentLrn, "Manual crop saved.");
        }
    }

    private void ReplacePhoto(object? parameter)
    {
        var row = parameter switch
        {
            SmartCropResultRow photoRow => photoRow,
            Student student => CreatePhotoCard(student),
            _ => null
        };

        if (row is null || string.IsNullOrWhiteSpace(row.Lrn))
        {
            StatusMessage = "Select a student photo first.";
            return;
        }

        var dialog = new OpenFileDialog
        {
            Title = $"Select replacement photo for {row.StudentName}",
            Filter = "Image files (*.jpg;*.jpeg;*.png)|*.jpg;*.jpeg;*.png"
        };

        if (dialog.ShowDialog() != true)
        {
            return;
        }

        if (!IsSupportedImage(dialog.FileName))
        {
            StatusMessage = "Please select a valid JPG, JPEG, or PNG image file.";
            return;
        }

        var answer = DialogService.ShowConfirmation(
            "Replace Student Photo",
            $"Replace the photo for {row.StudentName}?",
            "The new photo will be copied into managed storage and auto-cropped if possible.",
            "Replace Photo",
            "Cancel");

        if (!answer.Confirmed)
        {
            StatusMessage = "Photo replacement cancelled.";
            return;
        }

        try
        {
            AppStorageService.EnsureStorageFolders();
            var storedPath = Path.Combine(AppStorageService.PhotoOriginalDirectory, $"{SanitizeFileName(row.Lrn)}.jpg");
            SaveAsJpeg(dialog.FileName, storedPath);

            StudentService.ReplaceStudentOriginalPhoto(row.Lrn, storedPath, "Needs Manual Fix");
            PhotoLogService.AddPhotoLog(new PhotoLog
            {
                StudentLrn = row.Lrn,
                OriginalFileName = Path.GetFileName(dialog.FileName),
                OriginalPath = storedPath,
                Status = "Replacement Photo Added",
                WarningMessage = "Replacement photo added."
            });

            var cropResult = SmartCropService.ProcessStudentPhoto(row.Lrn);
            RefreshPhotoCard(row.Lrn, cropResult.Status == "Cropped"
                ? "Replacement photo was auto-cropped."
                : "Replacement photo needs manual crop.");

            if (cropResult.Status == "Needs Manual Fix")
            {
                EditCrop(PhotoCards.FirstOrDefault(card => string.Equals(card.Lrn, row.Lrn, StringComparison.OrdinalIgnoreCase)));
            }
        }
        catch
        {
            StatusMessage = "Something went wrong while replacing this photo. Please check if the image file still exists.";
        }
    }

    private void LoadPhotoManagementData()
    {
        var rows = PhotoManagementDataService.LoadRows();
        PhotoCards.Clear();
        WebcamStudents.Clear();
        foreach (var row in rows
                     .OrderBy(row => StudentNameSorter.SortKey(row.Fullname))
                     .ThenBy(row => row.Fullname))
        {
            var card = row.ToPhotoCard();
            card.Status = NormalizeStatus(card.Status);
            PhotoCards.Add(card);
            WebcamStudents.Add(row.ToStudent());
        }

        LoadWebcamSchoolYears();
        ApplyWebcamStudentFilter();
        RecalculateCropSummary();
        ApplyPhotoFilter();
        PhotoRefreshToken++;
    }

    private void LoadWebcamSchoolYears()
    {
        WebcamSchoolYears.Clear();
        foreach (var schoolYear in WebcamStudents
                     .Select(student => student.SchoolYear?.Trim())
                     .Where(value => !string.IsNullOrWhiteSpace(value))
                     .Distinct(StringComparer.OrdinalIgnoreCase)
                     .OrderByDescending(value => value))
        {
            WebcamSchoolYears.Add(schoolYear!);
        }
    }

    private void LoadWebcamYearLevels()
    {
        WebcamYearLevels.Clear();
        WebcamSections.Clear();
        WebcamSectionStudents.Clear();
        SelectedWebcamYearLevel = null;
        SelectedWebcamSection = null;

        if (string.IsNullOrWhiteSpace(SelectedWebcamSchoolYear))
        {
            return;
        }

        var schoolYearStudents = WebcamStudents
            .Where(student => string.Equals(student.SchoolYear?.Trim(), SelectedWebcamSchoolYear, StringComparison.OrdinalIgnoreCase))
            .ToList();

        if (schoolYearStudents.Any(student => !string.IsNullOrWhiteSpace(student.Y1Section)))
        {
            WebcamYearLevels.Add("Grade 11");
        }

        if (schoolYearStudents.Any(student => !string.IsNullOrWhiteSpace(student.Y2Section)))
        {
            WebcamYearLevels.Add("Grade 12");
        }
    }

    private void LoadWebcamSections()
    {
        WebcamSections.Clear();
        WebcamSectionStudents.Clear();
        SelectedWebcamSection = null;

        if (string.IsNullOrWhiteSpace(SelectedWebcamSchoolYear) ||
            string.IsNullOrWhiteSpace(SelectedWebcamYearLevel))
        {
            return;
        }

        foreach (var section in WebcamStudents
                     .Where(student => string.Equals(student.SchoolYear?.Trim(), SelectedWebcamSchoolYear, StringComparison.OrdinalIgnoreCase))
                     .Select(student => GetSectionForYearLevel(student, SelectedWebcamYearLevel))
                     .Where(value => !string.IsNullOrWhiteSpace(value))
                     .Distinct(StringComparer.OrdinalIgnoreCase)
                     .OrderBy(value => value))
        {
            WebcamSections.Add(section!);
        }
    }

    private void LoadWebcamSectionStudents()
    {
        WebcamSectionStudents.Clear();

        if (string.IsNullOrWhiteSpace(SelectedWebcamSchoolYear) ||
            string.IsNullOrWhiteSpace(SelectedWebcamYearLevel) ||
            string.IsNullOrWhiteSpace(SelectedWebcamSection))
        {
            return;
        }

        foreach (var student in WebcamStudents
                     .Where(student => string.Equals(student.SchoolYear?.Trim(), SelectedWebcamSchoolYear, StringComparison.OrdinalIgnoreCase))
                     .Where(student => string.Equals(GetSectionForYearLevel(student, SelectedWebcamYearLevel), SelectedWebcamSection, StringComparison.OrdinalIgnoreCase))
                     .OrderBy(student => StudentNameSorter.SortKey(student.Fullname))
                     .ThenBy(student => student.Fullname))
        {
            WebcamSectionStudents.Add(student);
        }
    }

    private void ApplyWebcamStudentFilter()
    {
        FilteredWebcamStudents.Clear();
        var filtered = string.IsNullOrWhiteSpace(WebcamSearchText)
            ? WebcamStudents
            : WebcamStudents.Where(student =>
                student.Fullname.Contains(WebcamSearchText, StringComparison.OrdinalIgnoreCase) ||
                student.Lrn.Contains(WebcamSearchText, StringComparison.OrdinalIgnoreCase));

        if (!string.IsNullOrWhiteSpace(SelectedWebcamSchoolYear))
        {
            filtered = filtered.Where(student => string.Equals(student.SchoolYear?.Trim(), SelectedWebcamSchoolYear, StringComparison.OrdinalIgnoreCase));
        }

        if (!string.IsNullOrWhiteSpace(SelectedWebcamYearLevel))
        {
            filtered = filtered.Where(student => !string.IsNullOrWhiteSpace(GetSectionForYearLevel(student, SelectedWebcamYearLevel)));
        }

        if (!string.IsNullOrWhiteSpace(SelectedWebcamSection))
        {
            filtered = filtered.Where(student => string.Equals(GetSectionForYearLevel(student, SelectedWebcamYearLevel), SelectedWebcamSection, StringComparison.OrdinalIgnoreCase));
        }

        foreach (var student in filtered
                     .OrderBy(student => StudentNameSorter.SortKey(student.Fullname))
                     .ThenBy(student => student.Fullname)
                     .Take(80))
        {
            FilteredWebcamStudents.Add(student);
        }
    }

    internal async Task<IReadOnlyList<int>> DetectWebcamDevicesAsync(bool forceRefresh)
    {
        if (!forceRefresh && _webcamDetectionAttempted)
        {
            return WebcamDevices.Select(device => device.Index).ToArray();
        }

        if (Interlocked.CompareExchange(ref _webcamDetectionGate, 1, 0) != 0)
        {
            return WebcamDevices.Select(device => device.Index).ToArray();
        }

        _webcamDetectionAttempted = true;
        _webcamDetectionCancellation?.Cancel();
        _webcamDetectionCancellation?.Dispose();
        _webcamDetectionCancellation = new CancellationTokenSource();
        var cancellationToken = _webcamDetectionCancellation.Token;
        IsDetectingWebcams = true;
        StatusMessage = "Detecting cameras...";

        try
        {
            var indexes = await _webcamDetector(cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            WebcamDevices.Clear();
            foreach (var index in indexes.Distinct().OrderBy(index => index))
            {
                WebcamDevices.Add(new WebcamDevice
                {
                    Index = index,
                    Name = $"Camera {index + 1}"
                });
            }

            SelectedWebcamDevice = WebcamDevices.FirstOrDefault();
            StatusMessage = WebcamDevices.Count == 0
                ? "No camera detected. You can refresh after connecting or releasing a camera."
                : $"{WebcamDevices.Count:N0} camera device(s) found.";
            return indexes;
        }
        catch (OperationCanceledException)
        {
            StatusMessage = "Camera detection canceled.";
            return [];
        }
        catch (Exception ex)
        {
            WebcamDevices.Clear();
            SelectedWebcamDevice = null;
            StatusMessage = "No camera detected. Check the camera connection and Windows camera permissions.";
            DiagnosticLogService.Warning(nameof(PhotoManagementViewModel), nameof(DetectWebcamDevicesAsync), "Webcam detection could not complete.", null, ex);
            return [];
        }
        finally
        {
            var completedCancellation = _webcamDetectionCancellation;
            _webcamDetectionCancellation = null;
            Interlocked.Exchange(ref _webcamDetectionGate, 0);
            IsDetectingWebcams = false;
            completedCancellation?.Dispose();
        }
    }

    private void HandleWebcamDetectionException(Exception ex)
    {
        DiagnosticLogService.Warning(nameof(PhotoManagementViewModel), nameof(DetectWebcamDevicesAsync), "The async webcam detection command failed.", null, ex);
        StatusMessage = "No camera detected.";
    }

    private void InitializeCamera()
    {
        if (IsDetectingWebcams)
        {
            StatusMessage = "Wait for camera detection to finish.";
            return;
        }

        if (SelectedWebcamDevice is null)
        {
            StatusMessage = "No webcam device selected.";
            return;
        }

        try
        {
            _webcamService.Initialize(SelectedWebcamDevice.Index);
            _cameraTimer.Start();
            IsCameraRunning = true;
            CapturedWebcamPhotoPath = null;
            StatusMessage = "Camera initialized. Position the student, then click Capture Photo.";
        }
        catch
        {
            IsCameraRunning = false;
            StatusMessage = "Camera could not start. Please check the webcam connection and Windows camera permissions.";
        }
    }

    private void UpdateCameraFrame()
    {
        using var frame = _webcamService.ReadFrame();
        if (frame is null)
        {
            return;
        }

        CameraPreviewSource = ConvertMatToImageSource(frame);
    }

    private void CaptureWebcamPhoto()
    {
        if (SelectedWebcamStudent is null)
        {
            StatusMessage = "Please select a student before capturing a photo.";
            return;
        }

        if (!IsCameraRunning)
        {
            StatusMessage = "Initialize the camera before capturing.";
            return;
        }

        try
        {
            CapturedWebcamPhotoPath = _webcamService.SaveLatestFrame(SelectedWebcamStudent.Lrn);
            _cameraTimer.Stop();
            IsCameraRunning = false;
            StatusMessage = "Photo captured. Click Save / Proceed to Crop.";
        }
        catch
        {
            StatusMessage = "Could not capture the photo. Please try again or restart the camera.";
        }
    }

    private void RetakeWebcamPhoto()
    {
        CapturedWebcamPhotoPath = null;
        if (_webcamService.IsRunning)
        {
            _cameraTimer.Start();
            IsCameraRunning = true;
        }
        else if (SelectedWebcamDevice is not null)
        {
            InitializeCamera();
        }

        StatusMessage = "Ready for retake.";
    }

    private void ProceedWithWebcamPhoto()
    {
        if (SelectedWebcamStudent is null)
        {
            StatusMessage = "Select a student first.";
            return;
        }

        if (string.IsNullOrWhiteSpace(CapturedWebcamPhotoPath) || !File.Exists(CapturedWebcamPhotoPath))
        {
            StatusMessage = "Capture a photo before proceeding.";
            return;
        }

        try
        {
            StudentService.ReplaceStudentOriginalPhoto(SelectedWebcamStudent.Lrn, CapturedWebcamPhotoPath, "Needs Manual Fix");
            PhotoLogService.AddPhotoLog(new PhotoLog
            {
                StudentLrn = SelectedWebcamStudent.Lrn,
                OriginalFileName = Path.GetFileName(CapturedWebcamPhotoPath),
                OriginalPath = CapturedWebcamPhotoPath,
                Status = "Webcam Photo Captured",
                WarningMessage = null
            });

            var cropResult = SmartCropService.ProcessStudentPhoto(SelectedWebcamStudent.Lrn);
            RefreshPhotoCard(SelectedWebcamStudent.Lrn, cropResult.Status == "Cropped"
                ? "Webcam photo captured and auto-cropped."
                : "Webcam photo captured. Manual crop needed.");
            var refreshedStudent = StudentService.GetStudentByLrn(SelectedWebcamStudent.Lrn);
            if (refreshedStudent is not null)
            {
                RefreshWebcamStudent(refreshedStudent);
                SelectedWebcamStudent = refreshedStudent;
                PhotoRefreshToken++;
            }

            SelectedTabIndex = 1;
            CapturedWebcamPhotoPath = null;

            if (cropResult.Status == "Needs Manual Fix")
            {
                EditCrop(PhotoCards.FirstOrDefault(card => string.Equals(card.Lrn, SelectedWebcamStudent.Lrn, StringComparison.OrdinalIgnoreCase)));
            }
        }
        catch
        {
            StatusMessage = "Could not save the webcam photo. Please try capturing again.";
        }
    }

    private void OpenStudentRecords()
    {
        _navigateTo?.Invoke("students");
    }

    private void OpenSelectedCropEditor()
    {
        if (SelectedWebcamStudent is null)
        {
            StatusMessage = "Please select a student before opening the crop editor.";
            return;
        }

        EditCrop(CreatePhotoCard(SelectedWebcamStudent));
    }

    private void ClearWebcamStudentSelection()
    {
        SelectedWebcamStudent = null;
        _selectedWebcamStudentYearLevel = null;
        _selectedWebcamStudentSection = null;
        WebcamSearchText = string.Empty;
        StatusMessage = "Student selection cleared.";
    }

    private void RefreshPhotoCard(string lrn, string message)
    {
        var student = StudentService.GetStudentByLrn(lrn);
        if (student is null)
        {
            StatusMessage = "Student could not be reloaded.";
            return;
        }

        var existing = PhotoCards.FirstOrDefault(card => string.Equals(card.Lrn, lrn, StringComparison.OrdinalIgnoreCase));
        if (existing is null)
        {
            PhotoCards.Add(CreatePhotoCard(student));
        }
        else
        {
            PhotoCards[PhotoCards.IndexOf(existing)] = CreatePhotoCard(student);
        }

        RecalculateCropSummary();
        ApplyPhotoFilter();
        PhotoRefreshToken++;
        RefreshWebcamStudent(student);
        StatusMessage = message;
    }

    private void RefreshWebcamStudent(Student student)
    {
        ReplaceStudent(WebcamStudents, student);
        ReplaceStudent(FilteredWebcamStudents, student);
        ReplaceStudent(WebcamSectionStudents, student);

        if (SelectedWebcamStudent is not null &&
            string.Equals(SelectedWebcamStudent.Lrn, student.Lrn, StringComparison.OrdinalIgnoreCase))
        {
            SelectedWebcamStudent = student;
        }
    }

    private void ApplyPhotoFilter()
    {
        FilteredPhotoCards.Clear();
        var filtered = string.Equals(SelectedPhotoStatusFilter, "All", StringComparison.OrdinalIgnoreCase)
            ? PhotoCards
            : PhotoCards.Where(row => string.Equals(row.Status, SelectedPhotoStatusFilter, StringComparison.OrdinalIgnoreCase));

        foreach (var row in filtered
                     .OrderBy(row => StudentNameSorter.SortKey(row.StudentName))
                     .ThenBy(row => row.StudentName))
        {
            FilteredPhotoCards.Add(row);
        }
    }

    private void RecalculateCropSummary()
    {
        _cropSummary = new SmartCropSummary
        {
            TotalProcessed = PhotoCards.Count(row => !string.Equals(row.Status, "No Photo", StringComparison.OrdinalIgnoreCase)),
            AutoCropped = PhotoCards.Count(row => string.Equals(row.Status, "Cropped", StringComparison.OrdinalIgnoreCase)),
            NeedsReview = PhotoCards.Count(row => string.Equals(row.Status, "Needs Manual Fix", StringComparison.OrdinalIgnoreCase)),
            ManualCropNeeded = PhotoCards.Count(row => string.Equals(row.Status, "Manual", StringComparison.OrdinalIgnoreCase))
        };

        RaiseSummaryChanged();
    }

    private static SmartCropResultRow CreatePhotoCard(Student student)
    {
        return new SmartCropResultRow
        {
            Lrn = student.Lrn,
            StudentName = student.Fullname,
            Status = NormalizeStatus(student.PhotoStatus),
            WarningMessage = PhotoLogService.GetLatestWarningMessage(student.Lrn) ?? string.Empty,
            OriginalPath = student.PhotoOriginalPath,
            ProcessedPath = student.PhotoProcessedPath,
            PreviewPath = student.PhotoPreviewPath
        };
    }

    private static string NormalizeStatus(string? status)
    {
        return status switch
        {
            null or "" or "Missing Photo" => "No Photo",
            "Auto-Cropped" or "Approved" => "Cropped",
            "Needs Review" or "Manual Crop Needed" or "Failed" or "Ready for Crop" => "Needs Manual Fix",
            "Manual-Cropped" => "Manual",
            _ => status
        };
    }

    private static void ReplaceStudent(ObservableCollection<Student> students, Student updatedStudent)
    {
        var existing = students.FirstOrDefault(student => string.Equals(student.Lrn, updatedStudent.Lrn, StringComparison.OrdinalIgnoreCase));
        if (existing is not null)
        {
            students[students.IndexOf(existing)] = updatedStudent;
        }
    }

    private static string? GetSectionForYearLevel(Student student, string? yearLevel)
    {
        if (string.Equals(yearLevel, "Grade 11", StringComparison.OrdinalIgnoreCase)) return student.Y1Section?.Trim();
        if (string.Equals(yearLevel, "Grade 12", StringComparison.OrdinalIgnoreCase)) return student.Y2Section?.Trim();
        return null;
    }

    private void SetSelectedWebcamStudentContext(Student? student)
    {
        if (student is null)
        {
            _selectedWebcamStudentYearLevel = null;
            _selectedWebcamStudentSection = null;
            return;
        }

        if (!string.IsNullOrWhiteSpace(SelectedWebcamYearLevel))
        {
            var selectedSection = GetSectionForYearLevel(student, SelectedWebcamYearLevel);
            if (!string.IsNullOrWhiteSpace(selectedSection))
            {
                _selectedWebcamStudentYearLevel = SelectedWebcamYearLevel;
                _selectedWebcamStudentSection = selectedSection;
                return;
            }
        }

        if (!string.IsNullOrWhiteSpace(student.Y1Section))
        {
            _selectedWebcamStudentYearLevel = "Grade 11";
            _selectedWebcamStudentSection = student.Y1Section;
            return;
        }

        if (!string.IsNullOrWhiteSpace(student.Y2Section))
        {
            _selectedWebcamStudentYearLevel = "Grade 12";
            _selectedWebcamStudentSection = student.Y2Section;
            return;
        }

        _selectedWebcamStudentYearLevel = "Grade level not set";
        _selectedWebcamStudentSection = "Section not set";
    }

    private string GetDisplayYearLevel(Student? student)
    {
        return student is null ? "No student selected" : _selectedWebcamStudentYearLevel ?? "Grade level not set";
    }

    private string GetDisplaySection(Student? student)
    {
        return student is null ? "No section selected" : _selectedWebcamStudentSection ?? "Section not set";
    }

    private static void SaveAsJpeg(string sourcePath, string outputPath)
    {
        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        using var stream = File.Open(sourcePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        image.StreamSource = stream;
        image.EndInit();
        image.Freeze();

        var encoder = new JpegBitmapEncoder { QualityLevel = 95 };
        encoder.Frames.Add(BitmapFrame.Create(image));
        using var output = File.Create(outputPath);
        encoder.Save(output);
    }

    private static BitmapImage ConvertMatToImageSource(Mat frame)
    {
        Cv2.ImEncode(".jpg", frame, out var bytes);

        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.DecodePixelWidth = 960;
        image.StreamSource = new MemoryStream(bytes);
        image.EndInit();
        image.Freeze();
        return image;
    }

    private static string SanitizeFileName(string value)
    {
        foreach (var invalidChar in Path.GetInvalidFileNameChars())
        {
            value = value.Replace(invalidChar, '_');
        }

        return value;
    }

    private static bool IsSupportedImage(string path)
    {
        var extension = Path.GetExtension(path);
        return extension.Equals(".jpg", StringComparison.OrdinalIgnoreCase) ||
               extension.Equals(".jpeg", StringComparison.OrdinalIgnoreCase) ||
               extension.Equals(".png", StringComparison.OrdinalIgnoreCase);
    }

    private void RaiseSummaryChanged()
    {
        OnPropertyChanged(nameof(TotalPhotosFound));
        OnPropertyChanged(nameof(MatchedPhotos));
        OnPropertyChanged(nameof(UnmatchedPhotos));
        OnPropertyChanged(nameof(CopiedPhotos));
        OnPropertyChanged(nameof(Errors));
        OnPropertyChanged(nameof(CroppedPhotos));
        OnPropertyChanged(nameof(NeedsManualFixPhotos));
        OnPropertyChanged(nameof(ManualPhotos));
        OnPropertyChanged(nameof(NoPhotoStudents));
    }

    public void StopCamera()
    {
        _cameraTimer.Stop();
        _webcamService.Stop();
        IsCameraRunning = false;
    }

    public void OnViewUnloaded()
    {
        CancelActiveBatch();
        _webcamDetectionCancellation?.Cancel();
        StopCamera();
    }
}
