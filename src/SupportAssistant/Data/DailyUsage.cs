namespace SupportAssistant.Data;

/// <summary>Number of calls to the real LLM services on one day (UTC).</summary>
public class DailyUsage
{
    public DateOnly Day { get; init; }
    public int Calls { get; init; }
}
