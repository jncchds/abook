using System.Text;
using ABook.Agents;
using ABook.Api.Services;
using ABook.Core.Interfaces;
using ABook.Core.Models;
using static ABook.Api.Telegram.TelegramFormat;

namespace ABook.Api.Telegram.Cards;

/// <summary>
/// Book management as cards: one message per card, edited in place as its state changes. Buttons choose; replying to
/// the card fills the field it asks for. Changes collect in a draft until 💾 Save (single answers save at once).
/// The owner, through their linked account, uses them anywhere (/books and /newbook in the private chat, /book in any
/// chat that follows the book); others only through /book in a chat that follows the book, with the access that chat
/// gives them (<see cref="CardAccess"/>, checked again on every press): Participate edits the content (Story Bible,
/// characters, plot threads, chapter outlines, clarifications) and downloads; Control also the book's settings,
/// archiving, restoring versions and runs. Only the owner changes the LLM preset and connects chats (one-time codes).
/// Only the one who opened a card can use it.
/// <para>
/// Button data: <c>k{cardId}:{op}:{arg}</c>. Cards: newbook (wizard), books (list), book (settings, sections,
/// downloads), bible, chars/char, threads/thread, chapters/chapter (outline, file, write, check, versions), clars.
/// </para>
/// </summary>
public sealed partial class TelegramCardService(
    ITelegramRepository tg,
    IBookRepository repo,
    IUserRepository users,
    BookContentService content,
    TelegramApi api,
    TelegramAccountService accounts,
    TelegramBindingService bindings,
    TelegramBotState bot,
    TelegramDispatcher dispatcher,
    AgentRunStateService runState,
    BookChatService chat,
    ChapterRunService runs,
    ClarificationService clarifications,
    BookExportService exporter,
    IChapterIndexQueue indexQueue,
    ILogger<TelegramCardService> logger)
{
    private const int ListPage = 8;

    /// <summary>What <c>user</c> may do with the book through the chat <c>binding</c>: Control, Participate, or null (no card).</summary>
    public delegate Task<TelegramAccessLevel?> CardAccess(TelegramBinding binding, TgUser user);

    /// <summary>Everything a card is drawn from, loaded per update.</summary>
    private sealed class Ctx
    {
        public required TelegramCard Card { get; init; }
        public required CardState State { get; init; }
        /// <summary>The book's owner (the account whose presets and books the card uses).</summary>
        public required AppUser Owner { get; init; }
        public required TgUser From { get; init; }
        public Book? Book { get; set; }
        /// <summary>The card is used by the owner themself (not by someone the chat lets control the book).</summary>
        public bool IsOwner => Card.OpenedByTelegramUserId == Owner.TelegramUserId;
        public bool InPrivateChat => Card.ChatId > 0;
        /// <summary>What the user may do here: Control for the owner, else what the chat gives them.</summary>
        public TelegramAccessLevel Level { get; init; } = TelegramAccessLevel.Control;
        public bool CanControl => Level >= TelegramAccessLevel.Control;
    }

    private static string NeedsControl => Texts.T("cards.svc.needsControl");

    // ── Opening ───────────────────────────────────────────────────────────────

    /// <summary>Posts a new card in the private chat (and topic) and remembers it.</summary>
    public async Task OpenAsync(long chatId, int? threadId, TgUser from, AppUser owner, CardState state, int? bookId, int? replyTo = null)
    {
        // Saved first, so its buttons can carry its id; a placeholder message id (negative, so it never matches a
        // reply) until Telegram returns the real one.
        var card = await tg.AddCardAsync(new TelegramCard
        {
            ChatId = chatId, ThreadId = threadId, BookId = bookId, OpenedByTelegramUserId = from.Id,
            MessageId = -Random.Shared.Next(1, int.MaxValue), StateJson = state.Serialize(),
        });
        var ctx = new Ctx { Card = card, State = state, Owner = owner, From = from };
        if (bookId is int id) ctx.Book = await repo.GetByIdAsync(id);
        var (html, keyboard) = await RenderAsync(ctx);
        var sent = await TelegramRich.SendAsync(api, chatId, threadId, html, keyboard, replyTo);
        card.MessageId = sent.MessageId;
        card.StateJson = state.Serialize();
        await tg.UpdateCardAsync(card);
    }

    /// <summary>
    /// The card a reply or button belongs to, with the sender checked: only the one who opened it, and they must still
    /// own the book — or, for a card opened through a chat that follows the book, still have (at least Participate)
    /// access there.
    /// </summary>
    private async Task<Ctx?> LoadAsync(TelegramCard? card, TgUser from, CardAccess access)
    {
        if (card is null || card.OpenedByTelegramUserId != from.Id) return null;
        var state = CardState.Parse(card.StateJson);
        if (state.BindingId is int bindingId)
        {
            var binding = await tg.GetBindingAsync(bindingId);
            if (binding is not { IsActive: true } || binding.BookId != card.BookId) return null;
            if (await access(binding, from) is not { } level || level < TelegramAccessLevel.Participate) return null;
            var book = await repo.GetByIdAsync(binding.BookId);
            var bookOwner = book?.UserId is int ownerId ? await users.GetByIdAsync(ownerId) : null;
            if (book is null || bookOwner is null) return null;
            return new Ctx { Card = card, State = state, Owner = bookOwner, From = from, Book = book, Level = level };
        }
        var owner = await accounts.LinkedUserAsync(from.Id);
        if (owner is null) return null;
        var ctx = new Ctx { Card = card, State = state, Owner = owner, From = from };
        if (card.BookId is int id)
        {
            ctx.Book = await repo.GetByIdAsync(id);
            if (ctx.Book is null || ctx.Book.UserId != owner.Id) return null;
        }
        return ctx;
    }

    private async Task SaveAndRedrawAsync(Ctx ctx)
    {
        ctx.Card.StateJson = ctx.State.Serialize();
        await tg.UpdateCardAsync(ctx.Card);
        var (html, keyboard) = await RenderAsync(ctx);
        await TelegramRich.EditAsync(api, ctx.Card.ChatId, ctx.Card.MessageId, html, keyboard);
    }

    // ── Replies ───────────────────────────────────────────────────────────────

    /// <summary>A reply to one of the bot's messages: true when it was a card (handled), false otherwise.</summary>
    public async Task<bool> OnReplyAsync(TgMessage message, string text, CardAccess access)
    {
        if (message.ReplyToMessage is not { } replied || message.From is null) return false;
        var card = await tg.FindCardAsync(message.Chat.Id, replied.MessageId);
        if (card is null) return false;
        var ctx = await LoadAsync(card, message.From, access);
        if (ctx is null) return true;   // someone else's card: ignore

        var s = ctx.State;
        if (s.Awaiting is null)
        {
            s.Note = Texts.T("cards.svc.pressEditFirst");
            await SaveAndRedrawAsync(ctx);
            return true;
        }
        await ApplyReplyAsync(ctx, s.Awaiting, text);
        await ReactAsync(message, "👍");
        await SaveAndRedrawAsync(ctx);
        return true;
    }

    private async Task ApplyReplyAsync(Ctx ctx, string key, string text)
    {
        var s = ctx.State;
        s.Note = null;
        switch (s.Kind)
        {
            case "clars" when key == "note":
                if (await RefuseWhileBusyAsync(ctx)) return;
                await repo.AddClarificationAsync(new Clarification
                {
                    BookId = ctx.Book!.Id, Source = ClarificationSource.Author, Question = Texts.T("tg.noteQuestion"),
                    Answer = Clip(text, 4000), Origin = OriginOf(ctx),
                });
                s.Awaiting = null;
                s.Note = Texts.T("cards.svc.noteAdded");
                return;
            case "clars" when key.StartsWith("answer.", StringComparison.Ordinal):
                if (await RefuseWhileBusyAsync(ctx)) return;
                var clarification = await repo.GetClarificationAsync(ctx.Book!.Id, int.Parse(key[7..]));
                if (clarification is null) { s.Note = Texts.T("cards.svc.clarificationGone"); s.Awaiting = null; return; }
                if (string.IsNullOrWhiteSpace(text)) { s.Note = Texts.T("cards.svc.answerEmpty"); return; }
                await clarifications.UpdateAsync(clarification, null, text, null, OriginOf(ctx));
                s.Awaiting = null;
                s.Note = Texts.T("cards.svc.answerSaved");
                return;
        }

        var field = CardFields.For(s.Kind).FirstOrDefault(f => f.Key == key);
        if (field is null) { s.Awaiting = null; return; }
        var (value, error) = CardFields.Validate(field, text);
        if (error is not null) { s.Note = "⚠️ " + error; return; }
        if (s.BaseHash is null) s.BaseHash = await CurrentHashAsync(ctx);
        s.Draft[key] = value!;
        s.Awaiting = s.Kind == "newbook" ? NextMissing(s) : null;
    }

    /// <summary>The new-book wizard asks the next field nobody filled yet.</summary>
    private static string? NextMissing(CardState s)
    {
        foreach (var f in CardFields.NewBook)
        {
            if (f.Key == "chapters" && s.Draft.GetValueOrDefault("mode") == nameof(BookMode.Interactive)) continue;
            if (!s.Draft.ContainsKey(f.Key)) return f.Key;
        }
        return null;
    }

    // ── Buttons ───────────────────────────────────────────────────────────────

    public static bool IsCardCallback(string? data) => data is { Length: > 1 } && data[0] == 'k' && char.IsDigit(data[1]);

    /// <summary>A card button. Returns the short answer for the button.</summary>
    public async Task<(string? Answer, bool Alert)> OnButtonAsync(TgCallbackQuery callback, CardAccess access)
    {
        var parts = callback.Data!.Split(':', 3);
        if (parts.Length < 2 || !int.TryParse(parts[0][1..], out var cardId)) return (Texts.T("cards.svc.buttonInvalid"), false);
        var ctx = await LoadAsync(await tg.GetCardAsync(cardId), callback.From, access);
        if (ctx is null) return (Texts.T("cards.svc.notYours"), true);
        var op = parts[1];
        var arg = parts.Length > 2 ? parts[2] : "";
        string? answer;
        try { answer = await ActAsync(ctx, op, arg); }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Telegram: card {CardId} action {Op} failed.", cardId, op);
            ctx.State.Note = Texts.T("cards.svc.didntWork", new { detail = ex.Message });
            answer = null;
        }
        await SaveAndRedrawAsync(ctx);
        return (answer, false);
    }

    private async Task<string?> ActAsync(Ctx ctx, string op, string arg)
    {
        var s = ctx.State;
        s.Note = null;
        s.ConfirmWrite = false;   // a "Write anyway" lasts until the next press
        s.ConfirmClear = false;
        if (NeedsControlFor(s.Kind, op) && !ctx.CanControl) return NeedsControl;
        switch (op)
        {
            case "write" or "wsec" when await SkippedChaptersAsync(ctx) is { } skipped:
                s.ConfirmWrite = true;
                s.Note = Texts.T("cards.svc.skippedAsk", new { chapters = skipped });
                return null;
            case "write!":
                return await StartRunAsync(ctx, "write");
            case "clr":   // 🧹 clear the chapter's text: asks first
                s.ConfirmClear = true;
                s.Note = Texts.T("cards.svc.clearAsk");
                return null;
            case "clr!":
                if (s.ItemId is int clearId)
                {
                    var cleared = await runs.ClearChapterAsync(ctx.Book!.Id, clearId, AgentCreatedBy.Telegram);
                    s.Note = cleared.Result == BookChatResult.Done ? "🧹 " + cleared.Message : RunNote(cleared, "");
                }
                return null;
            case "wsec!":
                return await StartSectionRunAsync(ctx, write: true);
            case "ed":   // ✏️ a field: the next reply fills it (choices also offer buttons)
                s.Awaiting = arg;
                s.View = "main";
                return Texts.T("cards.svc.replyValue");
            case "set":  // a choice button: "field=value"
            {
                var eq = arg.IndexOf('=');
                if (eq < 0) return null;
                await ApplyReplyAsync(ctx, arg[..eq], arg[(eq + 1)..]);
                return null;
            }
            case "x":    // stop waiting for a reply
                s.Awaiting = null;
                return null;
            case "undo":
                s.Draft.Clear();
                s.BaseHash = null;
                s.Awaiting = null;
                s.Note = Texts.T("cards.svc.discarded");
                return null;
            case "save":
            case "save!":
                return await SaveAsync(ctx, force: op == "save!");
            case "nav":
            {
                if (s.Draft.Count > 0) { s.Note = Texts.T("cards.svc.saveFirst"); return Texts.T("cards.svc.unsaved"); }
                if (arg is "books" or "newbook" && !ctx.IsOwner) return Texts.T("cards.svc.ownerOnly");
                var dot = arg.IndexOf('.');
                s.GoTo(dot < 0 ? arg : arg[..dot], dot < 0 ? null : int.Parse(arg[(dot + 1)..]));
                return null;
            }
            case "view":
                if (arg == "presets" && !ctx.IsOwner) return Texts.T("cards.svc.ownerLlm");
                if (arg == "chats" && !ctx.IsOwner) return Texts.T("cards.svc.ownerChats");
                s.View = arg;
                s.Page = 0;
                s.Awaiting = null;
                return null;
            case "pg":
                s.Page = Math.Max(0, int.Parse(arg));
                return null;
            case "full":
                s.View = "full";
                s.Focus = arg;
                s.Page = 0;
                return null;
            case "ver":
                s.View = "version";
                s.VersionId = int.Parse(arg);
                return null;
            case "restore":
                return await RestoreVersionAsync(ctx);
            case "add":
                if (s.Draft.Count > 0) { s.Note = Texts.T("cards.svc.saveFirst"); return null; }
                s.GoTo(s.Kind == "chars" ? "char" : s.Kind == "threads" ? "thread" : "chapter");
                s.Awaiting = s.Kind == "chapter" ? "title" : "name";
                s.BaseHash = "new";
                return Texts.T("cards.svc.replyName");
            case "ins":   // ➕ a chapter right before ("before") or after ("after") the chapter shown
            {
                if (s.Kind != "chapter" || s.ItemId is not int nearId) return null;
                if (s.Draft.Count > 0) { s.Note = Texts.T("cards.svc.saveFirst"); return null; }
                s.GoTo("chapter");
                s.InsertNearChapterId = nearId;
                s.InsertBefore = arg == "before";
                s.Awaiting = "title";
                s.BaseHash = "new";
                return Texts.T("cards.svc.replyTitle");
            }
            case "addin":   // ➕ a chapter at the end of the section shown
            {
                if (s.Kind != "section" || s.ItemId is not int sectionId) return null;
                if (s.Draft.Count > 0) { s.Note = Texts.T("cards.svc.saveFirst"); return null; }
                s.GoTo("chapter");
                s.SectionId = sectionId;
                s.Awaiting = "title";
                s.BaseHash = "new";
                return Texts.T("cards.svc.replyTitle");
            }
            case "arch":
            case "unarch":
                return await ArchiveAsync(ctx, archive: op == "arch");
            case "mv":   // ⬆️ / ⬇️ a chapter or a section one place
                return s.Kind == "section" ? await MoveSectionAsync(ctx, up: arg == "up") : await MoveChapterAsync(ctx, up: arg == "up");
            case "brk":  // ⋔ break the section down into chapters (a run); arg = how many, empty = the planner decides
                return await StartBreakdownAsync(ctx, int.TryParse(arg, out var count) ? count : null);
            case "create":
                return await CreateBookAsync(ctx);
            case "open":
                return await OpenBookAsync(ctx, int.Parse(arg));
            case "write":
                return await StartRunAsync(ctx, "write");
            case "check":
            case "edit":   // 🖋 Edit prose
            case "sum":    // 📝 summarize again (Interactive books)
                return await StartRunAsync(ctx, op);
            case "wsec":   // ✍️ the section as Write Book writes it (Interactive books: through the book chat)
            case "csec":   // 🔍 each written chapter of the section
                return await StartSectionRunAsync(ctx, write: op == "wsec");
            case "lock":   // 🔒 Interactive books: premise and Story Bible become canon, writing starts
            {
                var outcome = await chat.LockBibleAsync(ctx.Book!.Id);
                s.Note = outcome.Result is BookChatResult.Done or BookChatResult.Started
                    ? Texts.T("cards.svc.locked")
                    : "⚠️ " + outcome.Message;
                return null;
            }
            case "file":
                return await SendChapterFileAsync(ctx);
            case "exp":   // ⬇️ the book (epub/fb2/html) or its metadata, as a file under the card
                return await SendBookFileAsync(ctx, arg);
            case "kick":
            {
                var outcome = await chat.KickoffAsync(ctx.Book!.Id);
                s.Note = outcome.Result == BookChatResult.Started ? Texts.T("cards.svc.chatStarting") : "⚠️ " + outcome.Message;
                return null;
            }
            case "preset":
                if (!ctx.IsOwner) return Texts.T("cards.svc.ownerLlm");
                return await ApplyPresetAsync(ctx, int.Parse(arg));
            case "ans":
                s.Awaiting = $"answer.{arg}";
                return Texts.T("cards.svc.replyAnswer");
            case "note":
                s.Awaiting = "note";
                return Texts.T("cards.svc.replyNote");
            case "skip":
            {
                var c = await repo.GetClarificationAsync(ctx.Book!.Id, int.Parse(arg));
                if (c is not null) await clarifications.UpdateAsync(c, null, null, archived: true, OriginOf(ctx));
                s.Note = Texts.T("cards.svc.archived");
                return null;
            }
            case "code":   // 🔗 a one-time code that connects a chat at this level
                return await SendConnectCodeAsync(ctx, arg);
            case "fmt":    // the file format of the chat the next code connects
                s.FileFormat = TelegramFileFormats.Find(arg);
                return null;
            case "chatfmt":   // the next file format for a connected chat
                return await NextFormatAsync(ctx, int.Parse(arg));
            case "unbind":
                return await DisconnectAsync(ctx, int.Parse(arg));
        }
        return null;
    }

    /// <summary>
    /// What only Control may do from a card: the book's own settings, archiving and bringing back, restoring a version,
    /// moving, breaking down and checking. Everything else a card does (content fields, adding and inserting items,
    /// writing and rewriting chapters and sections, locking the Story Bible, clarifications, downloads) is Participate —
    /// like writing in the book chat and applying what it suggests.
    /// </summary>
    public static bool NeedsControlFor(string kind, string op) =>
        op is "restore" or "arch" or "unarch" or "check" or "edit" or "sum" or "mv" or "brk" or "csec"
        || (kind == "book" && op is "ed" or "set" or "save" or "save!" or "undo");

    // ── Saving ────────────────────────────────────────────────────────────────

    private async Task<string?> SaveAsync(Ctx ctx, bool force)
    {
        var s = ctx.State;
        if (s.Draft.Count == 0) return Texts.T("cards.svc.nothingToSave");
        if (s.Kind != "newbook" && await RefuseWhileBusyAsync(ctx)) return null;
        if (!force && s.BaseHash is { } baseHash && baseHash != "new" && baseHash != await CurrentHashAsync(ctx))
        {
            s.Note = Texts.T("cards.svc.staleEdit");
            return null;
        }
        try
        {
            var note = s.Kind switch
            {
                "book" => await SaveBookAsync(ctx),
                "bible" => (await content.UpdateStoryBibleAsync(ctx.Book!.Id, s.Draft, source: EditSources.TelegramEdit)).Note,
                "char" => await SaveCharacterAsync(ctx),
                "thread" => await SaveThreadAsync(ctx),
                "chapter" => await SaveChapterAsync(ctx),
                "section" when s.ItemId is int sectionId =>
                    (await content.UpdateSectionPlanAsync(ctx.Book!.Id, sectionId, s.Draft, AgentCreatedBy.Telegram)).Note
                    + ManyChaptersNote(BookContentRender.Number(s.Draft.GetValueOrDefault(CardFields.PlannedChapters.Key))),
                _ => null,
            };
            s.Draft.Clear();
            s.BaseHash = null;
            s.Awaiting = null;
            s.Note = "✅ " + (note ?? Texts.T("cards.svc.saved"));
            return Texts.T("cards.svc.saved");
        }
        catch (StoryBibleLockedException)
        {
            s.Note = Texts.T("cards.svc.bibleLocked");
        }
        catch (InvalidOperationException ex)
        {
            s.Note = "⚠️ " + ex.Message;
        }
        return null;
    }

    private async Task<string> SaveBookAsync(Ctx ctx)
    {
        var book = (await repo.GetByIdAsync(ctx.Book!.Id))!;
        var d = ctx.State.Draft;
        var mode = d.TryGetValue("mode", out var m) && Enum.TryParse<BookMode>(m, out var parsed) ? parsed : book.Mode;
        var target = d.TryGetValue("chapters", out var c) ? (int.TryParse(c, out var n) ? n : 0) : book.TargetChapterCount;
        if (mode == BookMode.Autonomous && target < 1)
            throw new InvalidOperationException(Texts.T("cards.svc.autonomousNeedsCount"));
        if (d.ContainsKey("premise") && d["premise"].Trim() != book.Premise.Trim() && BookContentService.IsBibleLocked(book))
            throw new StoryBibleLockedException();

        var before = BookContentService.SnapshotOf(book, EditSources.TelegramEdit);
        if (d.TryGetValue("title", out var title)) book.Title = title;
        if (d.TryGetValue("premise", out var premise)) book.Premise = premise;
        if (d.TryGetValue("genre", out var genre)) book.Genre = genre;
        if (d.TryGetValue("language", out var language)) book.Language = ABook.Core.Localization.SupportedLanguages.NormalizeBookLanguage(language);
        if (d.TryGetValue("illustrations", out var ill)) book.IllustrationsEnabled = ill == "on";
        if (d.TryGetValue("planReview", out var review)) book.PlanReviewEnabled = review == "on";
        book.Mode = mode;
        book.TargetChapterCount = Math.Max(0, target);
        await repo.UpdateAsync(book);
        await content.RecordBookEditAsync(before, book, EditSources.TelegramEdit);
        ctx.Book = book;
        return Texts.T("cards.svc.settingsSaved");
    }

    private async Task<string> SaveCharacterAsync(Ctx ctx)
    {
        var d = new Dictionary<string, string>(ctx.State.Draft);
        string name;
        if (ctx.State.ItemId is int id)
        {
            var card = (await repo.GetAllCharacterCardsAsync(ctx.Book!.Id)).FirstOrDefault(c => c.Id == id)
                ?? throw new InvalidOperationException(Texts.T("cards.svc.characterGone"));
            name = card.Name;
            if (d.Remove("name", out var newName) && newName != card.Name)
            {
                if ((await repo.GetCharacterCardsAsync(ctx.Book.Id)).Any(c => c.Id != id && c.Name.Equals(newName, StringComparison.OrdinalIgnoreCase)))
                    throw new InvalidOperationException(Texts.T("cards.svc.characterExists", new { name = newName }));
                card.Name = name = newName;
                await repo.UpdateCharacterCardAsync(card);
            }
        }
        else if (!d.Remove("name", out name!)) throw new InvalidOperationException(Texts.T("cards.svc.characterNeedsName"));
        var change = await content.UpsertCharacterAsync(ctx.Book!.Id, name, d, AgentCreatedBy.Telegram);
        ctx.State.ItemId ??= (await content.FindCharacterAsync(ctx.Book.Id, name))?.Id;
        return change.Note;
    }

    private async Task<string> SaveThreadAsync(Ctx ctx)
    {
        var d = new Dictionary<string, string>(ctx.State.Draft);
        string name;
        if (ctx.State.ItemId is int id)
        {
            var thread = (await repo.GetAllPlotThreadsAsync(ctx.Book!.Id)).FirstOrDefault(t => t.Id == id)
                ?? throw new InvalidOperationException(Texts.T("cards.svc.threadGone"));
            name = thread.Name;
            if (d.Remove("name", out var newName) && newName != thread.Name)
            {
                if ((await repo.GetPlotThreadsAsync(ctx.Book.Id)).Any(t => t.Id != id && t.Name.Equals(newName, StringComparison.OrdinalIgnoreCase)))
                    throw new InvalidOperationException(Texts.T("cards.svc.threadExists", new { name = newName }));
                thread.Name = name = newName;
                await repo.UpdatePlotThreadAsync(thread);
            }
        }
        else if (!d.Remove("name", out name!)) throw new InvalidOperationException(Texts.T("cards.svc.threadNeedsName"));
        var change = await content.UpsertPlotThreadAsync(ctx.Book!.Id, name, d, AgentCreatedBy.Telegram);
        ctx.State.ItemId ??= (await content.FindThreadAsync(ctx.Book.Id, name))?.Id;
        return change.Note;
    }

    /// <summary>
    /// Saves a chapter card: the chapter's plan, then — when its "chapters" field was edited — how many chapters its
    /// section is planned for.
    /// </summary>
    private async Task<string> SaveChapterAsync(Ctx ctx)
    {
        var bookId = ctx.Book!.Id;
        var plan = ctx.State.Draft.Where(kv => kv.Key != CardFields.PlannedChapters.Key).ToDictionary();
        var planned = BookContentRender.Number(ctx.State.Draft.GetValueOrDefault(CardFields.PlannedChapters.Key));
        string note;
        if (ctx.State.ItemId is int id)
            note = plan.Count > 0 || planned is null
                ? (await content.UpdateChapterOutlineAsync(bookId, id, plan, AgentCreatedBy.Telegram)).Note
                : "";
        else
        {
            // A new chapter goes next to the chapter it was inserted from, at the end of the section it was added from,
            // or at the end of the book as a section of its own.
            var change = ctx.State.InsertNearChapterId is int nearId
                ? await InsertNearAsync(bookId, nearId, ctx.State.InsertBefore, plan)
                : await content.AddChapterAsync(bookId, plan, ctx.State.SectionId);
            ctx.State.ItemId = change.ChapterId;
            ctx.State.SectionId = null;
            ctx.State.InsertNearChapterId = null;
            ctx.State.InsertBefore = false;
            note = change.Note;
        }
        if (planned is int n && ctx.State.ItemId is int chapterId
            && (await repo.GetChapterAsync(bookId, chapterId))?.SectionId is int sectionId)
        {
            var sectionNote = (await content.UpdateSectionPlanAsync(bookId, sectionId,
                new Dictionary<string, string> { [CardFields.PlannedChapters.Key] = n.ToString() }, AgentCreatedBy.Telegram)).Note;
            note = note.Length == 0 ? sectionNote : $"{note} {sectionNote}";
        }
        return note + ManyChaptersNote(planned);
    }

    /// <summary>A reminder when a section is planned for more chapters than recommended; empty otherwise.</summary>
    private static string ManyChaptersNote(int? planned) =>
        planned > Section.RecommendedMaxChapters ? Texts.T("cards.svc.manyChapters", new { max = Section.RecommendedMaxChapters }) : "";

    /// <summary>
    /// ➕ Before / after a chapter: in its section when that section has several chapters (the section grows), otherwise
    /// as a section of its own right before or after it.
    /// </summary>
    private async Task<ContentChange> InsertNearAsync(int bookId, int nearId, bool before, IReadOnlyDictionary<string, string> fields)
    {
        var chapters = (await repo.GetChaptersAsync(bookId)).Where(c => !c.IsArchived).OrderBy(c => c.Number).ToList();
        var i = chapters.FindIndex(c => c.Id == nearId);
        if (i < 0) throw new InvalidOperationException(Texts.T("cards.svc.chapterGone"));
        var near = chapters[i];
        var previous = i > 0 ? chapters[i - 1] : null;
        var shared = near.SectionId is int sid && chapters.Count(c => c.SectionId == sid) > 1;
        if (shared)
            return await content.InsertChapterAsync(bookId,
                before ? (previous?.SectionId == near.SectionId ? previous!.Id : null) : near.Id, fields, sectionId: near.SectionId);
        return await content.InsertChapterAsync(bookId, before ? previous?.Id : near.Id, fields);
    }

    /// <summary>Editing is refused while an agent works on the book (except while it waits for an answer).</summary>
    private Task<bool> RefuseWhileBusyAsync(Ctx ctx)
    {
        if (ctx.Book is null || runState.GetStatus(ctx.Book.Id) is not { IsActive: true, State: not RunStates.WaitingForInput })
            return Task.FromResult(false);
        ctx.State.Note = Texts.T("cards.svc.agentWorking");
        return Task.FromResult(true);
    }

    // ── Archive, versions, presets ────────────────────────────────────────────

    /// <summary>
    /// Moves the card's chapter one place among the active chapters (a chapter alone in its section moves with it;
    /// otherwise it joins the neighbouring chapter's section).
    /// </summary>
    private async Task<string?> MoveChapterAsync(Ctx ctx, bool up)
    {
        var s = ctx.State;
        if (s.Kind != "chapter" || s.ItemId is not int id || await RefuseWhileBusyAsync(ctx)) return null;
        var bookId = ctx.Book!.Id;
        var chapters = (await repo.GetChaptersAsync(bookId)).ToList();
        var i = chapters.FindIndex(c => c.Id == id);
        if (i < 0 || (up && i == 0) || (!up && i == chapters.Count - 1)) return null;
        int? after = up ? (i >= 2 ? chapters[i - 2].Id : null) : chapters[i + 1].Id;
        try { s.Note = "✅ " + (await content.MoveChapterAsync(bookId, id, after)).Note; }
        catch (InvalidOperationException ex) { s.Note = "⚠️ " + ex.Message; }
        return null;
    }

    /// <summary>Moves the card's section, with its chapters, one place among the active sections.</summary>
    private async Task<string?> MoveSectionAsync(Ctx ctx, bool up)
    {
        var s = ctx.State;
        if (s.ItemId is not int id || await RefuseWhileBusyAsync(ctx)) return null;
        var bookId = ctx.Book!.Id;
        var sections = (await repo.GetSectionsAsync(bookId)).ToList();
        var i = sections.FindIndex(x => x.Id == id);
        if (i < 0 || (up && i == 0) || (!up && i == sections.Count - 1)) return null;
        int? after = up ? (i >= 2 ? sections[i - 2].Id : null) : sections[i + 1].Id;
        try { s.Note = "✅ " + (await content.MoveSectionAsync(bookId, id, after)).Note; }
        catch (InvalidOperationException ex) { s.Note = "⚠️ " + ex.Message; }
        return null;
    }

    /// <summary>⋔ Divides the card's section into chapters (none of them written yet) — see <see cref="ChapterRunService"/>.</summary>
    private async Task<string?> StartBreakdownAsync(Ctx ctx, int? count)
    {
        if (ctx.State.Kind != "section" || ctx.State.ItemId is not int sectionId) return null;
        ctx.State.Note = RunNote(await runs.BreakDownSectionAsync(ctx.Book!.Id, sectionId, count),
            ctx.Book.Mode == BookMode.Interactive
                ? Texts.T("cards.svc.breakingChat")
                : Texts.T("cards.svc.breaking"));
        return null;
    }

    private async Task<string?> ArchiveAsync(Ctx ctx, bool archive)
    {
        var s = ctx.State;
        if (s.ItemId is not int id || await RefuseWhileBusyAsync(ctx)) return null;
        var bookId = ctx.Book!.Id;
        try
        {
            switch (s.Kind)
            {
                case "char":
                {
                    var card = (await repo.GetAllCharacterCardsAsync(bookId)).First(c => c.Id == id);
                    s.Note = "✅ " + (archive ? (await content.ArchiveCharacterAsync(bookId, card.Name)).Note
                                              : (await content.UpsertCharacterAsync(bookId, card.Name, new Dictionary<string, string>(), AgentCreatedBy.Telegram)).Note);
                    break;
                }
                case "thread":
                {
                    var thread = (await repo.GetAllPlotThreadsAsync(bookId)).First(t => t.Id == id);
                    s.Note = "✅ " + (archive ? (await content.ArchivePlotThreadAsync(bookId, thread.Name)).Note
                                              : (await content.UpsertPlotThreadAsync(bookId, thread.Name, new Dictionary<string, string>(), AgentCreatedBy.Telegram)).Note);
                    break;
                }
                case "chapter":
                    s.Note = "✅ " + (archive ? (await content.ArchiveLastChapterAsync(bookId, id)).Note
                                              : (await content.RestoreLastChapterAsync(bookId, id)).Note);
                    break;
                case "section":
                    s.Note = "✅ " + (archive ? (await content.ArchiveSectionAsync(bookId, id)).Note
                                              : (await content.RestoreSectionAsync(bookId, id)).Note);
                    break;
            }
        }
        catch (InvalidOperationException ex) { s.Note = "⚠️ " + ex.Message; }
        return null;
    }

    private async Task<string?> RestoreVersionAsync(Ctx ctx)
    {
        var s = ctx.State;
        if (s.VersionId is not int versionId || await RefuseWhileBusyAsync(ctx)) return null;
        var bookId = ctx.Book!.Id;
        try
        {
            switch (s.Kind)
            {
                case "bible":
                    if (BookContentService.IsBibleLocked(ctx.Book)) throw new StoryBibleLockedException();
                    await repo.RestoreStoryBibleSnapshotAsync(bookId, versionId);
                    break;
                case "char":
                    await repo.RestoreCharacterVersionAsync(bookId, s.ItemId!.Value, versionId);
                    break;
                case "thread":
                    await repo.RestorePlotThreadVersionAsync(bookId, s.ItemId!.Value, versionId);
                    break;
                case "chapter":
                {
                    var version = await repo.ActivateChapterVersionAsync(bookId, s.ItemId!.Value, versionId);
                    if (!version.HasEmbeddings && !string.IsNullOrEmpty(version.Content))
                        indexQueue.QueueIndex(bookId, s.ItemId.Value, version.Id);
                    dispatcher.Sink.Post(new TgChapterEvent(bookId, s.ItemId.Value));
                    break;
                }
            }
            s.View = "main";
            s.VersionId = null;
            s.Note = Texts.T("cards.svc.restored");
        }
        catch (StoryBibleLockedException) { s.Note = Texts.T("cards.svc.bibleLockedShort"); }
        catch (InvalidOperationException ex) { s.Note = "⚠️ " + ex.Message; }
        return null;
    }

    private async Task<string?> ApplyPresetAsync(Ctx ctx, int presetId)
    {
        var preset = await repo.GetPresetAsync(presetId);
        if (preset is null || (preset.UserId is not null && preset.UserId != ctx.Owner.Id)) return Texts.T("cards.svc.presetGone");
        var config = new LlmConfiguration { BookId = ctx.Book!.Id };
        config.CopyFrom(preset);
        await repo.UpsertLlmConfigAsync(config);
        ctx.State.View = "main";
        ctx.State.Note = Texts.T("cards.svc.presetCopied", new { name = preset.Name });
        return null;
    }

    // ── New book, opening books ───────────────────────────────────────────────

    private async Task<string?> CreateBookAsync(Ctx ctx)
    {
        var s = ctx.State;
        var d = s.Draft;
        var mode = d.TryGetValue("mode", out var m) && Enum.TryParse<BookMode>(m, out var parsed) ? parsed : BookMode.Autonomous;
        var chapters = d.TryGetValue("chapters", out var c) && int.TryParse(c, out var n) ? n : 0;
        if (string.IsNullOrWhiteSpace(d.GetValueOrDefault("title")) || string.IsNullOrWhiteSpace(d.GetValueOrDefault("premise")))
        { s.Note = Texts.T("cards.svc.needsTitlePremise"); return null; }
        if (mode == BookMode.Autonomous && chapters < 1)
        { s.Note = Texts.T("cards.svc.needsChapters"); s.Awaiting = "chapters"; return null; }
        if (await repo.GetDefaultPresetAsync(ctx.Owner.Id) is null)
        { s.Note = Texts.T("cards.svc.noPreset"); return null; }

        var book = await repo.AddAsync(new Book
        {
            Title = d["title"].Trim(), Premise = d["premise"].Trim(), Genre = d.GetValueOrDefault("genre", ""),
            Language = ABook.Core.Localization.SupportedLanguages.NormalizeBookLanguage(d.GetValueOrDefault("language", ABook.Core.Localization.SupportedLanguages.Find(ctx.Owner.Language)?.EnglishName ?? "English")), Mode = mode,
            TargetChapterCount = mode == BookMode.Autonomous ? chapters : 0, UserId = ctx.Owner.Id,
        });
        await repo.AddMessageAsync(new AgentMessage
        {
            BookId = book.Id, AgentRole = AgentRole.Planner, MessageType = MessageType.SystemNote,
            Content = Texts.T("cards.svc.bookCreatedNote"), IsResolved = true, Origin = OriginOf(ctx),
        });

        // The card becomes the new book's card; following it in a chat is a separate, explicit step (🔗 Connect a chat).
        ShowBook(ctx, book);
        s.Note = Texts.T("cards.svc.created", new { title = book.Title });
        return Texts.T("cards.svc.createdAnswer");
    }

    /// <summary>A book of the list, opened in this same card — nothing is followed or subscribed.</summary>
    private async Task<string?> OpenBookAsync(Ctx ctx, int bookId)
    {
        if (!ctx.IsOwner) return Texts.T("cards.svc.ownerOnly");
        var book = await repo.GetByIdAsync(bookId);
        if (book is null || book.UserId != ctx.Owner.Id) return Texts.T("cards.svc.notYourBook");
        ShowBook(ctx, book);
        return null;
    }

    private static void ShowBook(Ctx ctx, Book book)
    {
        ctx.Card.BookId = book.Id;
        ctx.Book = book;
        ctx.State.GoTo("book");
    }

    // ── Runs and files ────────────────────────────────────────────────────────

    /// <summary>
    /// The unwritten chapters before the card's chapter (or before the first chapter of the card's section) — "Chapters
    /// 2 and 3 are" — or null when nothing would be skipped.
    /// </summary>
    private async Task<string?> SkippedChaptersAsync(Ctx ctx)
    {
        if (ctx.State.ItemId is not int itemId) return null;
        var chapters = (await repo.GetChaptersAsync(ctx.Book!.Id)).Where(c => !c.IsArchived).ToList();
        var first = ctx.State.Kind == "section"
            ? chapters.Where(c => c.SectionId == itemId).OrderBy(c => c.Number).FirstOrDefault()
            : chapters.FirstOrDefault(c => c.Id == itemId);
        if (first is null) return null;
        var skipped = BookContentService.UnwrittenBefore(chapters, first.Number);
        return skipped.Count == 0 ? null : BookContentService.ChapterList(skipped);
    }

    private async Task<string?> StartRunAsync(Ctx ctx, string what)
    {
        if (ctx.State.ItemId is not int chapterId) return null;
        var bookId = ctx.Book!.Id;
        ctx.State.Note = what switch
        {
            "write" => WriteNote(await runs.WriteChapterAsync(bookId, chapterId), "chapter"),
            "edit" => RunNote(await runs.EditChapterAsync(bookId, chapterId), ctx.Book.Mode == BookMode.Interactive
                ? Texts.T("cards.svc.editingChat")
                : Texts.T("cards.svc.editing")),
            "sum" => RunNote(await runs.SummarizeChapterAsync(bookId, chapterId), Texts.T("cards.svc.summarizing")),
            _ => RunNote(await runs.CheckChapterAsync(bookId, chapterId), CheckNote(ctx.Book, "chapter")),
        };
        return null;
    }

    /// <summary>The section card's ✍️ Write section (see <see cref="ChapterRunService"/>), or a check of each written chapter.</summary>
    private async Task<string?> StartSectionRunAsync(Ctx ctx, bool write)
    {
        if (ctx.State.Kind != "section" || ctx.State.ItemId is not int sectionId) return null;
        var bookId = ctx.Book!.Id;
        ctx.State.Note = write
            ? WriteNote(await runs.WriteSectionAsync(bookId, sectionId), "section")
            : RunNote(await runs.CheckSectionAsync(bookId, sectionId), CheckNote(ctx.Book, "section"));
        return null;
    }

    /// <param name="what">"chapter" or "section".</param>
    private static string CheckNote(Book book, string what) =>
        Texts.T($"cards.svc.check.{what}.{(book.Mode == BookMode.Interactive ? "chat" : "messages")}");

    /// <param name="what">"chapter" or "section".</param>
    private static string WriteNote(BookChatOutcome outcome, string what) =>
        RunNote(outcome, Texts.T($"cards.svc.writing.{what}"));

    private static string RunNote(BookChatOutcome outcome, string started) => outcome.Result == BookChatResult.Started
        ? started
        : (outcome.Result is BookChatResult.Busy or BookChatResult.AtCapacity ? "⏳ " : "⚠️ ") + outcome.Message;

    private async Task<string?> SendChapterFileAsync(Ctx ctx)
    {
        if (ctx.State.ItemId is not int chapterId) return null;
        var chapter = await repo.GetChapterAsync(ctx.Book!.Id, chapterId);
        if (chapter is null || string.IsNullOrWhiteSpace(chapter.Content)) { ctx.State.Note = Texts.T("cards.svc.noText"); return null; }
        var binding = (await tg.GetActiveBindingsInChatAsync(ctx.Card.ChatId)).FirstOrDefault(b => b.BookId == ctx.Book.Id);
        var (bytes, contentType, fileName) = await exporter.ExportChapterAsync(ctx.Book.Id, chapterId, binding?.FileFormat ?? TelegramFileFormats.For(ctx.Owner));
        await api.SendDocumentAsync(ctx.Card.ChatId, ctx.Card.ThreadId, fileName, bytes, contentType,
            Texts.T("cards.svc.fileCaption", new { n = chapter.Number, title = H(Clip(chapter.Title, 150)) }) + "\n" +
            Texts.T("cards.r.words", new { count = CountWords(chapter.Content) }), ctx.Card.MessageId);
        return Texts.T("cards.svc.sent");
    }

    /// <summary>
    /// Connecting a chat from the card: the same one-time code as Book Settings → Telegram (15 minutes, used once, only
    /// its hash stored), sent as its own message under the card with the ways to use it. The chat it is used in follows
    /// the book at <paramref name="levelName"/>. Owner only.
    /// </summary>
    private async Task<string?> SendConnectCodeAsync(Ctx ctx, string levelName)
    {
        if (!ctx.IsOwner) return Texts.T("cards.svc.ownerChats");
        if (!Enum.TryParse<TelegramAccessLevel>(levelName, out var level) || !Enum.IsDefined(level)) return null;
        var format = ctx.State.FileFormat ?? TelegramFileFormats.For(ctx.Owner);
        var code = await bindings.CreateCodeAsync(ctx.Book!.Id, level, ctx.Owner.Id, format);
        var sb = new StringBuilder("<h4>").Append(Texts.T("cards.svc.connectTitle", new { title = H(Clip(ctx.Book.Title, 80)), level })).Append("</h4>")
            .Append("<p>").Append(Texts.T("cards.svc.connectOnce", new { level = H(LevelText(level)) })).Append(' ')
            .Append(Texts.T("cards.svc.connectFormat", new { format = format.ToUpperInvariant() })).Append("</p><ul>");
        if (bot.PrivateLink(code.Code) is { } privateLink)
            sb.Append("<li><a href=\"").Append(H(privateLink)).Append("\">").Append(Texts.T("cards.svc.connectPrivate")).Append("</a>").Append(Texts.T("cards.svc.connectPrivateHint")).Append("</li>");
        if (bot.GroupLink(code.Code) is { } groupLink)
            sb.Append("<li><a href=\"").Append(H(groupLink)).Append("\">").Append(Texts.T("cards.svc.connectGroup")).Append("</a>").Append(Texts.T("cards.svc.connectGroupHint")).Append("</li>");
        sb.Append("<li>").Append(Texts.T("cards.svc.connectBind", new { code = H(code.Code) })).Append("</li></ul>");
        await TelegramRich.SendAsync(api, ctx.Card.ChatId, ctx.Card.ThreadId, sb.ToString(), replyTo: ctx.Card.MessageId);
        ctx.State.Note = Texts.T("cards.svc.codeBelow");
        return Texts.T("cards.svc.codeSent");
    }

    /// <summary>Switches a connected chat to the next file format (owner only).</summary>
    private async Task<string?> NextFormatAsync(Ctx ctx, int bindingId)
    {
        if (!ctx.IsOwner) return Texts.T("cards.svc.ownerChats");
        var binding = await tg.GetBindingAsync(bindingId);
        if (binding is not { IsActive: true } || binding.BookId != ctx.Book!.Id) return Texts.T("cards.svc.chatGone");
        binding.FileFormat = TelegramFileFormats.Next(binding.FileFormat);
        await tg.UpdateBindingAsync(binding);
        dispatcher.Reload(binding.Id);
        return null;
    }

    /// <summary>Disconnects one of the chats that follow the book (owner only), like /unbind there.</summary>
    private async Task<string?> DisconnectAsync(Ctx ctx, int bindingId)
    {
        if (!ctx.IsOwner) return Texts.T("cards.svc.ownerDisconnect");
        var binding = await tg.GetBindingAsync(bindingId);
        if (binding is not { IsActive: true } || binding.BookId != ctx.Book!.Id) return Texts.T("cards.svc.chatGone");
        await bindings.RevokeAsync(binding, Texts.T("tgbind.cardDisconnected", new { who = ctx.From.Display }), tellChat: true, OriginOf(ctx));
        ctx.State.Note = Texts.T("cards.svc.disconnected", new { chat = binding.ChatTitle });
        return null;
    }

    /// <summary>The whole book (epub, fb2, html) or its metadata document, sent as a file under the card.</summary>
    private async Task<string?> SendBookFileAsync(Ctx ctx, string format)
    {
        if (format is not ("epub" or "fb2" or "html" or "metadata")) return null;
        var book = ctx.Book!;
        if (format != "metadata" && !(await repo.GetChaptersAsync(book.Id)).Any(c => !string.IsNullOrWhiteSpace(c.Content)))
        {
            ctx.State.Note = Texts.T("cards.svc.noChapterText");
            return null;
        }
        var (bytes, contentType, fileName) = await exporter.ExportAsync(book.Id, format);
        var caption = format == "metadata"
            ? Texts.T("cards.svc.metadataCaption", new { title = H(Clip(book.Title, 150)) })
            : Texts.T("cards.svc.bookCaption", new { title = H(Clip(book.Title, 150)) });
        await api.SendDocumentAsync(ctx.Card.ChatId, ctx.Card.ThreadId, fileName, bytes, contentType, caption, ctx.Card.MessageId);
        return Texts.T("cards.svc.sent");
    }

    // ── Helpers ───────────────────────────────────────────────────────────────

    private static string OriginOf(Ctx ctx) => $"Telegram · {ctx.From.Display} · {(ctx.InPrivateChat ? "private chat" : "group card")}";

    private async Task ReactAsync(TgMessage message, string emoji)
    {
        try { await api.SetReactionAsync(message.Chat.Id, message.MessageId, emoji); }
        catch (TelegramApiException) { }
    }

    /// <summary>The item's fields as they are now — compared with the draft's start to spot changes made meanwhile.</summary>
    private async Task<string?> CurrentHashAsync(Ctx ctx) => (await CurrentFieldsAsync(ctx)) is { } f ? Hash(BookContentRender.Json(f)) : null;

    private async Task<Dictionary<string, string>?> CurrentFieldsAsync(Ctx ctx)
    {
        var s = ctx.State;
        var bookId = ctx.Book?.Id ?? 0;
        switch (s.Kind)
        {
            case "book":
                return ctx.Book is null ? null : CardFields.Of((await repo.GetByIdAsync(bookId))!);
            case "bible":
                return await repo.GetStoryBibleAsync(bookId) is { } bible ? BookContentRender.Fields(bible) : new Dictionary<string, string>();
            case "char" when s.ItemId is int id:
                return (await repo.GetAllCharacterCardsAsync(bookId)).FirstOrDefault(c => c.Id == id) is { } card ? BookContentRender.Fields(card) : null;
            case "thread" when s.ItemId is int id:
                return (await repo.GetAllPlotThreadsAsync(bookId)).FirstOrDefault(t => t.Id == id) is { } thread ? BookContentRender.Fields(thread) : null;
            case "chapter" when s.ItemId is int id:
                return await repo.GetChapterAsync(bookId, id) is { } chapter
                    ? CardFields.Of(chapter, chapter.SectionId is int sid ? await repo.GetSectionAsync(bookId, sid) : null)
                    : null;
            case "section" when s.ItemId is int id:
                return await repo.GetSectionAsync(bookId, id) is { } section ? BookContentRender.PlanFields(section) : null;
            default:
                return null;
        }
    }
}
