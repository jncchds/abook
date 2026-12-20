using System.Text;
using ABook.Agents;
using ABook.Core.Interfaces;
using ABook.Core.Models;
using static ABook.Api.Telegram.TelegramFormat;

namespace ABook.Api.Telegram.Cards;

/// <summary>
/// Drawing the cards as rich messages: each field with an inline <i>edit</i> link next to it, long fields in
/// collapsible sections shown in full, list items that are links themselves. The keyboard under the card keeps
/// navigation, the choices of the field being asked, and Save / Discard.
/// </summary>
public sealed partial class TelegramCardService
{
    /// <summary>Longest a single field is shown (a rich message holds 32,768 characters in all).</summary>
    private const int FieldMax = 6000;

    private static string Data(Ctx ctx, string op, object? arg = null) => $"k{ctx.Card.Id}:{op}{(arg is null ? "" : ":" + arg)}";

    private static TgButton B(Ctx ctx, string text, string op, object? arg = null, string? style = null) =>
        new(text, Data(ctx, op, arg), Style: style);

    /// <summary>An inline link inside the card's text that works like a button.</summary>
    private static string L(Ctx ctx, string label, string op, object? arg = null) => TelegramRich.Link(label, Data(ctx, op, arg));

    private static List<IReadOnlyList<TgButton>> Rows(IEnumerable<TgButton> buttons, int perRow)
    {
        var rows = new List<IReadOnlyList<TgButton>>();
        var row = new List<TgButton>();
        foreach (var b in buttons)
        {
            row.Add(b);
            if (row.Count == perRow) { rows.Add(row); row = []; }
        }
        if (row.Count > 0) rows.Add(row);
        return rows;
    }

    private async Task<(string Html, IReadOnlyList<IReadOnlyList<TgButton>> Keyboard)> RenderAsync(Ctx ctx)
    {
        var s = ctx.State;
        var (html, rows) = s.Kind switch
        {
            "newbook" => RenderNewBook(ctx),
            "created" => ($"<h3>{Texts.T("cards.r.newBook")}</h3>", new List<IReadOnlyList<TgButton>>()),
            "books" => await RenderBooksAsync(ctx),
            "book" => await RenderBookAsync(ctx),
            "bible" => await RenderBibleAsync(ctx),
            "chars" => await RenderListAsync(ctx, "chars"),
            "threads" => await RenderListAsync(ctx, "threads"),
            "chapters" => await RenderListAsync(ctx, "chapters"),
            "sections" => await RenderSectionsAsync(ctx),
            "section" => await RenderSectionAsync(ctx),
            "char" or "thread" or "chapter" => await RenderItemAsync(ctx),
            "clars" => await RenderClarificationsAsync(ctx),
            _ => ($"<p>{Texts.T("cards.r.gone")}</p>", new List<IReadOnlyList<TgButton>>()),
        };
        var sb = new StringBuilder(html);
        if (s.Awaiting is { } awaiting && AwaitingLabel(s, awaiting) is { } label)
            sb.Append("<p>").Append(Texts.T("cards.r.replyWith", new { what = H(label) })).Append("</p>");
        if (s.Note is { Length: > 0 } note) sb.Append("<footer>").Append(H(note)).Append("</footer>");
        return (sb.ToString(), rows);
    }

    private static string? AwaitingLabel(CardState s, string key) =>
        key == "note" ? Texts.T("cards.r.note")
        : key.StartsWith("answer.", StringComparison.Ordinal) ? Texts.T("cards.r.answer")
        : CardFields.For(s.Kind).FirstOrDefault(f => f.Key == key)?.Label.ToLower(Texts.Culture);

    // ── Field cards ───────────────────────────────────────────────────────────

    /// <summary>
    /// The fields, with the draft's values in place of the saved ones (marked ✏️) and an inline <i>edit</i> link each.
    /// Short ones on one line; long ones in a collapsible section (open when edited, asked or short). Returns the fields
    /// shown clipped (very long ones), which get a 📖 button to read in full.
    /// </summary>
    private static (string Html, List<string> Clipped) Fields(
        Ctx ctx, IReadOnlyList<CardField> fields, IReadOnlyDictionary<string, string> saved, bool canEdit = true)
    {
        var s = ctx.State;
        var sb = new StringBuilder();
        var clipped = new List<string>();
        foreach (var f in fields)
        {
            var edited = s.Draft.TryGetValue(f.Key, out var draft);
            var value = edited ? draft! : saved.GetValueOrDefault(f.Key, "");
            var mark = edited && s.Kind != "newbook" ? " ✏️" : "";
            var asking = s.Awaiting == f.Key ? " ⬅️" : "";
            var edit = canEdit ? " " + L(ctx, value.Length == 0 ? Texts.T("cards.r.add") : Texts.T("cards.r.edit"), "ed", f.Key) : "";
            if (f.IsLong && value.Length > 0)
            {
                var open = edited || asking.Length > 0 || value.Length < 300;
                var shown = Clip(value, FieldMax);
                if (shown.Length < value.Length) clipped.Add(f.Key);
                sb.Append(open ? "<details open>" : "<details>")
                  .Append("<summary><b>").Append(H(f.Label)).Append("</b>").Append(mark).Append(asking).Append("</summary>")
                  .Append("<p>").Append(Lines(shown)).Append("</p>");
                if (edit.Length > 0) sb.Append("<p>").Append(edit.Trim()).Append("</p>");
                sb.Append("</details>");
            }
            else
                sb.Append("<p><b>").Append(H(f.Label)).Append(":</b> ")
                  .Append(value.Length > 0 ? H(Clip(value, 300)) : "<i>—</i>").Append(mark).Append(asking).Append(edit).Append("</p>");
        }
        return (sb.ToString(), clipped);
    }

