using CueResolve.Domain.Organizations;
using static CueResolve.Domain.Organizations.OrganizationRole;

namespace CueResolve.UnitTests;

public class OrganizationRoleTests
{
    [Theory]
    [InlineData(Admin, true, true)]
    [InlineData(ProductionManager, false, true)]
    [InlineData(StageManager, false, false)]
    [InlineData(BoxOffice, false, false)]
    [InlineData(Cast, false, false)]
    [InlineData(Crew, false, false)]
    public void Only_managers_manage(OrganizationRole role, bool members, bool invites)
    {
        Assert.Equal(members, role.CanManageMembers());
        Assert.Equal(invites, role.CanManageInvites());
    }

    [Theory]
    [InlineData(Admin, true, true)]
    [InlineData(ProductionManager, true, true)]
    [InlineData(StageManager, true, false)]
    [InlineData(BoxOffice, false, false)]
    [InlineData(Cast, false, false)]
    [InlineData(Crew, false, false)]
    public void Contacts_and_activity_are_for_few(OrganizationRole role, bool view, bool manage)
    {
        Assert.Equal(view, role.CanViewContacts());
        Assert.Equal(manage, role.CanManageContacts());
        Assert.Equal(manage, role.CanViewActivity());
    }

    [Theory]
    [InlineData(Admin, true, true)]
    [InlineData(ProductionManager, true, true)]
    [InlineData(StageManager, true, true)]
    [InlineData(BoxOffice, false, false)]
    [InlineData(Cast, false, false)]
    [InlineData(Crew, false, true)]
    public void Three_roles_manage_the_inventory_and_crew_lend(OrganizationRole role, bool manage, bool lend)
    {
        Assert.Equal(manage, role.CanManageInventory());
        Assert.Equal(lend, role.CanLendItems());
    }

    [Theory]
    [InlineData(Admin, Admin, true)]
    [InlineData(Admin, Cast, true)]
    [InlineData(ProductionManager, Admin, false)]
    [InlineData(ProductionManager, ProductionManager, true)]
    [InlineData(ProductionManager, Crew, true)]
    [InlineData(StageManager, Cast, false)]
    public void Nobody_invites_above_their_own_access(OrganizationRole role, OrganizationRole invited, bool allowed) =>
        Assert.Equal(allowed, role.CanInvite(invited));
}
