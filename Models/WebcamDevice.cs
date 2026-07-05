namespace SchoolIdManagementSystem.Models;

public sealed class WebcamDevice
{
    public int Index { get; set; }
    public string Name { get; set; } = string.Empty;

    public override string ToString() => Name;
}