    /// <summary>Under a field card: the choices of the field being asked, 📖 for clipped fields, Save / Discard.</summary>
    private static List<IReadOnlyList<TgButton>> FieldButtons(Ctx ctx, IReadOnlyList<CardField> fields, List<string> clipped, bool canEdit = true)
    {
        var s = ctx.State;
        var rows = new List<IReadOnlyList<TgButton>>();
        if (canEdit && s.Awaiting is { } key && fields.FirstOrDefault(f => f.Key == key) is { Kind: FieldKind.Choice } choice)
        {
            rows.AddRange(Rows(choice.Choices!.Select(c => B(ctx, c, "set", $"{key}={c}")), 3));
            rows.Add([B(ctx, Texts.T("cards.r.neverMind"), "x")]);
        }
        if (clipped.Count > 0)
            rows.AddRange(Rows(clipped.Select(k => B(ctx, $"📖 {Short(fields.First(f => f.Key == k).Label)}", "full", k)), 3));
        if (s.Draft.Count > 0)
            rows.Add([B(ctx, Texts.T("cards.r.save"), s.Note == Texts.T("cards.svc.staleEdit") ? "save!" : "save", style: "success"), B(ctx, Texts.T("cards.r.discard"), "undo")]);
        return rows;
    }

    /// <summary>A version's date, as the card's reader writes dates.</summary>
    private static string Date(DateTime at) => at.ToString("dd MMM HH:mm", Texts.Culture);

    /// <summary>A label short enough for a button: the first word of a long label.</summary>
    private static string Short(string label)
    {
        if (label.Length <= 14) return label;
        var space = label.IndexOf(' ');
        return space > 0 ? label[..space] : label[..14];
    }

    /// <summary>One very long field in full, paged (12,000 characters a page).</summary>
    private static (string, List<IReadOnlyList<TgButton>>) RenderFull(Ctx ctx, string title, string label, string value, string back)
    {
        const int pageSize = 12000;
        var pages = Math.Max(1, (value.Length + pageSize - 1) / pageSize);
        var page = Math.Clamp(ctx.State.Page, 0, pages - 1);
        var part = value.Length == 0 ? "—" : value.Substring(page * pageSize, Math.Min(pageSize, value.Length - page * pageSize));
        var html = $"{title}<h4>{H(label)}{(pages > 1 ? Texts.T("cards.r.page", new { n = page + 1, total = pages }) : "")}</h4><blockquote>{Lines(part)}</blockquote>";
        var nav = new List<TgButton>();
        if (page > 0) nav.Add(B(ctx, "◀", "pg", page - 1));
        nav.Add(B(ctx, Texts.T("cards.r.back"), "view", back));
        if (page < pages - 1) nav.Add(B(ctx, "▶", "pg", page + 1));
        return (html, [nav]);
    }

    private static List<TgButton> Pager(Ctx ctx, int page, int pages)
    {
        var nav = new List<TgButton>();
        if (page > 0) nav.Add(B(ctx, "◀", "pg", page - 1));
        if (pages > 1) nav.Add(new TgButton($"{page + 1}/{pages}", Data(ctx, "pg", page)));
        if (page < pages - 1) nav.Add(B(ctx, "▶", "pg", page + 1));
        return nav;
    }

    // ── New book ──────────────────────────────────────────────────────────────

    private (string, List<IReadOnlyList<TgButton>>) RenderNewBook(Ctx ctx)
    {
        var s = ctx.State;
        var interactive = s.Draft.GetValueOrDefault("mode") == nameof(BookMode.Interactive);
        var fields = CardFields.NewBook.Where(f => !(f.Key == "chapters" && interactive)).ToList();
        var (text, _) = Fields(ctx, fields, new Dictionary<string, string>());
        var html = $"<h3>{Texts.T("cards.r.newBook")}</h3><p><i>{Texts.T("cards.r.fillIn")}</i></p>" + text;
        var rows = new List<IReadOnlyList<TgButton>>();
        if (s.Awaiting is { } key && fields.FirstOrDefault(f => f.Key == key) is { Kind: FieldKind.Choice } choice)
        {
            rows.AddRange(Rows(choice.Choices!.Select(c => B(ctx, c, "set", $"{key}={c}")), 3));
            if (key is "genre") rows.Add([B(ctx, Texts.T("cards.r.skip"), "set", "genre=")]);
        }
        if (s.Awaiting == "chapters")
            rows.Add(new[] { 5, 8, 12, 20 }.Select(n => B(ctx, n.ToString(), "set", $"chapters={n}")).ToList());
        var ready = s.Draft.ContainsKey("title") && s.Draft.ContainsKey("premise")
                    && (interactive || s.Draft.ContainsKey("mode") && s.Draft.ContainsKey("chapters"));
        var last = new List<TgButton>();
        if (ready) last.Add(B(ctx, Texts.T("cards.r.create"), "create", style: "success"));
        last.Add(B(ctx, Texts.T("cards.r.cancel"), "nav", "books"));
        rows.Add(last);
        return (html, rows);
    }

    // ── Books ─────────────────────────────────────────────────────────────────

    private async Task<(string, List<IReadOnlyList<TgButton>>)> RenderBooksAsync(Ctx ctx)
    {
        var books = (await repo.GetAllAsync(ctx.Owner.Id)).Where(b => b.UserId == ctx.Owner.Id).OrderByDescending(b => b.UpdatedAt).ToList();
        var pages = Math.Max(1, (books.Count + ListPage - 1) / ListPage);
        var page = Math.Clamp(ctx.State.Page, 0, pages - 1);
        var sb = new StringBuilder($"<h3>{Texts.T("cards.r.yourBooks")}</h3>");
        if (books.Count == 0) sb.Append($"<p><i>{Texts.T("cards.r.noBooks")}</i></p>");
        else
        {
            sb.Append($"<p><i>{Texts.T("cards.r.booksHint")}</i></p><ul>");
            foreach (var b in books.Skip(page * ListPage).Take(ListPage))
                sb.Append("<li>").Append(b.Mode == BookMode.Interactive ? "💬 " : "🤖 ").Append(L(ctx, Clip(b.Title, 60), "open", b.Id))
                  .Append(b.Genre.Length > 0 ? $" · <i>{H(b.Genre)}</i>" : "").Append("</li>");
            sb.Append("</ul>");
        }
        List<IReadOnlyList<TgButton>> rows = [Pager(ctx, page, pages), new[] { B(ctx, Texts.T("cards.r.newBookButton"), "nav", "newbook", "primary") }];
        return (sb.ToString(), rows.Where(r => r.Count > 0).ToList());
    }

