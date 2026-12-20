using Microsoft.AspNetCore.Identity;

namespace TaxiPark.Infrastructure.Identity;

public sealed class ApplicationUser : IdentityUser<Guid>
{
    public string FullName { get; set; } = string.Empty;
    public DateTimeOffset CreatedAtUtc { get; set; } = DateTimeOffset.UtcNow;
    public string? BankCardToken { get; set; }
    public string? BankCardMask { get; set; }
}
