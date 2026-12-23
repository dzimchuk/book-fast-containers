using Microsoft.AspNetCore.WebUtilities;

namespace BookFast.Web.Guest.Authentication;

internal sealed class IdentityLinks(Uri publicAuthority)
{
    public string Account => new Uri(publicAuthority, "Identity/Account/Manage").ToString();

    public string Register(string returnUrl) =>
        QueryHelpers.AddQueryString(new Uri(publicAuthority, "Identity/Account/Register").ToString(), "returnUrl", returnUrl);
}