    // ── Book ──────────────────────────────────────────────────────────────────

    private async Task<(string, List<IReadOnlyList<TgButton>>)> RenderBookAsync(Ctx ctx)
    {
        var book = ctx.Book!;
        var s = ctx.State;
        var saved = CardFields.Of(book);
        var title = $"<h3>📖 {H(book.Title)}</h3>";
        if (s.View == "full" && s.Focus is { } focus)
            return RenderFull(ctx, title, CardFields.Book.First(f => f.Key == focus).Label, s.Draft.GetValueOrDefault(focus, saved[focus]), "main");

        if (s.View == "presets")
        {
            var presets = (await repo.GetPresetsAsync(ctx.Owner.Id)).ToList();
            var list = new StringBuilder("<ul>");
            foreach (var p in presets)
                list.Append("<li>").Append(L(ctx, Clip(p.Name, 40), "preset", p.Id)).Append(" · <i>").Append(H(Clip(p.ModelName, 40))).Append("</i></li>");
            list.Append("</ul>");
            return ($"{title}<h4>{Texts.T("cards.r.llmSettings")}</h4><p><i>{Texts.T("cards.r.presetsHint")}</i></p>" +
                    (presets.Count == 0 ? $"<p><i>{Texts.T("cards.r.noPresets")}</i></p>" : list.ToString()),
                [[B(ctx, Texts.T("cards.r.back"), "view", "main")]]);
        }

        if (s.View == "chats" && ctx.IsOwner) return await RenderChatsAsync(ctx, title);

        var config = await repo.GetLlmConfigAsync(book.Id);
        var chapters = (await repo.GetChaptersAsync(book.Id)).ToList();
        // The book's own settings are Control's; the rest of the card is open to Participate.
        var (text, clipped) = Fields(ctx, CardFields.Book, saved, canEdit: ctx.CanControl);
        var html = title +
                   $"<p>{(book.Mode == BookMode.Interactive ? Texts.T("cards.r.interactive") : Texts.T("cards.r.autonomous"))} · " +
                   Texts.T("cards.r.chaptersDone", new { done = chapters.Count(c => c.Status == ChapterStatus.Done), total = chapters.Count }) +
                   (BookContentService.IsBibleLocked(book) ? Texts.T("cards.r.bibleLocked") : "") + "<br>" +
                   $"🧠 {H(config is null ? Texts.T("cards.r.noLlm") : $"{config.Provider} · {config.ModelName}")}" +
                   (ctx.IsOwner ? $" · {L(ctx, Texts.T("cards.r.change"), "view", "presets")}" : "") + "</p>" + text;
        var rows = FieldButtons(ctx, CardFields.Book, clipped, canEdit: ctx.CanControl);
        rows.Add([B(ctx, Texts.T("cards.r.storyBible"), "nav", "bible"), B(ctx, Texts.T("cards.r.characters"), "nav", "chars")]);
        rows.Add([B(ctx, Texts.T("cards.r.plotThreads"), "nav", "threads"), B(ctx, Texts.T("cards.r.sections"), "nav", "sections")]);
        rows.Add([B(ctx, Texts.T("cards.r.chapters"), "nav", "chapters"), B(ctx, Texts.T("cards.r.clarifications"), "nav", "clars")]);
        if (book.Mode == BookMode.Interactive && !(await repo.GetChatMessagesAsync(book.Id, null, 1)).Any(m => m.Role != BookChatRole.Event))
            rows.Add([B(ctx, Texts.T("cards.r.startChat"), "kick", style: "success")]);
        else if (book.Mode == BookMode.Interactive && !BookContentService.IsBibleLocked(book))
            rows.Add([B(ctx, Texts.T("cards.r.lockBible"), "lock")]);
        rows.Add([B(ctx, "⬇️ EPUB", "exp", "epub"), B(ctx, "FB2", "exp", "fb2"), B(ctx, "HTML", "exp", "html"), B(ctx, Texts.T("cards.r.metadata"), "exp", "metadata")]);
        var last = new List<TgButton>();
        if (ctx.IsOwner) last.Add(B(ctx, Texts.T("cards.r.chats"), "view", "chats"));
        if (ctx.IsOwner && ctx.InPrivateChat) last.Add(B(ctx, Texts.T("cards.r.allBooks"), "nav", "books"));
        if (last.Count > 0) rows.Add(last);
        return (html, rows);
    }

    /// <summary>
    /// The chats that follow the book (each with a disconnect link) and 🔗 buttons that make a one-time code to connect
    /// another — the same codes as Book Settings → Telegram. Opening a book in a card never follows it anywhere.
    /// </summary>
    private async Task<(string, List<IReadOnlyList<TgButton>>)> RenderChatsAsync(Ctx ctx, string title)
    {
        var followed = (await tg.GetBindingsForBookAsync(ctx.Book!.Id)).Where(b => b.IsActive).ToList();
        var sb = new StringBuilder(title).Append($"<h4>{Texts.T("cards.r.chatsTitle")}</h4>");
        if (followed.Count == 0) sb.Append($"<p><i>{Texts.T("cards.r.noneYet")}</i></p>");
        else
        {
            sb.Append("<ul>");
            foreach (var b in followed)
                sb.Append("<li>").Append(H(Clip(b.ChatTitle, 80))).Append(" · <i>").Append(b.Level).Append("</i> · ")
                  .Append(L(ctx, b.FileFormat.ToUpperInvariant(), "chatfmt", b.Id)).Append(" · ")
                  .Append(L(ctx, Texts.T("cards.r.disconnect"), "unbind", b.Id)).Append("</li>");
            sb.Append("</ul>");
        }
        sb.Append($"<p><i>{Texts.T("cards.r.connectHint")}</i></p>");
        var format = ctx.State.FileFormat ?? TelegramFileFormats.For(ctx.Owner);
        return (sb.ToString(),
        [
            [.. TelegramFileFormats.All.Select(f => B(ctx, (f == format ? "✅ " : "") + f.ToUpperInvariant(), "fmt", f))],
            [B(ctx, Texts.T("cards.r.codeRead"), "code", nameof(TelegramAccessLevel.Read)), B(ctx, Texts.T("cards.r.codeParticipate"), "code", nameof(TelegramAccessLevel.Participate)),
             B(ctx, Texts.T("cards.r.codeControl"), "code", nameof(TelegramAccessLevel.Control))],
            [B(ctx, Texts.T("cards.r.book"), "view", "main")],
        ]);
    }

