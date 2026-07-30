namespace SchoolIdManagementSystem.Models;

public sealed class AuditLog
{
    public int Id { get; set; }
    public string TimestampUtc { get; set; } = string.Empty;
    public string EventType { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public string Result { get; set; } = string.Empty;
    public string? EntityType { get; set; }
    public string? EntityId { get; set; }
    public string Actor { get; set; } = string.Empty;
    public string Summary { get; set; } = string.Empty;
    public string CorrelationId { get; set; } = string.Empty;
}
