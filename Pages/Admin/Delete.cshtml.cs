using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Data.Sqlite;

namespace Kim.Pages.Admin;

[Authorize]
[RequestSizeLimit(4096)]
public sealed class DeleteModel(UploadStore store, ILogger<DeleteModel> logger) : PageModel
{
    public VideoSubmission? Submission { get; private set; }
    public string? ErrorMessage { get; private set; }

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid id, CancellationToken cancellationToken)
    {
        Submission = await store.FindAsync(id, cancellationToken);
        return Submission is null ? NotFound() : Page();
    }

    public async Task<IActionResult> OnPostAsync(
        [FromRoute] Guid id, [FromForm] string? storedFilename, [FromForm] string? confirmation,
        CancellationToken cancellationToken)
    {
        Submission = await store.FindAsync(id, cancellationToken);
        if (Submission is null || Submission.StoredFilename != storedFilename)
        {
            return NotFound();
        }

        if (!string.Equals(confirmation, "DELETE", StringComparison.Ordinal))
        {
            ErrorMessage = "Type DELETE exactly, in all caps.";
            Response.StatusCode = StatusCodes.Status400BadRequest;
            return Page();
        }

        try
        {
            await store.DeleteAsync(Submission, cancellationToken);
        }
        catch (Exception exception) when (exception is IOException or SqliteException or UnauthorizedAccessException)
        {
            logger.LogWarning(exception, "Could not delete submission {SubmissionId}", id);
            ErrorMessage = "The video couldn’t be deleted. You can try again.";
            Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
            return Page();
        }

        TempData["VideoDeleted"] = true;
        return RedirectToPage("/Admin/Index");
    }
}
