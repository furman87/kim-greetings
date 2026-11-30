namespace Kim;

public sealed record StartingPoint(string Heading, string Script);

public sealed class GreetingCopy(string dataDirectory, string recipientName, ILogger<GreetingCopy> logger)
{
    private readonly string _introPath = Path.Combine(dataDirectory, "intro.txt");
    private readonly string _startingPointPath = Path.Combine(dataDirectory, "starting-point.txt");
    private readonly string _defaultIntro =
        $"We’re making a surprise video for {recipientName}. Send a quick hello, a favorite memory, or a little encouragement. It’ll mean a lot to see your face.";
    private readonly StartingPoint _defaultStartingPoint = new(
        "Need a starting point?",
        $"“Hi {recipientName}, it’s [your name] from [how you know her]. I still smile when I think about [a favorite memory]. I wanted to say hello and let you know I’m thinking of you.”");

    public void CreateMissingFiles()
    {
        CreateIfMissing(_introPath, _defaultIntro);
        var newline = Environment.NewLine;
        CreateIfMissing(_startingPointPath, $"{_defaultStartingPoint.Heading}{newline}{newline}{_defaultStartingPoint.Script}");
    }

    public string ReadIntro()
    {
        var text = ReadText(_introPath)?.Trim();
        return string.IsNullOrEmpty(text) ? _defaultIntro : text;
    }

    public StartingPoint ReadStartingPoint()
    {
        using var reader = new StringReader(ReadText(_startingPointPath) ?? string.Empty);
        var heading = reader.ReadLine()?.Trim();
        var script = reader.ReadToEnd().Trim();

        return new StartingPoint(
            string.IsNullOrEmpty(heading) ? _defaultStartingPoint.Heading : heading,
            string.IsNullOrEmpty(script) ? _defaultStartingPoint.Script : script);
    }

    private void CreateIfMissing(string path, string text)
    {
        if (File.Exists(path))
        {
            return;
        }

        try
        {
            using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read);
            using var writer = new StreamWriter(file);
            writer.WriteLine(text);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(exception, "Could not create greeting copy file {CopyPath}", path);
        }
    }

    private string? ReadText(string path)
    {
        try
        {
            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(file);
            return reader.ReadToEnd();
        }
        catch (FileNotFoundException)
        {
            return null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(exception, "Could not read greeting copy file {CopyPath}", path);
            return null;
        }
    }
}
