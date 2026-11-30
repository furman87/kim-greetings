using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.RateLimiting;

namespace Kim.Pages.Admin;

[AllowAnonymous]
[EnableRateLimiting("admin-sign-in")]
[RequestSizeLimit(4096)]
public sealed class SignInModel(AdminCredentials credentials) : PageModel
{
    [BindProperty]
    public string? Password { get; set; }

    public bool SignInFailed { get; private set; }

    public IActionResult OnGet() =>
        User.Identity?.IsAuthenticated == true ? RedirectToPage("/Admin/Index") : Page();

    public async Task<IActionResult> OnPostAsync()
    {
        if (credentials.SignIn(Password) is not { } principal)
        {
            SignInFailed = true;
            return Page();
        }

        await HttpContext.SignInAsync(principal);
        return RedirectToPage("/Admin/Index");
    }
}
