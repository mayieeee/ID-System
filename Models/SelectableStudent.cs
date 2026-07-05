using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace SchoolIdManagementSystem.Models;

public sealed class SelectableStudent : INotifyPropertyChanged
{
    private bool _isSelected;

    public SelectableStudent(Student student)
    {
        Student = student;
    }

    public Student Student { get; }
    public string Lrn => Student.Lrn;
    public string Fullname => Student.Fullname;
    public string? SchoolYear => Student.SchoolYear;
    public string? TrackCode => Student.TrackCode;
    public string PhotoStatus => Student.PhotoStatus;
    public string GradeSection => Student.Year2 is not null
        ? $"{Student.Year2} - {Student.Y2Section}"
        : $"{Student.Year1} - {Student.Y1Section}";

    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            _isSelected = value;
            OnPropertyChanged();
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}
