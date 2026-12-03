using System.Security.Claims;

namespace SuperShoes;

public static class ClaimsPrincipalExtensions
{
    public static int GetUserId(this ClaimsPrincipal principal)
    {
        var value = principal.FindFirstValue(ClaimTypes.NameIdentifier);
        return int.TryParse(value, out var id) ? id : 0;
    }

    public static string GetFullName(this ClaimsPrincipal principal) =>
        principal.FindFirstValue(ClaimTypes.Name) ?? "Гость";

    public static string GetRoleCode(this ClaimsPrincipal principal) =>
        principal.FindFirstValue(ClaimTypes.Role) ?? "guest";

    public static string GetRoleName(this ClaimsPrincipal principal) =>
        principal.FindFirstValue("RoleName") ?? "Гость";

    public static bool IsStaff(this ClaimsPrincipal principal) =>
        principal.IsInRole("admin") || principal.IsInRole("manager");
}