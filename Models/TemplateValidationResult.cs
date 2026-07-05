namespace SchoolIdManagementSystem.Models;

public sealed class TemplateValidationResult
{
    public List<string> Errors { get; } = [];
    public List<string> Warnings { get; } = [];
    public bool IsValid => Errors.Count == 0;
    public string Message => string.Join(" ", Errors.Concat(Warnings));

    public void AddError(string message)
    {
        Errors.Add(message);
    }

    public void AddWarning(string message)
    {
        Warnings.Add(message);
    }
}
