using System.Text;
using System.Text.Json;
using ABook.Core.Interfaces;
using ABook.Core.Models;
using ABook.Core.Text;
using Microsoft.Extensions.Logging;

namespace ABook.Agents;

/// <summary>
/// One problem the plan review found. <paramref name="Chapter"/> is null for one of the whole plan. With a
/// <paramref name="ReplacementText"/> the chapter's outline is changed: <paramref name="OriginalText"/> (a passage of it) is
/// replaced, or, when that is empty, the text is added at its end.
/// </summary>
public sealed record PlanIssue(int? Chapter, string Problem, string OriginalText, string ReplacementText);

/// <summary>
/// The review of the whole plan before the first chapter is written (<see cref="Book.PlanReviewEnabled"/>): one LLM call that
/// reads every outline together, which the pre-check of a single chapter cannot do.
/// </summary>
public partial class ContinuityCheckerAgent
{
    /// <summary>
    /// Reviews the plan and changes the outlines it has a fix for, a passage at a time, so nothing else in them is lost. The
    /// briefs and dates are never touched. What was found and done is posted as a note. Best effort: the book is written
    /// without it when the call or its answer fails.
    /// </summary>
    public async Task ReviewPlanAsync(int bookId, CancellationToken ct = default)
    {
        var book = await Repo.GetByIdAsync(bookId) ?? throw new InvalidOperationException($"Book {bookId} not found.");
        var chapters = (await Repo.GetChaptersAsync(bookId)).Where(c => !c.IsArchived).OrderBy(c => c.Number).ToList();
        // One chapter has nothing to be compared with; its own pre-check is enough.
        if (chapters.Count < 2) return;

        await ReportRunningAsync(bookId, AgentRole.ContinuityChecker, null, ct);
        string note;
        try
        {
            var (client, config) = await GetChatClientAsync(bookId);
            var (context, _) = await BuildStructuredContextAsync(bookId, null);
            var messages = new List<LlmMessage>
            {
                LlmMessage.System(Prompts.Current.PlanReviewSystem(book)),
                LlmMessage.User(Prompts.Current.PlanReviewUser(chapters, context + await SeriesBlockAsync(bookId, ct))),
            };
            var raw = await StreamResponseAsync(client, config, messages, bookId, null, AgentRole.ContinuityChecker, ct,
                jsonSchema: PlanReviewSchema, forwardToUi: false);
            var issues = ParsePlanReview(ExtractJson(raw, '{', '}'));
            note = issues.Count == 0 ? Texts.T("agents.planReview.clean") : await ApplyPlanReviewAsync(bookId, chapters, issues, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            Logger.LogWarning(ex, "[Book {BookId}] The plan review failed — writing goes on without it.", bookId);
            Repo.DiscardPendingChanges();
            note = Texts.T("agents.planReview.failed", new { detail = ex.Message });
        }
        await ReportNoteAsync(bookId, null, AgentRole.ContinuityChecker, note, ct);
        await Notifier.NotifyStatusChangedAsync(bookId, AgentRole.ContinuityChecker, RunStates.Done, null, ct);
    }

    /// <summary>Saves the fixes and returns the note: every problem, with the passage as it was and as it is for a changed outline.</summary>
    private async Task<string> ApplyPlanReviewAsync(int bookId, IReadOnlyList<Chapter> chapters, IReadOnlyList<PlanIssue> issues, CancellationToken ct)
    {
        var changed = 0;
        var lines = new List<string>();
        foreach (var group in issues.GroupBy(i => chapters.FirstOrDefault(c => c.Number == i.Chapter)).OrderBy(g => g.Key?.Number ?? 0))
        {
            var planned = group.Key;
            var (outline, applied) = planned is null ? ("", []) : ApplyPlanFixes(planned.Outline, group);
            if (planned is not null && applied.Count > 0)
            {
                await SaveOutlineAsync(bookId, planned.Id, outline, ct);
                changed++;
            }
            var place = planned is null ? "" : $"**{Texts.T("agents.planReview.chapter", new { n = planned.Number, title = planned.Title })}:** ";
            foreach (var issue in group)
            {
                var line = new StringBuilder("- ").Append(place).Append(issue.Problem);
                if (!applied.Contains(issue)) line.Append(' ').Append(Texts.T("agents.planReview.yours"));
                else if (issue.OriginalText.Trim().Length == 0) line.Append("\n  ").Append(Texts.T("agents.planReview.added", new { text = issue.ReplacementText.Trim() }));
                else line.Append("\n  ").Append(Texts.T("agents.planReview.replaced", new { before = issue.OriginalText.Trim(), after = issue.ReplacementText.Trim() }));
                lines.Add(line.ToString());
            }
        }
        return Texts.T("agents.planReview.found", new { count = issues.Count, changed }) + "\n\n" + string.Join("\n", lines);
    }

    /// <summary>The outline with the fixes that could be placed, and which those are.</summary>
    internal static (string Outline, IReadOnlyList<PlanIssue> Applied) ApplyPlanFixes(string outline, IEnumerable<PlanIssue> issues)
    {
        var applied = new List<PlanIssue>();
        foreach (var issue in issues)
        {
            var text = issue.ReplacementText.Trim();
            // Nothing to put in its place: an event is never just cut out of the plan.
            if (text.Length == 0) continue;
            var original = issue.OriginalText.Trim();
            if (original.Length == 0) outline = (outline.TrimEnd() + "\n\n" + text).Trim();
            else
            {
                var at = EditorAgent.FindPatchLocation(outline, new CheckerIssue("continuity", "", "", original, text));
                if (at.Offset < 0) continue;
                // Offsets count in the text with its whitespace normalized.
                outline = EditorAgent.NormalizeWhitespace(outline)
                    .Remove(at.Offset, EditorAgent.NormalizeWhitespace(original).Length).Insert(at.Offset, text);
            }
            applied.Add(issue);
        }
        return (outline, applied);
    }

    internal static IReadOnlyList<PlanIssue> ParsePlanReview(string json)
    {
        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("issues", out var list) || list.ValueKind != JsonValueKind.Array)
            throw new FormatException(Texts.T("agents.planReview.unreadable"));
        return list.EnumerateArray()
            .Select(i => new PlanIssue(LenientJson.Int(i, "chapter") is int n and > 0 ? n : null, LenientJson.Text(i, "problem").Trim(),
                LenientJson.Text(i, "originalText"), LenientJson.Text(i, "replacementText")))
            .Where(i => i.Problem.Length > 0).ToList();
    }

    private const string PlanReviewSchema = """
        {
          "type": "object",
          "properties": {
            "issues": {
              "type": "array",
              "items": {
                "type": "object",
                "properties": {
                  "chapter": { "type": ["integer", "null"] },
                  "problem": { "type": "string" },
                  "originalText": { "type": "string" },
                  "replacementText": { "type": "string" }
                },
                "required": ["chapter", "problem", "originalText", "replacementText"],
                "additionalProperties": false
              }
            }
          },
          "required": ["issues"],
          "additionalProperties": false
        }
        """;
}
