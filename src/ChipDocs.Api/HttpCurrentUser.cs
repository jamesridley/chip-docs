using ChipDocs.Core;

namespace ChipDocs.Api;

/// <summary>
/// Reads the signed-in user from the request. Until authentication is added (Entra ID or
/// ASP.NET Core Identity) every request is anonymous and the audit columns stay null.
/// </summary>
public sealed class HttpCurrentUser(IHttpContextAccessor accessor) : ICurrentUser
{
    public string? UserId =>
        accessor.HttpContext?.User.Identity is { IsAuthenticated: true } identity ? identity.Name : null;
}
