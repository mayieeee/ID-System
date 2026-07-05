namespace SchoolIdManagementSystem.Models;

public sealed class PaperSizeOption
{
    public PaperSizeOption(string name, double widthCm, double heightCm)
    {
        Name = name;
        WidthCm = widthCm;
        HeightCm = heightCm;
    }

    public string Name { get; }
    public double WidthCm { get; }
    public double HeightCm { get; }

    public override string ToString() => Name;
}
