namespace IRI.Maptor.Samples.Versioning;

[Flags]
public enum SampleRole
{
    None = 0,
    Edit = 1,
    Review = 2,
    Approve = 4,
    HistoryRead = 8,
}

/// <summary>A made-up person of the sample. The API reads who is calling from the <see cref="SampleUsers.Header"/> header.</summary>
public record SampleUser(int Id, string Name, SampleRole Roles);

public static class SampleUsers
{
    /// <summary>The request header that carries the caller's user id. A sample stand-in for a signed token.</summary>
    public const string Header = "X-Sample-User";

    public static readonly SampleUser Erik = new(1, "Erik Lindqvist", SampleRole.Edit | SampleRole.HistoryRead);

    public static readonly SampleUser Mila = new(2, "Mila Novak", SampleRole.Edit | SampleRole.HistoryRead);

    public static readonly SampleUser Jonas = new(3, "Jonas Weber", SampleRole.Edit | SampleRole.HistoryRead);

    public static readonly SampleUser Rosa = new(10, "Rosa Marchetti", SampleRole.Review | SampleRole.HistoryRead);

    public static readonly SampleUser Clara = new(11, "Clara Dubois", SampleRole.Review | SampleRole.HistoryRead);

    public static readonly SampleUser Anton = new(20, "Anton Keller", SampleRole.Approve | SampleRole.HistoryRead);

    public static readonly IReadOnlyList<SampleUser> All = new[] { Erik, Mila, Jonas, Rosa, Clara, Anton };

    public static SampleUser? Find(int id) => All.FirstOrDefault(u => u.Id == id);
}
