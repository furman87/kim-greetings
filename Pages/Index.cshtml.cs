using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Data.Sqlite;

namespace Kim.Pages;

[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class IndexModel(
    GreetingSettings greeting, UploadStore store, GreetingCopy greetingCopy, ILogger<IndexModel> logger) : PageModel
{
    public GreetingSettings Greeting { get; } = greeting;
    public bool Received { get; private set; }
    public string? ErrorMessage { get; private set; }
    public string UploadSizeError => $"This clip is over {Greeting.MaxUploadMb} MB. Try trimming it on your phone, then select it again.";
    public string Intro => greetingCopy.ReadIntro();
    public StartingPoint StartingPoint => greetingCopy.ReadStartingPoint();

    [BindProperty]
    public Guid SubmissionId { get; set; }

    [BindProperty]
    public string? Sender { get; set; }

    [BindProperty]
    public IFormFile? Video { get; set; }

    public void OnGet() => SubmissionId = Guid.NewGuid();

    public async Task<IActionResult> OnPostAsync(CancellationToken cancellationToken)
    {
        if (!Greeting.AcceptUploads)
        {
            return Error("We’ve finished collecting videos.", StatusCodes.Status409Conflict);
        }

        var sender = Sender?.Trim();
        if (string.IsNullOrEmpty(sender) || sender.Length > 100 || sender.Any(char.IsControl))
        {
            return Error("Enter your name using 100 characters or fewer.");
        }

        if (Video is null || Video.Length == 0 || Request.Form.Files.Count != 1)
        {
            return Error("Choose one video to upload.");
        }

        if (Video.Length > Greeting.MaxUploadBytes)
        {
            return Error(UploadSizeError, StatusCodes.Status413PayloadTooLarge);
        }

        if (SubmissionId == Guid.Empty)
        {
            ModelState.Remove(nameof(SubmissionId));
            SubmissionId = Guid.NewGuid();
            return Error("The form expired. Choose your video again and retry.");
        }

        var originalName = Path.GetFileName(Video.FileName.Replace('\\', '/'));
        var extension = Path.GetExtension(originalName).ToLowerInvariant();
        try
        {
            if (!await UploadStore.IsSupportedVideoAsync(Video, extension, cancellationToken))
            {
                return Error("Choose an MP4, MOV, or M4V video recorded on your phone.");
            }

            await store.SaveAsync(SubmissionId, sender, originalName, extension, Video, cancellationToken);
        }
        catch (Exception exception) when (exception is IOException or SqliteException or UnauthorizedAccessException)
        {
            logger.LogError(exception, "Could not save an upload for submission {SubmissionId}", SubmissionId);
            return Error("Your video couldn’t be saved. Please try again.", StatusCodes.Status503ServiceUnavailable);
        }

        if (WantsJson)
        {
            return new JsonResult(new { received = true });
        }

        Received = true;
        return Page();
    }

    private bool WantsJson => Request.GetTypedHeaders().Accept?.Any(
        value => value.MediaType == "application/json") == true;

    private IActionResult Error(string message, int status = StatusCodes.Status400BadRequest)
    {
        if (WantsJson)
        {
            return new JsonResult(new { error = message }) { StatusCode = status };
        }

        ErrorMessage = message;
        Response.StatusCode = status;
        return Page();
    }
}
