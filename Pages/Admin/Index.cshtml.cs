using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Kim.Pages.Admin;

[Authorize]
public sealed class IndexModel(UploadStore store) : PageModel
{
    public IReadOnlyList<VideoSubmission> Submissions { get; private set; } = [];
    public VideoSubmission? Preview { get; private set; }
    public bool PreviewAvailable { get; private set; }

    public async Task OnGetAsync(Guid? watch, CancellationToken cancellationToken)
    {
        Submissions = await store.ListAsync(cancellationToken);
        if (watch is { } id)
        {
            Preview = Submissions.FirstOrDefault(submission => submission.Id == id.ToString("N"));
            PreviewAvailable = Preview is not null && store.FindVideoFile(Preview) is not null;
        }
    }

    public async Task<IActionResult> OnGetVideoAsync(Guid id, bool download, CancellationToken cancellationToken)
    {
        var submission = await store.FindAsync(id, cancellationToken);
        if (submission is null || store.FindVideoFile(submission) is not { } path)
        {
            return NotFound();
        }

        var contentType = Path.GetExtension(path) switch
        {
            ".mov" => "video/quicktime",
            ".mp4" or ".m4v" => "video/mp4",
            _ => null
        };
        if (contentType is null)
        {
            return NotFound();
        }

        return new PhysicalFileResult(path, contentType)
        {
            EnableRangeProcessing = true,
            FileDownloadName = download ? submission.StoredFilename : null
        };
    }

    public async Task<IActionResult> OnPostSignOutAsync()
    {
        await HttpContext.SignOutAsync();
        return RedirectToPage("/Admin/SignIn");
    }

    public static string FormatSize(long bytes) => bytes switch
    {
        >= 1_000_000 => $"{bytes / 1_000_000d:0.#} MB",
        >= 1_000 => $"{bytes / 1_000d:0.#} KB",
        _ => $"{bytes} bytes"
    };
}