    // ── Story Bible ───────────────────────────────────────────────────────────

    private async Task<(string, List<IReadOnlyList<TgButton>>)> RenderBibleAsync(Ctx ctx)
    {
        var s = ctx.State;
        var bookId = ctx.Book!.Id;
        var bible = await repo.GetStoryBibleAsync(bookId);
        var saved = bible is null ? new Dictionary<string, string>() : BookContentRender.Fields(bible);
        var locked = BookContentService.IsBibleLocked(ctx.Book);
        var title = $"<h3>{Texts.T("cards.r.storyBible")}</h3><p><i>{H(Clip(ctx.Book.Title, 80))}</i>{(locked ? Texts.T("cards.r.bibleLockedSince") : "")}</p>";

        if (s.View == "full" && s.Focus is { } focus)
            return RenderFull(ctx, title, CardFields.Bible.First(f => f.Key == focus).Label, s.Draft.GetValueOrDefault(focus, saved.GetValueOrDefault(focus, "")), "main");
        if (s.View == "versions")
        {
            var snaps = (await repo.GetStoryBibleSnapshotsAsync(bookId)).OrderByDescending(x => x.CreatedAt).ToList();
            return VersionList(ctx, title, snaps.Select(x => (x.Id, $"{Date(x.CreatedAt)} · {x.Reason}")).ToList());
        }
        if (s.View == "version" && s.VersionId is int vid && await repo.GetStoryBibleSnapshotAsync(bookId, vid) is { } snap)
        {
            var fields = new Dictionary<string, string>
            {
                ["settingDescription"] = snap.SettingDescription, ["timePeriod"] = snap.TimePeriod, ["themes"] = snap.Themes,
                ["toneAndStyle"] = snap.ToneAndStyle, ["worldRules"] = snap.WorldRules, ["notes"] = snap.Notes,
            };
            var (vtext, _) = Fields(ctx, CardFields.Bible, fields, canEdit: false);
            return VersionView(ctx, title, $"{Date(snap.CreatedAt)} · {snap.Reason}", vtext);
        }

        var (text, clipped) = Fields(ctx, CardFields.Bible, saved, canEdit: !locked);
        var rows = FieldButtons(ctx, CardFields.Bible, clipped, canEdit: !locked);
        rows.Add([B(ctx, Texts.T("cards.r.versionsButton"), "view", "versions"), B(ctx, Texts.T("cards.r.book"), "nav", "book")]);
        return (title + text, rows);
    }

    private static (string, List<IReadOnlyList<TgButton>>) VersionList(Ctx ctx, string title, List<(int Id, string Label)> versions)
    {
        var pages = Math.Max(1, (versions.Count + ListPage - 1) / ListPage);
        var page = Math.Clamp(ctx.State.Page, 0, pages - 1);
        var sb = new StringBuilder(title).Append("<h4>").Append(Texts.T("cards.r.versions", new { count = versions.Count })).Append("</h4>")
            .Append("<p><i>").Append(Texts.T("cards.r.versionsHint")).Append("</i></p><ul>");
        foreach (var v in versions.Skip(page * ListPage).Take(ListPage))
            sb.Append("<li>").Append(L(ctx, Clip(v.Label, 70), "ver", v.Id)).Append("</li>");
        sb.Append("</ul>");
        List<IReadOnlyList<TgButton>> rows = [Pager(ctx, page, pages), new[] { B(ctx, Texts.T("cards.r.back"), "view", "main") }];
        return (sb.ToString(), rows.Where(r => r.Count > 0).ToList());
    }

    private static (string, List<IReadOnlyList<TgButton>>) VersionView(Ctx ctx, string heading, string label, string body) =>
        ($"{heading}<h4>🕘 {H(label)}</h4>{body}",
            [ctx.CanControl
                ? [B(ctx, Texts.T("cards.r.restore"), "restore", style: "danger"), B(ctx, Texts.T("cards.r.backVersions"), "view", "versions")]
                : [B(ctx, Texts.T("cards.r.backVersions"), "view", "versions")]]);

    // ── Lists: characters, plot threads, chapters ─────────────────────────────

