namespace SchoolIdManagementSystem.Models;

public sealed class PrintLog
{
    public int Id { get; set; }
    public string? StudentLrn { get; set; }
    public string? StudentName { get; set; }
    public string? Facilitator { get; set; }
    public string? TemplateUsed { get; set; }
    public string? PrintType { get; set; }
    public int IdsPerPage { get; set; }
    public string? PrintedAt { get; set; }
}
