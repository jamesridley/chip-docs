namespace ChipDocs.Core.Entities;

public enum ChipLifecycle
{
    Unknown,
    Active,
    NotRecommendedForNewDesigns,
    EndOfLife,
}

public enum DocumentType
{
    Datasheet,
    ReferenceManual,
    Errata,
    ApplicationNote,
    ProgrammingManual,
    UserGuide,
    Other,
}

public enum SummarySource
{
    Manual,
    Ai,
}

public enum NoteSource
{
    Manual,
    Ai,

    /// <summary>Written by AI, then changed by a person.</summary>
    AiEdited,
}