    private async Task<(string, List<IReadOnlyList<TgButton>>)> RenderListAsync(Ctx ctx, string kind)
    {
        var bookId = ctx.Book!.Id;
        var archived = ctx.State.View == "archived";
        List<(int Id, string Name, string Detail)> items;
        string title;
        string itemKind;
        switch (kind)
        {
            case "chars":
                items = (await repo.GetAllCharacterCardsAsync(bookId)).Where(c => c.IsArchived == archived)
                    .OrderBy(c => c.Role).ThenBy(c => c.Name).Select(c => (c.Id, c.Name, c.Role.ToString())).ToList();
                title = Texts.T("cards.r.characters");
                itemKind = "char";
                break;
            case "threads":
                items = (await repo.GetAllPlotThreadsAsync(bookId)).Where(t => t.IsArchived == archived)
                    .OrderBy(t => t.Type).ThenBy(t => t.Name).Select(t => (t.Id, t.Name, $"{t.Type} · {t.Status}")).ToList();
                title = Texts.T("cards.r.plotThreads");
                itemKind = "thread";
                break;
            default:
                // Already in book order; an archived chapter shows the number it last had.
                items = (await repo.GetChaptersAsync(bookId, includeArchived: true)).Where(c => c.IsArchived == archived)
                    .Select(c => (c.Id, archived ? Texts.T("cards.r.wasNumber", new { n = c.Number, title = c.Title }) : $"{c.Number}. {c.Title}", c.Status.ToString())).ToList();
                title = Texts.T("cards.r.chapters");
                itemKind = "chapter";
                break;
        }
        var pages = Math.Max(1, (items.Count + ListPage - 1) / ListPage);
        var page = Math.Clamp(ctx.State.Page, 0, pages - 1);
        var sb = new StringBuilder($"<h3>{title}{(archived ? Texts.T("cards.r.archivedTag") : "")}</h3><p><i>{H(Clip(ctx.Book.Title, 80))}</i></p>");
        if (items.Count == 0) sb.Append($"<p><i>{Texts.T("cards.r.none")}</i></p>");
        else
        {
            sb.Append("<ul>");
            foreach (var i in items.Skip(page * ListPage).Take(ListPage))
                sb.Append("<li>").Append(L(ctx, Clip(i.Name, 60), "nav", $"{itemKind}.{i.Id}")).Append(" · <i>").Append(H(i.Detail)).Append("</i></li>");
            sb.Append("</ul>");
        }
        var last = new List<TgButton>();
        if (!archived) last.Add(B(ctx, Texts.T("cards.r.add2"), "add", style: "primary"));
        last.Add(archived ? B(ctx, Texts.T("cards.r.active"), "view", "main") : B(ctx, Texts.T("cards.r.archived"), "view", "archived"));
        last.Add(B(ctx, Texts.T("cards.r.book"), "nav", "book"));
        var rows = new List<IReadOnlyList<TgButton>> { Pager(ctx, page, pages), last };
        return (sb.ToString(), rows.Where(r => r.Count > 0).ToList());
    }

    // ── One character / plot thread / chapter ─────────────────────────────────

    private async Task<(string, List<IReadOnlyList<TgButton>>)> RenderItemAsync(Ctx ctx)
    {
        var s = ctx.State;
        var bookId = ctx.Book!.Id;
        var fields = CardFields.For(s.Kind);
        var listKind = s.Kind == "char" ? "chars" : s.Kind == "thread" ? "threads" : "chapters";
        Dictionary<string, string> saved = new();
        string heading;
        bool archived = false;
        Chapter? chapter = null;

        switch (s.Kind)
        {
            case "char":
            {
                var card = s.ItemId is int id ? (await repo.GetAllCharacterCardsAsync(bookId)).FirstOrDefault(c => c.Id == id) : null;
                if (card is not null) { saved = BookContentRender.Fields(card); archived = card.IsArchived; }
                heading = card is null ? $"<h3>{Texts.T("cards.r.newCharacter")}</h3>" : $"<h3>👤 {H(card.Name)}</h3>";
                // How the character changes over the book (read-only here; the book chat and the web page edit them).
                if (card is not null)
                {
                    var lines = StoryChanges.Lines(await repo.GetStoryChangesAsync(bookId), await repo.GetChaptersAsync(bookId),
                            [card], [])
                        .Select(l => $"<p>{Texts.T("cards.r.changeLine", new { n = l.FromChapterNumber, text = H(Clip(l.Description, 300)) })}</p>");
                    var list = string.Join("", lines);
                    if (list.Length > 0) heading += $"<p>{Texts.T("cards.r.changesHeading")}</p>{list}";
                }
                break;
            }
            case "thread":
            {
                var thread = s.ItemId is int id ? (await repo.GetAllPlotThreadsAsync(bookId)).FirstOrDefault(t => t.Id == id) : null;
                if (thread is not null) { saved = BookContentRender.Fields(thread); archived = thread.IsArchived; }
                heading = thread is null ? $"<h3>{Texts.T("cards.r.newThread")}</h3>" : $"<h3>🧵 {H(thread.Name)}</h3>";
                break;
            }
            default:
            {
                chapter = s.ItemId is int id ? await repo.GetChapterAsync(bookId, id) : null;
                if (chapter is not null)
                {
                    saved = CardFields.Of(chapter, chapter.SectionId is int csid ? await repo.GetSectionAsync(bookId, csid) : null);
                    archived = chapter.IsArchived;
                }
                var target = chapter is null && s.SectionId is int sid ? await repo.GetSectionAsync(bookId, sid) : null;
                var near = chapter is null && s.InsertNearChapterId is int nid ? await repo.GetChapterAsync(bookId, nid) : null;
                heading = chapter is null
                    ? $"<h3>{Texts.T("cards.r.newChapter")}</h3><p><i>" +
                      (near is not null ? Texts.T(s.InsertBefore ? "cards.r.insertedBefore" : "cards.r.insertedAfter", new { n = near.Number, title = H(Clip(near.Title, 80)) })
                       : target is null ? Texts.T("cards.r.addedLast")
                       : Texts.T("cards.r.addedInSection", new { n = target.Number, title = H(Clip(target.Title, 80)) })) +
                      "</i></p>"
                    : $"<h3>{Texts.T("cards.r.chapterHeading", new { n = chapter.Number, title = H(chapter.Title) })}</h3><p>{chapter.Status}" +
                      (string.IsNullOrWhiteSpace(chapter.Content) ? Texts.T("cards.r.notWrittenYet") : " · " + Texts.T("cards.r.words", new { count = CountWords(chapter.Content) })) +
                      await SectionLineAsync(ctx, chapter) + "</p>";
                if (chapter is not null) heading += await StoryPointAsync(bookId, chapter);
                break;
            }
        }
        if (archived) heading += $"<p>{Texts.T("cards.r.archivedNote")}</p>";

        if (s.View == "full" && s.Focus is { } focus)
            return RenderFull(ctx, heading, fields.First(f => f.Key == focus).Label, s.Draft.GetValueOrDefault(focus, saved.GetValueOrDefault(focus, "")), "main");
        if (s.View is "versions" or "version" && s.ItemId is int itemId)
            return await RenderItemVersionsAsync(ctx, heading, itemId);

        var (text, clipped) = Fields(ctx, fields, saved, canEdit: !archived);
        var rows = FieldButtons(ctx, fields, clipped, canEdit: !archived);
        if (chapter is not null && !archived)
        {
            var actions = new List<TgButton>();
            if (!string.IsNullOrWhiteSpace(chapter.Content)) actions.Add(B(ctx, Texts.T("cards.r.file"), "file"));
            actions.Add(s.ConfirmWrite
                ? B(ctx, Texts.T("cards.r.writeAnyway"), "write!", style: "danger")
                : B(ctx, string.IsNullOrWhiteSpace(chapter.Content) ? Texts.T("cards.r.write") : Texts.T("cards.r.rewrite"), "write"));
            rows.Add(actions);
            // 🧹 Clear the text back to the outline (asks first) — anyone who can write it.
            if (!string.IsNullOrWhiteSpace(chapter.Content))
                rows.Add([s.ConfirmClear
                    ? B(ctx, Texts.T("cards.r.clearConfirm"), "clr!", style: "danger")
                    : B(ctx, Texts.T("cards.r.clear"), "clr")]);
            // The same runs as the web UI's chapter menu (ChapterRunService) — for written chapters, with Control.
            if (ctx.CanControl && !string.IsNullOrWhiteSpace(chapter.Content))
            {
                rows.Add([B(ctx, Texts.T("cards.r.editProse"), "edit"), B(ctx, Texts.T("cards.r.check"), "check")]);
                // Interactive books keep a summary of each written chapter: run it again when it failed or is out of date.
                if (ctx.Book.Mode == BookMode.Interactive) rows.Add([B(ctx, Texts.T("cards.r.summarize"), "sum")]);
            }
            rows.Add([B(ctx, Texts.T("cards.r.insertBefore"), "ins", "before"), B(ctx, Texts.T("cards.r.insertAfter"), "ins", "after")]);
            if (ctx.CanControl)
                rows.Add([B(ctx, Texts.T("cards.r.moveUp"), "mv", "up"), B(ctx, Texts.T("cards.r.moveDown"), "mv", "down")]);
        }
        var last = new List<TgButton>();
        if (s.ItemId is not null)
        {
            last.Add(B(ctx, Texts.T("cards.r.versionsButton"), "view", "versions"));
            if (ctx.CanControl) last.Add(archived ? B(ctx, Texts.T("cards.r.bringBack"), "unarch") : B(ctx, Texts.T("cards.r.archive"), "arch"));
        }
        last.Add(B(ctx, Texts.T("cards.r.list"), "nav", listKind));
        rows.Add(last);
        return (heading + text, rows);
    }

