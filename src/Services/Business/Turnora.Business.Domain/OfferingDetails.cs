namespace Turnora.Business.Domain;

public sealed record OfferingDetails
{
    public string Name { get; }
    public int DurationMinutes { get; }
    public IReadOnlyList<string> Checklist { get; }

    public OfferingDetails(string? name, int durationMinutes, IReadOnlyList<string?>? checklist)
    {
        Name = Clean(name, 80);
        if (durationMinutes is < 1 or > 240 || checklist is null || checklist.Count > 12)
            throw new InvalidOffering();
        DurationMinutes = durationMinutes;
        Checklist = Array.AsReadOnly(checklist.Select(item => Clean(item, 160)).ToArray());
    }

    private static string Clean(string? value, int limit)
    {
        var clean = value?.Trim();
        if (string.IsNullOrEmpty(clean) || clean.Length > limit || clean.Any(char.IsControl))
            throw new InvalidOffering();
        return clean;
    }
}

public sealed class InvalidOffering : Exception;
