using System.Collections.ObjectModel;
using System.IO;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using SchoolIdManagementSystem.Helpers;
using SchoolIdManagementSystem.Models;
using SchoolIdManagementSystem.Services;
using SchoolIdManagementSystem.Views;

namespace SchoolIdManagementSystem.ViewModels;

public sealed class StudentRecordsExplorerViewModel : ViewModelBase
{
    private const string RecentSectionsSettingKey = "RecentSections";
    internal const int BoardPageSize = 60;
    private readonly Action<string>? _navigateTo;
    private readonly List<Student> _sectionStudents = [];
    private SectionFolder? _selectedSection;
    private Student? _selectedStudent;
    private string? _originalSelectedLrn;
    private string _currentPage = "Home";
    private string _searchText = string.Empty;
    private string _statusMessage = "Open a school year folder to view sections.";
    private bool _isBoardView;
    private int _photoRefreshToken;
    private int _currentBoardPage = 1;
    private readonly RelayCommand _previousBoardPageCommand;
    private readonly RelayCommand _nextBoardPageCommand;

    public StudentRecordsExplorerViewModel(Action<string>? navigateTo = null)
    {
        _navigateTo = navigateTo;
        SchoolYearFolders = new ObservableCollection<SchoolYearFolder>();
        RecentSectionFolders = new ObservableCollection<SectionFolder>();
        SectionFolders = new ObservableCollection<SectionFolder>();
        Students = new ObservableCollection<Student>();
        BoardStudents = new ObservableCollection<Student>();

        OpenSchoolYearCommand = new RelayCommand(parameter => OpenSchoolYear(parameter as SchoolYearFolder));
        OpenSectionCommand = new RelayCommand(parameter => OpenSection(parameter as SectionFolder));
        OpenStudentCommand = new RelayCommand(parameter => OpenStudent(parameter as Student));
        BackHomeCommand = new RelayCommand(_ => ShowHome());
        BackSectionsCommand = new RelayCommand(_ => ShowSections());
        ShowListViewCommand = new RelayCommand(_ => SetViewMode(boardView: false));
        ShowBoardViewCommand = new RelayCommand(_ => SetViewMode(boardView: true));
        _previousBoardPageCommand = new RelayCommand(_ => ChangeBoardPage(-1), _ => CurrentBoardPage > 1);
        _nextBoardPageCommand = new RelayCommand(_ => ChangeBoardPage(1), _ => CurrentBoardPage < BoardPageCount);
        PreviousBoardPageCommand = _previousBoardPageCommand;
        NextBoardPageCommand = _nextBoardPageCommand;
        SaveStudentCommand = new RelayCommand(_ => SaveStudent());
        CancelEditCommand = new RelayCommand(_ => CloseDetails());
        ArchiveStudentCommand = new RelayCommand(_ => ArchiveStudent());
        ApprovePhotoCommand = new RelayCommand(_ => SetPhotoStatus("Cropped"));
        MarkNeedsReviewCommand = new RelayCommand(_ => SetPhotoStatus("Needs Manual Fix"));
        ReplacePhotoCommand = new RelayCommand(_ => ReplacePhoto());
        CropPhotoCommand = new RelayCommand(_ => OpenCropEditor());
        RemovePhotoCommand = new RelayCommand(_ => RemovePhoto());
        ReplaceSignatureCommand = new RelayCommand(_ => ReplaceSignature());
        CloseDetailsCommand = new RelayCommand(_ => CloseDetails());
        SendToPrintPreviewCommand = new RelayCommand(_ => SendToPrintPreview());

        LoadHome();
        RestoreReturnContext();
    }

    public ObservableCollection<SchoolYearFolder> SchoolYearFolders { get; }
    public ObservableCollection<SectionFolder> RecentSectionFolders { get; }
    public ObservableCollection<SectionFolder> SectionFolders { get; }
    public ObservableCollection<Student> Students { get; }
    public ObservableCollection<Student> BoardStudents { get; }