    /// <summary>
    /// Where the story is at this chapter (read-only): the characters' ages at its date, and — once it is written and
    /// summarized — how things stand after it, what the characters carry inside and how their relationships are.
    /// </summary>
    private async Task<string> StoryPointAsync(int bookId, Chapter chapter)
    {
        var ages = StoryDates.Ages(await repo.GetCharacterCardsAsync(bookId), chapter.StoryDate);
        string Part(string label, string text) =>
            text.Trim().Length == 0 ? "" : $"<details><summary><b>{Texts.T(label)}</b></summary><p>{Lines(Clip(text.Trim(), 1200))}</p></details>";
        return (ages.Count == 0 ? "" : $"<p>{Texts.T("cards.r.ages", new { items = H(string.Join(", ", ages.Take(12).Select(a => $"{a.Name} {a.Age}"))) })}</p>") +
               Part("cards.r.stateAfter", chapter.StateAfter) + Part("cards.r.innerAfter", chapter.InnerAfter) +
               Part("cards.r.relationshipsAfter", chapter.RelationshipsAfter);
    }

    /// <summary>"· in Section 3 (part 2 of 3)" with a link to the section card — empty for a chapter without one.</summary>
    private async Task<string> SectionLineAsync(Ctx ctx, Chapter chapter)
    {
        if (chapter.SectionId is not int sid || await repo.GetSectionAsync(ctx.Book!.Id, sid) is not { } section) return "";
        var siblings = (await repo.GetChaptersAsync(ctx.Book.Id)).Where(c => c.SectionId == sid).ToList();
        var part = siblings.Count > 1 && siblings.FindIndex(c => c.Id == chapter.Id) is var i and >= 0
            ? Texts.T("cards.r.partOf", new { i = i + 1, count = siblings.Count }) : "";
        return "<br>🧩 " + L(ctx, Texts.T("cards.r.section", new { n = section.Number }), "nav", $"section.{sid}") + part;
    }

    // ── Sections ──────────────────────────────────────────────────────────────

    private async Task<(string, List<IReadOnlyList<TgButton>>)> RenderSectionsAsync(Ctx ctx)
    {
        var bookId = ctx.Book!.Id;
        var archived = ctx.State.View == "archived";
        var chapters = (await repo.GetChaptersAsync(bookId, includeArchived: true)).ToList();
        var sections = (await repo.GetSectionsAsync(bookId, includeArchived: true)).Where(x => x.IsArchived == archived).ToList();
        var pages = Math.Max(1, (sections.Count + ListPage - 1) / ListPage);
        var page = Math.Clamp(ctx.State.Page, 0, pages - 1);
        var sb = new StringBuilder($"<h3>{Texts.T("cards.r.sectionsTitle")}{(archived ? Texts.T("cards.r.archivedTag") : "")}</h3><p><i>{H(Clip(ctx.Book.Title, 80))}</i></p>");
        if (!archived) sb.Append($"<p><i>{Texts.T("cards.r.sectionsHint")}</i></p>");
        if (sections.Count == 0) sb.Append($"<p><i>{Texts.T("cards.r.none")}</i></p>");
        else
        {
            sb.Append("<ul>");
            foreach (var x in sections.Skip(page * ListPage).Take(ListPage))
            {
                var own = chapters.Where(c => c.SectionId == x.Id && c.IsArchived == archived).ToList();
                var written = own.Count(c => !string.IsNullOrWhiteSpace(c.Content));
                var label = archived ? Texts.T("cards.r.wasNumber", new { n = x.Number, title = x.Title }) : $"{x.Number}. {x.Title}";
                sb.Append("<li>").Append(L(ctx, Clip(label, 60), "nav", $"section.{x.Id}")).Append(" · <i>")
                  .Append(Texts.T("cards.r.chapterCount", new { count = own.Count }))
                  .Append(written > 0 ? Texts.T("cards.r.written", new { count = written }) : "").Append("</i></li>");
            }
            sb.Append("</ul>");
        }
        var last = new List<TgButton>();
        if (!archived) last.Add(B(ctx, Texts.T("cards.r.add2"), "add", style: "primary"));
        last.Add(archived ? B(ctx, Texts.T("cards.r.active"), "view", "main") : B(ctx, Texts.T("cards.r.archived"), "view", "archived"));
        last.Add(B(ctx, Texts.T("cards.r.book"), "nav", "book"));
        var rows = new List<IReadOnlyList<TgButton>> { Pager(ctx, page, pages), last };
        return (sb.ToString(), rows.Where(r => r.Count > 0).ToList());
    }

