namespace ABook.Agents;

public static class AgentCreatedBy
{
    public const string Writer = "agent:Writer";
    public const string Editor = "agent:Editor";
    public const string Characters = "agent:Characters";
    public const string PlotThreads = "agent:PlotThreads";
    /// <summary>A change the author approved in the book chat of an Interactive book.</summary>
    public const string BookChat = "agent:BookChat";
    /// <summary>Found by the chapter summarizer in an Autonomous book and applied directly.</summary>
    public const string Summarizer = "agent:Summarizer";
    /// <summary>An edit the owner made in the private chat with the Telegram bot (a card).</summary>
    public const string Telegram = "telegram";
    /// <summary>The chapter was split in two: this version holds the first half's outline, with the prose cleared.</summary>
    public const string Split = "split";
    /// <summary>The next chapter was joined onto this one. Not a manual source: it never amends the version before the merge.</summary>
    public const string Merge = "merge";
}
