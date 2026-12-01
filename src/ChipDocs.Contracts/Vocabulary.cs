namespace ChipDocs.Contracts;

/// <summary>Allowed values for string-typed fields. Kept in step with the Core enums by a test.</summary>
public static class Vocabulary
{
    public static IReadOnlyList<string> Lifecycles { get; } =
        ["Unknown", "Active", "NotRecommendedForNewDesigns", "EndOfLife"];

    public static IReadOnlyList<string> DocumentTypes { get; } =
        ["Datasheet", "ReferenceManual", "Errata", "ApplicationNote", "ProgrammingManual", "UserGuide", "Other"];
}

public sealed record ManufacturerListItem(Guid Id, string Name, int ChipCount);