    /// <summary>
    /// One section: its plan (editable — for a section with one chapter that is the chapter's plan), its chapters as
    /// links, and for Control: move, break down, archive or bring back.
    /// </summary>
    private async Task<(string, List<IReadOnlyList<TgButton>>)> RenderSectionAsync(Ctx ctx)
    {
        var s = ctx.State;
        var bookId = ctx.Book!.Id;
        var section = s.ItemId is int id ? await repo.GetSectionAsync(bookId, id) : null;
        if (section is null) return ($"<p>{Texts.T("cards.r.sectionGone")}</p>", [[B(ctx, Texts.T("cards.r.backSections"), "nav", "sections")]]);
        var archived = section.IsArchived;
        var chapters = (await repo.GetChaptersAsync(bookId, includeArchived: true)).Where(c => c.SectionId == section.Id).ToList();
        var active = chapters.Where(c => !c.IsArchived).ToList();
        var saved = BookContentRender.PlanFields(section);
        var heading = $"<h3>{Texts.T("cards.r.sectionHeading", new { n = section.Number, title = H(section.Title) })}</h3>" +
                      (archived ? $"<p>{Texts.T("cards.r.archivedNote")}</p>" : "") +
                      (active.Count == 1 ? $"<p><i>{Texts.T("cards.r.oneChapter")}</i></p>"
                       : active.Count > 1 ? $"<p><i>{Texts.T("cards.r.severalChapters")}</i></p>" : "");
        if (s.View == "full" && s.Focus is { } focus)
            return RenderFull(ctx, heading, CardFields.Section.First(f => f.Key == focus).Label, s.Draft.GetValueOrDefault(focus, saved.GetValueOrDefault(focus, "")), "main");

        var list = new StringBuilder($"<h4>{Texts.T("cards.r.chaptersList")}</h4><ul>");
        foreach (var c in chapters.Where(c => c.IsArchived == archived))
            list.Append("<li>").Append(L(ctx, Clip($"{c.Number}. {c.Title}", 60), "nav", $"chapter.{c.Id}")).Append(" · <i>")
                .Append(string.IsNullOrWhiteSpace(c.Content) ? Texts.T("cards.r.notWritten") : Texts.T("cards.r.words", new { count = CountWords(c.Content) })).Append("</i></li>");
        list.Append("</ul>");

        var (text, clipped) = Fields(ctx, CardFields.Section, saved, canEdit: !archived);
        var rows = FieldButtons(ctx, CardFields.Section, clipped, canEdit: !archived);
        if (!archived)
        {
            rows.Add([B(ctx, Texts.T("cards.r.chapterInSection"), "addin")]);
            // ✍️ Write section (ChapterRunService: the book chat or Write Book's cycle) — only for a section of several
            // chapters, a one-chapter section is written from its chapter's card — and a check of each written chapter.
            var runs = new List<TgButton>();
            var interactive = ctx.Book!.Mode == BookMode.Interactive;
            if (active.Count > 1 && (interactive ? active.Any(c => string.IsNullOrWhiteSpace(c.Content)) : active.Any(c => c.Status != ChapterStatus.Done)))
                runs.Add(s.ConfirmWrite ? B(ctx, Texts.T("cards.r.writeSectionAnyway"), "wsec!", style: "danger") : B(ctx, Texts.T("cards.r.writeSection"), "wsec"));
            if (ctx.CanControl && active.Count > 1 && active.Any(c => ABook.Api.Services.ChapterRunService.IsCheckable(ctx.Book, c)))
                runs.Add(B(ctx, Texts.T("cards.r.checkSection"), "csec"));
            if (runs.Count > 0) rows.Add(runs);
            if (ctx.CanControl)
            {
                var controls = new List<TgButton> { B(ctx, Texts.T("cards.r.moveUp"), "mv", "up"), B(ctx, Texts.T("cards.r.moveDown"), "mv", "down") };
                rows.Add(controls);
                if (active.Count > 0 && active.All(c => string.IsNullOrWhiteSpace(c.Content)))
                    rows.Add([B(ctx, Texts.T("cards.r.breakDown"), "brk"), B(ctx, Texts.T("cards.r.into2"), "brk", 2), B(ctx, "3", "brk", 3)]);
            }
        }
        var last = new List<TgButton>();
        if (ctx.CanControl) last.Add(archived ? B(ctx, Texts.T("cards.r.bringBack"), "unarch") : B(ctx, Texts.T("cards.r.archive"), "arch"));
        last.Add(B(ctx, Texts.T("cards.r.backSections"), "nav", "sections"));
        rows.Add(last);
        return (heading + text + list, rows);
    }

