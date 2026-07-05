namespace SchoolIdManagementSystem.Views;

public sealed class SectionBoardView : PlaceholderView
{
    public SectionBoardView()
    {
        Title = "Section View Board";
        Description = "View students grouped by year level and section, with counts for missing photos and print readiness.";
        PrimaryCardTitle = "Section Groups";
        PrimaryCardText = "Year and section cards will help teachers quickly open rosters and prepare batches for printing.";
    }
}