    public ICommand OpenSchoolYearCommand { get; }
    public ICommand OpenSectionCommand { get; }
    public ICommand OpenStudentCommand { get; }
    public ICommand BackHomeCommand { get; }
    public ICommand BackSectionsCommand { get; }
    public ICommand ShowListViewCommand { get; }
    public ICommand ShowBoardViewCommand { get; }
    public ICommand PreviousBoardPageCommand { get; }
    public ICommand NextBoardPageCommand { get; }
    public ICommand SaveStudentCommand { get; }
    public ICommand CancelEditCommand { get; }
    public ICommand ArchiveStudentCommand { get; }
    public ICommand ReplacePhotoCommand { get; }
    public ICommand CropPhotoCommand { get; }
    public ICommand RemovePhotoCommand { get; }
    public ICommand ReplaceSignatureCommand { get; }
    public ICommand ApprovePhotoCommand { get; }
    public ICommand MarkNeedsReviewCommand { get; }
    public ICommand CloseDetailsCommand { get; }
    public ICommand SendToPrintPreviewCommand { get; }

    public Student? SelectedStudent
    {
        get => _selectedStudent;
        private set
        {
            _selectedStudent = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasSelectedStudent));
            OnPropertyChanged(nameof(SelectedStudentHasPhoto));
        }
    }

    public string SearchText
    {
        get => _searchText;
        set
        {
            _searchText = value;
            OnPropertyChanged();
            ApplySearch();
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

    public string HeaderText => _currentPage switch
    {
        "Sections" => $"{CurrentSchoolYear} Sections",
        "Students" => _selectedSection?.DisplayName ?? "Section Students",
        _ => "Student Records"
    };

    public string CurrentSchoolYear { get; private set; } = string.Empty;

    public bool IsHome => _currentPage == "Home";
    public bool IsSections => _currentPage == "Sections";
    public bool IsStudents => _currentPage == "Students";
    public bool IsListView => IsStudents && !_isBoardView;
    public bool IsBoardView => IsStudents && _isBoardView;
    public int CurrentBoardPage => _currentBoardPage;
    public int BoardPageCount => Math.Max(1, (int)Math.Ceiling((double)Students.Count / BoardPageSize));
    public string BoardPageText => $"Page {CurrentBoardPage} of {BoardPageCount}";
    public string BoardShowingText
    {
        get
        {
            if (Students.Count == 0)
            {
                return "Showing 0 students";
            }

            var first = ((_currentBoardPage - 1) * BoardPageSize) + 1;
            var last = Math.Min(_currentBoardPage * BoardPageSize, Students.Count);
            return $"Showing {first}–{last} of {Students.Count} students";
        }
    }
    public bool HasSelectedStudent => SelectedStudent is not null;
    public bool SelectedStudentHasPhoto => !string.IsNullOrWhiteSpace(SelectedStudent?.PhotoOriginalPath) ||
                                           !string.IsNullOrWhiteSpace(SelectedStudent?.PhotoProcessedPath) ||
                                           !string.IsNullOrWhiteSpace(SelectedStudent?.PhotoPreviewPath);
    public int PhotoRefreshToken
    {
        get => _photoRefreshToken;
        private set
        {
            _photoRefreshToken = value;
            OnPropertyChanged();
        }
    }

    private void LoadHome()
    {
        SchoolYearFolders.Clear();
        foreach (var folder in StudentService.GetSchoolYearFolders())
        {
            SchoolYearFolders.Add(folder);
        }

        LoadRecentSections();
    }

    private void LoadRecentSections()
    {
        RecentSectionFolders.Clear();
        var stored = SettingsService.GetSetting(RecentSectionsSettingKey);
        if (string.IsNullOrWhiteSpace(stored))
        {
            return;
        }

        var requestedSections = stored
            .Split("||", StringSplitOptions.RemoveEmptyEntries)
            .Select(SectionFolder.FromStorageKey)
            .Where(folder => folder is not null)
            .Cast<SectionFolder>()
            .Take(5)
            .ToList();

        foreach (var current in StudentService.GetRecentSectionFolders(requestedSections))
        {
            RecentSectionFolders.Add(current);
        }
    }

    private void OpenSchoolYear(SchoolYearFolder? folder)
    {
        if (folder is null)
        {
            return;
        }

        CurrentSchoolYear = folder.SchoolYear;
        SectionFolders.Clear();
        foreach (var section in StudentService.GetSectionFolders(folder.SchoolYear))
        {
            SectionFolders.Add(section);
        }

        _currentPage = "Sections";
        CloseDetails();
        StatusMessage = SectionFolders.Count == 0
            ? "No sections found for this school year."
            : "Open a section folder to view students.";
        RaisePageStateChanged();
    }

    private void OpenSection(SectionFolder? folder)
    {
        if (folder is null)
        {
            return;
        }

        _selectedSection = folder;
        CurrentSchoolYear = folder.SchoolYear;
        _sectionStudents.Clear();
        _sectionStudents.AddRange(StudentService.GetStudentsBySection(folder.SchoolYear, folder.YearLevel, folder.SectionName));
        SearchText = string.Empty;
        AddRecentSection(folder);
        ApplySearch();
        _currentPage = "Students";
        CloseDetails();
        StatusMessage = Students.Count == 0
            ? "No students found in this section."
            : "Click a student row or card to open details.";
        RaisePageStateChanged();
    }

    private void AddRecentSection(SectionFolder folder)
    {
        var keys = (SettingsService.GetSetting(RecentSectionsSettingKey) ?? string.Empty)
            .Split("||", StringSplitOptions.RemoveEmptyEntries)
            .Where(key => !string.Equals(key, folder.StorageKey, StringComparison.OrdinalIgnoreCase))
            .Prepend(folder.StorageKey)
            .Take(5);

        SettingsService.SetSetting(RecentSectionsSettingKey, string.Join("||", keys));
        LoadRecentSections();
    }

    private void ApplySearch()
    {
        Students.Clear();
        var filtered = string.IsNullOrWhiteSpace(SearchText)
            ? _sectionStudents
            : _sectionStudents.Where(student =>
                Contains(student.Lrn, SearchText) ||
                Contains(student.Fullname, SearchText) ||
                Contains(student.Sex, SearchText) ||
                Contains(student.TrackCode, SearchText) ||
                Contains(student.PhotoStatus, SearchText));

        foreach (var student in filtered
                     .OrderBy(student => StudentNameSorter.SortKey(student.Fullname))
                     .ThenBy(student => student.Fullname))
        {
            Students.Add(student);
        }

        _currentBoardPage = 1;
        ApplyBoardPage();
    }

    private void ChangeBoardPage(int offset)
    {
        var nextPage = Math.Clamp(_currentBoardPage + offset, 1, BoardPageCount);
        if (nextPage == _currentBoardPage)
        {
            return;
        }

        _currentBoardPage = nextPage;
        ApplyBoardPage();
    }

    private void ApplyBoardPage()
    {
        _currentBoardPage = Math.Clamp(_currentBoardPage, 1, BoardPageCount);
        BoardStudents.Clear();
        foreach (var student in Students
                     .Skip((_currentBoardPage - 1) * BoardPageSize)
                     .Take(BoardPageSize))
        {
            BoardStudents.Add(student);
        }

        OnPropertyChanged(nameof(CurrentBoardPage));
        OnPropertyChanged(nameof(BoardPageCount));
        OnPropertyChanged(nameof(BoardPageText));
        OnPropertyChanged(nameof(BoardShowingText));
        _previousBoardPageCommand.RaiseCanExecuteChanged();
        _nextBoardPageCommand.RaiseCanExecuteChanged();
    }

    private void OpenStudent(Student? student)
    {
        if (student is null)
        {
            return;
        }

        _originalSelectedLrn = student.Lrn;
        SelectedStudent = CopyStudent(student);
        StatusMessage = $"Editing {student.Fullname}.";
    }

    private void SaveStudent()
    {
        if (SelectedStudent is null || string.IsNullOrWhiteSpace(_originalSelectedLrn))
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(SelectedStudent.Lrn) || string.IsNullOrWhiteSpace(SelectedStudent.Fullname))
        {
            StatusMessage = "LRN and Fullname are required.";
            return;
        }

        var duplicate = StudentService.GetStudentByLrn(SelectedStudent.Lrn.Trim());
        if (duplicate is not null && !string.Equals(duplicate.Lrn, _originalSelectedLrn, StringComparison.OrdinalIgnoreCase))
        {
            StatusMessage = "Another student already uses that LRN.";
            return;
        }

        SelectedStudent.Lrn = SelectedStudent.Lrn.Trim();
        SelectedStudent.Fullname = SelectedStudent.Fullname.Trim();
        StudentService.UpdateStudent(_originalSelectedLrn, SelectedStudent);
        StatusMessage = "Student changes saved.";

        if (_selectedSection is not null)
        {
            OpenSection(_selectedSection);
        }
    }

    private void ArchiveStudent()
    {
        if (SelectedStudent is null)
        {
            return;
        }

        var answer = DialogService.ShowConfirmation(
            "Archive Student",
            $"Archive {SelectedStudent.Fullname}?",
            "The student will be hidden from active records. You can keep their data for history.",
            "Archive",
            "Cancel",
            DialogType.Warning);

        if (!answer.Confirmed)
        {
            StatusMessage = "Archive cancelled.";
            return;
        }

        StudentService.ArchiveStudent(SelectedStudent.Lrn);
        StatusMessage = "Student archived.";
        CloseDetails();

        if (_selectedSection is not null)
        {
            OpenSection(_selectedSection);
        }
    }

    private void SetPhotoStatus(string status)
    {
        if (SelectedStudent is null)
        {
            return;
        }

        SelectedStudent.PhotoStatus = status;
        StatusMessage = $"Photo status set to {status}. Click Save Changes to keep it.";
        OnPropertyChanged(nameof(SelectedStudent));
    }

    private void SendToPrintPreview()
    {
        if (SelectedStudent is null)
        {
            StatusMessage = "Select a student before sending to print preview.";
            return;
        }

        NavigationContextService.SaveStudentRecordsContext(new StudentRecordsReturnContext
        {
            SchoolYear = _selectedSection?.SchoolYear ?? CurrentSchoolYear,
            YearLevel = _selectedSection?.YearLevel,
            SectionName = _selectedSection?.SectionName,
            StudentLrn = SelectedStudent.Lrn,
            IsBoardView = _isBoardView,
            WasStudentDetailsPanelOpen = HasSelectedStudent
        });
        SettingsService.SetSetting("PendingPrintStudentLrn", SelectedStudent.Lrn);
        _navigateTo?.Invoke("printing");
        StatusMessage = "Student sent to ID Preview and Printing.";
    }

    private void RestoreReturnContext()
    {
        var context = NavigationContextService.ConsumeStudentRecordsContext();
        if (context is null || string.IsNullOrWhiteSpace(context.SchoolYear))
        {
            return;
        }

        var schoolYearFolder = SchoolYearFolders.FirstOrDefault(folder =>
            string.Equals(folder.SchoolYear, context.SchoolYear, StringComparison.OrdinalIgnoreCase));
        if (schoolYearFolder is null)
        {
            StatusMessage = "Returned from print preview, but the previous school year could not be found.";
            return;
        }

        OpenSchoolYear(schoolYearFolder);

        var section = SectionFolders.FirstOrDefault(folder =>
            string.Equals(folder.YearLevel, context.YearLevel, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(folder.SectionName, context.SectionName, StringComparison.OrdinalIgnoreCase));
        if (section is null)
        {
            StatusMessage = "Returned from print preview. Open a section folder to continue.";
            return;
        }

        OpenSection(section);
        SetViewMode(context.IsBoardView);

        if (context.WasStudentDetailsPanelOpen && !string.IsNullOrWhiteSpace(context.StudentLrn))
        {
            var student = _sectionStudents.FirstOrDefault(item =>
                string.Equals(item.Lrn, context.StudentLrn, StringComparison.OrdinalIgnoreCase));
            OpenStudent(student);
        }

        StatusMessage = "Returned from ID Preview and Printing.";
    }

    private void ReplacePhoto()
    {
        if (SelectedStudent is null)
        {
            StatusMessage = "Select a student before replacing a photo.";
            return;
        }

        var dialog = new OpenFileDialog
        {
            Title = $"Select photo for {SelectedStudent.Fullname}",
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
            $"Replace the photo for {SelectedStudent.Fullname}?",
            "The new photo will be copied into managed storage and the record will be ready for cropping.",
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
            var storedPath = Path.Combine(AppStorageService.PhotoOriginalDirectory, $"{SanitizeFileName(SelectedStudent.Lrn)}.jpg");
            SaveAsJpeg(dialog.FileName, storedPath);
            StudentService.ReplaceStudentOriginalPhoto(SelectedStudent.Lrn, storedPath, "Needs Manual Fix");
            RefreshSelectedStudentPhoto(SelectedStudent.Lrn, "Photo replaced. Use Crop Photo if it needs adjustment.");
        }
        catch
        {
            StatusMessage = "Something went wrong while replacing this photo. Please check if the image file still exists.";
        }
    }

    private void ReplaceSignature()
    {
        if (SelectedStudent is null)
        {
            StatusMessage = "Select a student before replacing a signature.";
            return;
        }

        var dialog = new OpenFileDialog
        {
            Title = $"Select signature for {SelectedStudent.Fullname}",
            Filter = "Image files (*.jpg;*.jpeg;*.png)|*.jpg;*.jpeg;*.png"
        };

        if (dialog.ShowDialog() != true)
        {
            return;
        }

        if (!IsSupportedImage(dialog.FileName))
        {
            StatusMessage = "Please select a valid JPG, JPEG, or PNG signature image.";
            return;
        }

        try
        {
            AppStorageService.EnsureStorageFolders();
            var extension = Path.GetExtension(dialog.FileName).ToLowerInvariant();
            var storedPath = Path.Combine(AppStorageService.SignatureDirectory, $"{SanitizeFileName(SelectedStudent.Lrn)}{extension}");
            File.Copy(dialog.FileName, storedPath, overwrite: true);
            SelectedStudent.SignaturePath = storedPath;
            StudentService.UpdateStudent(_originalSelectedLrn ?? SelectedStudent.Lrn, SelectedStudent);
            AuditLogService.Record("SignatureReplaced", "Signature", AuditLogService.ResultSuccess, "Student signature added or replaced.", "Student", SelectedStudent.Lrn);
            RefreshSelectedStudentPhoto(SelectedStudent.Lrn, "Signature saved.");
        }
        catch
        {
            StatusMessage = "Something went wrong while saving this signature. Please check if the file still exists.";
        }
    }

    private void RemovePhoto()
    {
        if (SelectedStudent is null)
        {
            StatusMessage = "Select a student before removing a photo.";
            return;
        }

        if (!SelectedStudentHasPhoto)
        {
            StatusMessage = "This student has no photo to remove.";
            return;
        }

        var answer = DialogService.ShowConfirmation(
            "Remove Student Photo",
            "Remove this student's photo?",
            "This will remove the photo from the student record. You can add a new photo later.",
            confirmButtonText: "Remove",
            cancelButtonText: "Cancel",
            dialogType: DialogType.Danger);

        if (!answer.Confirmed)
        {
            StatusMessage = "Photo removal cancelled.";
            return;
        }

        try
        {
            var removed = StudentService.RemoveStudentPhoto(SelectedStudent.Lrn, out var warning);
            if (!removed)
            {
                StatusMessage = warning ?? "The photo could not be removed.";
                return;
            }

            RefreshSelectedStudentPhoto(
                SelectedStudent.Lrn,
                warning ?? "Photo removed. You can add a new photo later.");
        }
        catch
        {
            StatusMessage = "Something went wrong while removing this photo. Please try again.";
        }
    }

    private void OpenCropEditor()
    {
        if (SelectedStudent is null)
        {
            StatusMessage = "Select a student before opening the crop editor.";
            return;
        }

        if (string.IsNullOrWhiteSpace(SelectedStudent.PhotoOriginalPath) &&
            string.IsNullOrWhiteSpace(SelectedStudent.PhotoProcessedPath))
        {
            StatusMessage = "This student has no photo to crop yet.";
            return;
        }

        var cropWindow = new CropEditorWindow(SelectedStudent.Lrn);
        cropWindow.PhotoSaved += (_, result) => RefreshSelectedStudentPhoto(result.StudentLrn, "Processed photo saved. Preview refreshed.");
        cropWindow.ShowDialog();

        if (cropWindow.Result?.WasSaved == true)
        {
            RefreshSelectedStudentPhoto(cropWindow.Result.StudentLrn, "Returned from crop editor. Photo preview refreshed.");
            return;
        }

        StatusMessage = "Returned from crop editor.";
    }

    private void ShowHome()
    {
        _currentPage = "Home";
        CurrentSchoolYear = string.Empty;
        SectionFolders.Clear();
        Students.Clear();
        BoardStudents.Clear();
        _sectionStudents.Clear();
        _selectedSection = null;
        CloseDetails();
        LoadHome();
        StatusMessage = "Open a school year folder to view sections.";
        RaisePageStateChanged();
    }

    private void ShowSections()
    {
        if (string.IsNullOrWhiteSpace(CurrentSchoolYear))
        {
            ShowHome();
            return;
        }

        _currentPage = "Sections";
        SectionFolders.Clear();
        foreach (var section in StudentService.GetSectionFolders(CurrentSchoolYear))
        {
            SectionFolders.Add(section);
        }

        Students.Clear();
        BoardStudents.Clear();
        _sectionStudents.Clear();
        CloseDetails();
        StatusMessage = SectionFolders.Count == 0
            ? "No sections found for this school year."
            : "Open a section folder to view students.";
        RaisePageStateChanged();
    }

    private void SetViewMode(bool boardView)
    {
        _isBoardView = boardView;
        RaisePageStateChanged();
    }

    private void CloseDetails()
    {
        SelectedStudent = null;
        _originalSelectedLrn = null;
    }

    private void RefreshSelectedStudentPhoto(string lrn, string message)
    {
        if (string.IsNullOrWhiteSpace(lrn))
        {
            return;
        }

        var refreshedStudent = StudentService.GetStudentByLrn(lrn);
        if (refreshedStudent is null)
        {
            StatusMessage = "The student could not be reloaded after cropping.";
            return;
        }

        ReplaceStudentInSectionCache(refreshedStudent);
        ApplySearch();
        _originalSelectedLrn = refreshedStudent.Lrn;
        SelectedStudent = CopyStudent(refreshedStudent);
        PhotoRefreshToken++;
        StatusMessage = message;
    }

    private void ReplaceStudentInSectionCache(Student refreshedStudent)
    {
        var existingIndex = _sectionStudents.FindIndex(student =>
            string.Equals(student.Lrn, refreshedStudent.Lrn, StringComparison.OrdinalIgnoreCase));

        if (existingIndex >= 0)
        {
            _sectionStudents[existingIndex] = refreshedStudent;
            return;
        }

        if (_selectedSection is not null)
        {
            _sectionStudents.Clear();
            _sectionStudents.AddRange(StudentService.GetStudentsBySection(
                _selectedSection.SchoolYear,
                _selectedSection.YearLevel,
                _selectedSection.SectionName));
        }
    }

    private void RaisePageStateChanged()
    {
        OnPropertyChanged(nameof(HeaderText));
        OnPropertyChanged(nameof(CurrentSchoolYear));
        OnPropertyChanged(nameof(IsHome));
        OnPropertyChanged(nameof(IsSections));
        OnPropertyChanged(nameof(IsStudents));
        OnPropertyChanged(nameof(IsListView));
        OnPropertyChanged(nameof(IsBoardView));
    }

    private static bool Contains(string? value, string searchText)
    {
        return value?.Contains(searchText, StringComparison.OrdinalIgnoreCase) == true;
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

    private static bool IsSupportedImage(string path)
    {
        var extension = Path.GetExtension(path);
        return extension.Equals(".jpg", StringComparison.OrdinalIgnoreCase) ||
               extension.Equals(".jpeg", StringComparison.OrdinalIgnoreCase) ||
               extension.Equals(".png", StringComparison.OrdinalIgnoreCase);
    }

    private static string SanitizeFileName(string value)
    {
        foreach (var invalidChar in Path.GetInvalidFileNameChars())
        {
            value = value.Replace(invalidChar, '_');
        }

        return value;
    }

    private static Student CopyStudent(Student student)
    {
        return new Student
        {
            Id = student.Id,
            Lrn = student.Lrn,
            Fullname = student.Fullname,
            Address = student.Address,
            Sex = student.Sex,
            BirthDate = student.BirthDate,
            TrackCode = student.TrackCode,
            Guardian = student.Guardian,
            Year1 = student.Year1,
            Y1Section = student.Y1Section,
            Year2 = student.Year2,
            Y2Section = student.Y2Section,
            Year3 = student.Year3,
            Y3Section = student.Y3Section,
            Year4 = student.Year4,
            Y4Section = student.Y4Section,
            SchoolYear = student.SchoolYear,
            PhotoOriginalPath = student.PhotoOriginalPath,
            PhotoProcessedPath = student.PhotoProcessedPath,
            PhotoPreviewPath = student.PhotoPreviewPath,
            SignaturePath = student.SignaturePath,
            PhotoStatus = student.PhotoStatus,
            RecordStatus = student.RecordStatus,
            CreatedAt = student.CreatedAt,
            UpdatedAt = student.UpdatedAt
        };
    }
}
