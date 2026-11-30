using System.ComponentModel;
using System.Text.RegularExpressions;
using ServiceDeskAgent.Data;

namespace ServiceDeskAgent.Tools;

public sealed record KnowledgeBaseHit(string Id, string Title, string[] Steps, double Relevance);

public static partial class KnowledgeBaseTools
{
    /// <summary>
    /// Full-text search over the knowledge base with SQLite FTS5 (porter stemming, so "crashing"
    /// matches "crash"), ranked by BM25.
    /// </summary>
    [Description("Searches the IT knowledge base for troubleshooting articles. Returns the best matching articles with their resolution steps, most relevant first.")]
    public static async Task<IReadOnlyList<KnowledgeBaseHit>> SearchKnowledgeBase(
        [Description("Symptoms or keywords, e.g. 'Outlook crashes on start'")] string query)
    {
        var terms = Word().Matches(query).Select(m => $"\"{m.Value}\"").Distinct().ToList();
        if (terms.Count == 0)
        {
            return [];
        }

        return await ServiceDeskDatabase.QueryAsync(
            """
            SELECT id, title, steps, round(-bm25(kb_articles), 3)
            FROM kb_articles
            WHERE kb_articles MATCH $match
            ORDER BY bm25(kb_articles)
            LIMIT 3
            """,
            r => new KnowledgeBaseHit(r.GetString(0), r.GetString(1), r.GetString(2).Split('\n', StringSplitOptions.TrimEntries), r.GetDouble(3)),
            ("$match", string.Join(" OR ", terms)));
    }

    [GeneratedRegex(@"[\p{L}\p{N}]+")]
    private static partial Regex Word();
}
