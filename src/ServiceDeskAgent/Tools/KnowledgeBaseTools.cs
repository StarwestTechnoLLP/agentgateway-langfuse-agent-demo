using System.ComponentModel;
using ServiceDeskAgent.Data;

namespace ServiceDeskAgent.Tools;

public sealed record KnowledgeBaseHit(string Id, string Title, string[] Steps, int Score);

public static class KnowledgeBaseTools
{
    [Description("Searches the IT knowledge base for troubleshooting articles. Returns the best matching articles with their resolution steps, most relevant first.")]
    public static IReadOnlyList<KnowledgeBaseHit> SearchKnowledgeBase(
        [Description("Symptoms or keywords, e.g. 'Outlook crashes on start'")] string query)
    {
        var words = query
            .Split([' ', ',', '.', '-', '/'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(w => w.ToLowerInvariant())
            .ToHashSet();

        return DemoData.KnowledgeBase
            .Select(a => new KnowledgeBaseHit(a.Id, a.Title, a.Steps, a.Keywords.Count(words.Contains)))
            .Where(hit => hit.Score > 0)
            .OrderByDescending(hit => hit.Score)
            .Take(3)
            .ToList();
    }
}
