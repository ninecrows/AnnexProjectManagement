namespace AnnexPlanning.Core.Model;

/// <summary>Something the parser or solver wants the user to know about. Never fatal on its own.</summary>
public sealed record Diagnostic(Severity Severity, string Message, string? Source = null, int? Line = null)
{
    public override string ToString()
    {
        var where = Source is null ? "" : Line is null ? $"{Source}: " : $"{Source}({Line}): ";
        return $"{Severity}: {where}{Message}";
    }
}
