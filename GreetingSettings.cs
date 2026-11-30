namespace Kim;

public sealed class GreetingSettings
{
    public string RecipientName { get; init; } = "Kim";
    public string DataDirectory { get; init; } = "data";
    public string? InviteCode { get; init; }
    public string? AdminPassword { get; init; }
    public string? DeadlineText { get; init; }
    public bool AcceptUploads { get; init; } = true;
}
