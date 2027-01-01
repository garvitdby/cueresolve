using CueResolve.Domain.Organizations;
using CueResolve.Domain.Productions;
using static CueResolve.Domain.Organizations.OrganizationRole;

namespace CueResolve.UnitTests;

public class ProductionTests
{
    [Theory]
    [InlineData(Admin, true, true)]
    [InlineData(ProductionManager, true, true)]
    [InlineData(StageManager, false, true)]
    [InlineData(BoxOffice, false, false)]
    [InlineData(Cast, false, false)]
    [InlineData(Crew, false, false)]
    public void Stage_managers_change_teams_and_the_schedule_but_not_productions(OrganizationRole role, bool productions, bool teams)
    {
        Assert.Equal(productions, role.CanManageProductions());
        Assert.Equal(teams, role.CanManageTeams());
        Assert.Equal(teams, role.CanManageSchedule());
        Assert.Equal(teams, role.CanManageReports());
        // Choosing someone for a team shows the contact list.
        Assert.True(!role.CanManageTeams() || role.CanViewContacts());
    }

    [Theory]
    [InlineData("2027-01-10", "2027-01-12", true)]
    [InlineData("2027-01-10", "2027-01-10", true)]
    [InlineData("2027-01-10", "2027-01-09", false)]
    [InlineData("2027-01-10", null, true)]
    [InlineData(null, "2027-01-10", true)]
    [InlineData(null, null, true)]
    public void Closing_is_not_before_opening(string? opens, string? closes, bool ok) =>
        Assert.Equal(ok, Production.AreInOrder(Date(opens), Date(closes)));

    private static DateOnly? Date(string? value) => value is null ? null : DateOnly.Parse(value);
}
