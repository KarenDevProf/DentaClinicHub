using System.Security.Claims;
using DentaClinicHub.Application.Common;
using Microsoft.EntityFrameworkCore;

namespace DentaClinicHub.Api.Infrastructure;

/// <summary>Maps the authenticated principal (issuer + sub) to a DentaClinicHub user.</summary>
internal sealed class CurrentUser(IHttpContextAccessor httpContextAccessor, IAppDbContext db)
{
    private Guid? _userId;
    private bool _resolved;

    public async Task<Guid?> GetUserIdAsync(CancellationToken cancellationToken)
    {
        if (_resolved)
        {
            return _userId;
        }

        _resolved = true;
        var principal = httpContextAccessor.HttpContext?.User;
        if (principal?.Identity?.IsAuthenticated != true)
        {
            return null;
        }

        var subjectClaim = principal.FindFirst("sub") ?? principal.FindFirst(ClaimTypes.NameIdentifier);
        if (subjectClaim is null)
        {
            return null;
        }

        var issuer = principal.FindFirst("iss")?.Value ?? subjectClaim.Issuer;
        var subject = subjectClaim.Value;

        _userId = await db.Users.AsNoTracking()
            .Where(u => u.IdentityIssuer == issuer && u.IdentitySubject == subject && !u.IsDisabled)
            .Select(u => (Guid?)u.Id)
            .SingleOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);
        return _userId;
    }
}