    private async Task<(string, List<IReadOnlyList<TgButton>>)> RenderItemVersionsAsync(Ctx ctx, string heading, int itemId)
    {
        var s = ctx.State;
        var bookId = ctx.Book!.Id;
        switch (s.Kind)
        {
            case "char":
            {
                var versions = (await repo.GetCharacterVersionsAsync(bookId, itemId)).OrderByDescending(v => v.VersionNumber).ToList();
                if (s.View == "version" && versions.FirstOrDefault(v => v.Id == s.VersionId) is { } v)
                {
                    var (vt, _) = Fields(ctx, CardFields.Character, new Dictionary<string, string>
                    {
                        ["name"] = v.Name, ["role"] = v.Role.ToString(), ["birthDate"] = v.BirthDate, ["physicalDescription"] = v.PhysicalDescription,
                        ["personality"] = v.Personality, ["backstory"] = v.Backstory, ["goalMotivation"] = v.GoalMotivation,
                        ["arc"] = v.Arc, ["firstAppearanceChapterNumber"] = v.FirstAppearanceChapterNumber?.ToString() ?? "", ["notes"] = v.Notes,
                    }, canEdit: false);
                    return VersionView(ctx, heading, $"v{v.VersionNumber} · {Date(v.CreatedAt)} · {v.CreatedBy}", vt);
                }
                return VersionList(ctx, heading, versions.Select(x => (x.Id, $"v{x.VersionNumber} · {Date(x.CreatedAt)} · {x.CreatedBy}")).ToList());
            }
            case "thread":
            {
                var versions = (await repo.GetPlotThreadVersionsAsync(bookId, itemId)).OrderByDescending(v => v.VersionNumber).ToList();
                if (s.View == "version" && versions.FirstOrDefault(v => v.Id == s.VersionId) is { } v)
                {
                    var (vt, _) = Fields(ctx, CardFields.Thread, new Dictionary<string, string>
                    {
                        ["name"] = v.Name, ["description"] = v.Description, ["type"] = v.Type.ToString(), ["status"] = v.Status.ToString(),
                        ["introducedChapterNumber"] = v.IntroducedChapterNumber?.ToString() ?? "",
                        ["resolvedChapterNumber"] = v.ResolvedChapterNumber?.ToString() ?? "",
                    }, canEdit: false);
                    return VersionView(ctx, heading, $"v{v.VersionNumber} · {Date(v.CreatedAt)} · {v.CreatedBy}", vt);
                }
                return VersionList(ctx, heading, versions.Select(x => (x.Id, $"v{x.VersionNumber} · {Date(x.CreatedAt)} · {x.CreatedBy}")).ToList());
            }
            default:
            {
                var versions = (await repo.GetChapterVersionsAsync(itemId)).OrderByDescending(v => v.VersionNumber).ToList();
                if (s.View == "version" && versions.FirstOrDefault(v => v.Id == s.VersionId) is { } v)
                {
                    var body = $"<p><b>{Texts.T("cards.r.titleLabel")}</b> {H(v.Title)}<br><b>{Texts.T("cards.r.statusLabel")}</b> {v.Status} · {Texts.T("cards.r.words", new { count = CountWords(v.Content) })}</p>" +
                               (v.Content.Length > 0 ? $"<details><summary><b>{Texts.T("cards.r.beginning")}</b></summary><p>{Lines(Clip(v.Content, 1500))}</p></details>" : "") +
                               (v.Outline.Length > 0 ? $"<details><summary><b>{Texts.T("cards.r.outline")}</b></summary><p>{Lines(Clip(v.Outline, 3000))}</p></details>" : "") +
                               (v.MustInclude.Length > 0 ? $"<details><summary><b>{Texts.T("cards.field.mustInclude")}</b></summary><p>{Lines(Clip(v.MustInclude, 3000))}</p></details>" : "");
                    return VersionView(ctx, heading, $"v{v.VersionNumber} · {Date(v.CreatedAt)} · {v.CreatedBy}{(v.IsActive ? Texts.T("cards.r.current") : "")}", body);
                }
                return VersionList(ctx, heading, versions.Select(x => (x.Id,
                    $"v{x.VersionNumber}{(x.IsActive ? " ●" : "")} · {Date(x.CreatedAt)} · {x.CreatedBy} · {Texts.T("cards.r.wordsShort", new { count = CountWords(x.Content) })}")).ToList());
            }
        }
    }

    // ── Clarifications ────────────────────────────────────────────────────────

    private async Task<(string, List<IReadOnlyList<TgButton>>)> RenderClarificationsAsync(Ctx ctx)
    {
        var all = (await repo.GetClarificationsAsync(ctx.Book!.Id)).OrderBy(c => c.IsOpen ? 0 : 1).ThenByDescending(c => c.Id).ToList();
        var pages = Math.Max(1, (all.Count + 5) / 6);
        var page = Math.Clamp(ctx.State.Page, 0, pages - 1);
        var sb = new StringBuilder($"<h3>{Texts.T("cards.r.clarsTitle")}</h3><p><i>{Texts.T("cards.r.clarsHint", new { title = H(Clip(ctx.Book.Title, 80)) })}</i></p>");
        if (all.Count == 0) sb.Append($"<p><i>{Texts.T("cards.r.noneYet")}</i></p>");
        var i = page * 6;
        foreach (var c in all.Skip(page * 6).Take(6))
        {
            i++;
            sb.Append(c.IsOpen ? "<details open>" : "<details>").Append("<summary><b>").Append(i).Append(". ").Append(H(Clip(c.Question, 200))).Append("</b>")
              .Append(c.IsOpen ? Texts.T("cards.r.open") : "").Append("</summary>");
            if (!c.IsOpen) sb.Append("<p>").Append(Lines(Clip(c.Answer, 2000))).Append("</p>");
            sb.Append("<p>").Append(L(ctx, c.IsOpen ? Texts.T("cards.r.answerLink") : Texts.T("cards.r.changeAnswer"), "ans", c.Id)).Append(" · ").Append(L(ctx, Texts.T("cards.r.archiveLink"), "skip", c.Id)).Append("</p></details>");
        }
        List<IReadOnlyList<TgButton>> rows =
        [
            Pager(ctx, page, pages),
            new[] { B(ctx, Texts.T("cards.r.addNote"), "note", style: "primary"), B(ctx, Texts.T("cards.r.book"), "nav", "book") },
        ];
        return (sb.ToString(), rows.Where(r => r.Count > 0).ToList());
    }
}
