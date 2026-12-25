using Microsoft.AspNetCore.Identity;

namespace CueResolve.Infrastructure.Identity;

public class AppUser : IdentityUser<Guid>
{
    public string DisplayName { get; set; } = "";
}
