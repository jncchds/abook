using ABook.Core.Interfaces;
using ABook.Core.Models;
using Microsoft.Extensions.Logging;

namespace ABook.Agents;

/// <summary>
/// Renders planned illustrations with the image model. Makes no LLM calls, so the text model can be
/// unloaded first — the LLM and the image model rarely fit in VRAM together.
/// <para>
/// Consistency follows what worked in adate with Z-Image, which takes no reference images: every
/// character has one seed, used for their portrait and for every scene centred on them, and the
/// planner repeats their canonical visual description word for word in each prompt. Style consistency
/// comes from the book's art direction, which is prepended word for word to every prompt here.
/// </para>
/// </summary>
public class IllustrationRenderer
{
    private readonly IBookRepository _repo;
    private readonly IImageGeneratorFactory _imageFactory;
    private readonly ILlmProviderFactory _llmFactory;
    private readonly IBookNotifier _notifier;
    private readonly AgentRunStateService _state;
    private readonly ILogger<IllustrationRenderer> _logger;

    public IllustrationRenderer(
        IBookRepository repo,
        IImageGeneratorFactory imageFactory,
        ILlmProviderFactory llmFactory,
        IBookNotifier notifier,
        AgentRunStateService state,
        ILogger<IllustrationRenderer> logger)
    {
        _repo = repo;
        _imageFactory = imageFactory;
        _llmFactory = llmFactory;
        _notifier = notifier;
        _state = state;
        _logger = logger;
    }

    public async Task RenderAsync(int bookId, RenderRequest request, CancellationToken ct)
    {
        var book = await _repo.GetByIdAsync(bookId) ?? throw new InvalidOperationException($"Book {bookId} not found.");
        var config = await _repo.GetLlmConfigAsync(bookId)
            ?? throw new InvalidOperationException(LlmConfiguration.MissingMessage);
        if (!config.HasImageGeneration())
            throw new InvalidOperationException(
                Texts.T("agents.noImageEndpoint"));

        var cards = (await _repo.GetAllCharacterCardsAsync(bookId)).ToDictionary(c => c.Id);
        var targets = await SelectTargetsAsync(bookId, request, cards);
        if (targets.Count == 0)
        {
            await _notifier.NotifyWorkflowProgressAsync(bookId, Texts.T("agents.nothingToRender"), false, ct);
            return;
        }

        if (config.UnloadLlmBeforeRender)
            await UnloadLlmAsync(bookId, config, ct);

        var generator = _imageFactory.Create(config);
        var health = await generator.CheckHealthAsync(ct);
        if (!health.Ready)
            throw new InvalidOperationException(
                Texts.T("agents.imageServerNotReady", new { endpoint = config.ImageEndpoint, status = health.Status, detail = health.Detail is null ? "" : $", {health.Detail}" }));
        if (health.Status == "idle" && health.Detail is not null)
            await _notifier.NotifyWorkflowProgressAsync(bookId, Texts.T("agents.noImageModel", new { detail = health.Detail }), false, ct);

        var chapterNumbers = (await _repo.GetChaptersAsync(bookId, includeArchived: true)).ToDictionary(c => c.Id, c => c.Number);
        var failures = 0;
        for (int i = 0; i < targets.Count; i++)
        {
            ct.ThrowIfCancellationRequested();
            var ill = targets[i];
            await _state.ReportStepAsync(_notifier, bookId, AgentRole.Illustrator, ill.ChapterId, ct);
            await _notifier.NotifyWorkflowProgressAsync(bookId,
                Texts.T("agents.rendering", new { i = i + 1, total = targets.Count, what = Describe(ill, cards, chapterNumbers) }), false, ct);

            var reroll = request.Reroll && request.Scope == RenderScope.Single;
            var seed = reroll ? Random.Shared.NextInt64(1, int.MaxValue) : SeedFor(bookId, ill, cards);
            var (width, height) = config.ImageSize(ill.Orientation);
            try
            {
                var image = await generator.GenerateAsync(
                    new ImageRequest
                    {
                        Prompt = ComposePrompt(book, ill),
                        NegativePrompt = ComposeNegative(book, ill),
                        Seed = seed,
                        Width = width,
                        Height = height,
                    }, ct);
                await _repo.SaveRenderedImageAsync(bookId, ill.Id, new BookImage
                {
                    Data = image.Data,
                    ContentType = image.MediaType,
                    Width = width,
                    Height = height,
                    Seed = image.Seed ?? seed,
                });
                if (reroll) await KeepRerolledSeedAsync(bookId, ill, seed, cards);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (Exception ex)
            {
                failures++;
                _logger.LogWarning(ex, "[Book {BookId}] Rendering illustration {IllustrationId} failed.", bookId, ill.Id);
                var fresh = await _repo.GetIllustrationAsync(bookId, ill.Id);
                if (fresh is not null)
                {
                    fresh.Status = IllustrationStatus.Failed;
                    fresh.Error = AgentBase.DescribeFailure(ex, false, config.ImageTimeoutMs);
                    await _repo.UpdateIllustrationAsync(fresh);
                }
            }
            await _notifier.NotifyIllustrationsUpdatedAsync(bookId, ill.Id, ct);
        }

        var rendered = targets.Count - failures;
        await _notifier.NotifyWorkflowProgressAsync(bookId,
            Texts.T("agents.rendered", new { rendered, count = targets.Count }), false, ct);
        if (failures > 0)
            await AgentBase.ReportAgentErrorCoreAsync(_repo, _notifier, _logger, bookId, AgentRole.Illustrator, null,
                Texts.T("agents.renderFailures", new { count = failures }));
    }

    private async Task<List<Illustration>> SelectTargetsAsync(int bookId, RenderRequest request, IReadOnlyDictionary<int, CharacterCard> cards)
    {
        var all = await _repo.GetIllustrationsAsync(bookId);
        var activeChapters = (await _repo.GetChaptersAsync(bookId)).OrderBy(c => c.Number).ToList();
        var chapterOrder = activeChapters.Select((c, i) => (c.Id, i)).ToDictionary(x => x.Id, x => x.i);

        bool Pending(Illustration i) => i.Status != IllustrationStatus.Rendered;
        bool Live(Illustration i) => i.Kind switch
        {
            // Archived chapters and characters take no part in generation.
            IllustrationKind.Scene => i.ChapterId is int id && chapterOrder.ContainsKey(id),
            IllustrationKind.Portrait => i.CharacterCardId is int c && cards.TryGetValue(c, out var card) && !card.IsArchived,
            _ => true,
        };
        IEnumerable<Illustration> ReadingOrder(IEnumerable<Illustration> items) => items
            .OrderBy(i => i.Kind switch { IllustrationKind.Portrait => 0, IllustrationKind.Cover => 1, _ => 2 })
            .ThenBy(i => i.ChapterId is int id && chapterOrder.TryGetValue(id, out var o) ? o : 0)
            .ThenBy(i => i.ParagraphNumber).ThenBy(i => i.SortOrder);

        var live = all.Where(Live);
        return request.Scope switch
        {
            RenderScope.All => ReadingOrder(live.Where(Pending)).ToList(),
            RenderScope.Portraits => ReadingOrder(live.Where(i => i.Kind == IllustrationKind.Portrait && Pending(i))).ToList(),
            RenderScope.Chapter => ReadingOrder(live.Where(i => i.ChapterId == request.TargetId && Pending(i))).ToList(),
            RenderScope.Character => ReadingOrder(live.Where(i =>
                i.CharacterCardId == request.TargetId
                || (i.Kind != IllustrationKind.Portrait && i.FocusCharacterId == request.TargetId))).ToList(),
            RenderScope.Single => all.Where(i => i.Id == request.TargetId).ToList(),
            _ => [],
        };
    }

    /// <summary>The book's art direction, word for word, then what this image shows — the same style for every image.</summary>
    internal static string ComposePrompt(Book book, Illustration ill) =>
        string.IsNullOrWhiteSpace(book.IllustrationStyle)
            ? ill.Prompt
            : $"{book.IllustrationStyle.Trim().TrimEnd('.')}. {ill.Prompt.Trim()}";

    internal static string ComposeNegative(Book book, Illustration ill) =>
        string.Join(", ", new[] { book.IllustrationNegativePrompt, ill.NegativePrompt }
            .Select(n => n?.Trim().TrimEnd(',', '.') ?? "")
            .Where(n => n.Length > 0));

    /// <summary>
    /// A re-roll override wins; otherwise a portrait or a scene centred on a character uses that
    /// character's seed, and anything else a seed derived from the illustration.
    /// </summary>
    internal static long SeedFor(int bookId, Illustration ill, IReadOnlyDictionary<int, CharacterCard> cards)
    {
        if (ill.Kind != IllustrationKind.Portrait && ill.Seed is long pinned) return pinned;
        var characterId = ill.Kind == IllustrationKind.Portrait ? ill.CharacterCardId : ill.FocusCharacterId;
        if (characterId is int id && cards.TryGetValue(id, out var card))
            return card.ImageSeed ?? IllustrationPlannerAgent.DeriveSeed(bookId, card.Name.Trim().ToLowerInvariant());
        return IllustrationPlannerAgent.DeriveSeed(bookId, $"illustration:{ill.Id}");
    }

    /// <summary>A re-rolled portrait's seed becomes the character's; a re-rolled scene pins its own.</summary>
    private async Task KeepRerolledSeedAsync(int bookId, Illustration ill, long seed, IReadOnlyDictionary<int, CharacterCard> cards)
    {
        if (ill.Kind == IllustrationKind.Portrait)
        {
            if (ill.CharacterCardId is int id && cards.TryGetValue(id, out var card))
            {
                card.ImageSeed = seed;
                await _repo.UpdateCharacterCardAsync(card);
            }
            return;
        }
        var fresh = await _repo.GetIllustrationAsync(bookId, ill.Id);
        if (fresh is null) return;
        fresh.Seed = seed;
        await _repo.UpdateIllustrationAsync(fresh);
    }

    private async Task UnloadLlmAsync(int bookId, LlmConfiguration config, CancellationToken ct)
    {
        try
        {
            if (await _llmFactory.CreateModelUnloader(config).UnloadAsync(cancellationToken: ct))
                await _notifier.NotifyWorkflowProgressAsync(bookId, Texts.T("agents.unloaded", new { model = config.ModelName }), false, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "[Book {BookId}] Could not unload the LLM before rendering.", bookId);
            await _notifier.NotifyWorkflowProgressAsync(bookId, Texts.T("agents.unloadFailed", new { detail = ex.Message }), false, ct);
        }
    }

    private static string Describe(Illustration ill, IReadOnlyDictionary<int, CharacterCard> cards, IReadOnlyDictionary<int, int> chapterNumbers) =>
        ill.Kind switch
        {
            IllustrationKind.Cover => Texts.T("agents.renderCover"),
            IllustrationKind.Portrait => Texts.T("agents.renderPortraitOf", new { name = ill.CharacterCardId is int id && cards.TryGetValue(id, out var c) ? c.Name : Texts.T("agents.aCharacter") }),
            _ => Texts.T("agents.renderChapter", new { n = ill.ChapterId is int ch && chapterNumbers.TryGetValue(ch, out var n) ? n : 0 })
                 + (string.IsNullOrWhiteSpace(ill.Caption) ? "" : $" — {ill.Caption}"),
        };
}
