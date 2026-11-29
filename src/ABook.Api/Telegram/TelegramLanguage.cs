using ABook.Core.Interfaces;

namespace ABook.Api.Telegram;

/// <summary>
/// The language the bot writes in. A chat or topic that follows a book: the book's author language (its owner's UI
/// language, else the book's language when supported, else English) — the same as every other author-facing text.
/// The private chat of a linked account: that user's UI language. Otherwise the language Telegram reports for the
/// sender, else English.
/// </summary>
public static class TelegramLanguage
{
    public static Task<SupportedLanguage> OfBookAsync(IServiceProvider sp, int bookId) =>
        OfBookAsync(sp.GetRequiredService<IBookRepository>(), sp.GetRequiredService<IUserRepository>(), bookId);

    public static async Task<SupportedLanguage> OfBookAsync(IBookRepository books, IUserRepository users, int bookId)
    {
        var book = await books.GetByIdAsync(bookId);
        var owner = book?.UserId is int ownerId ? await users.GetByIdAsync(ownerId) : null;
        return SupportedLanguages.AuthorLanguage(book?.Language, owner?.Language);
    }

    public static async Task<SupportedLanguage> OfUpdateAsync(IServiceProvider sp, TgUpdate update)
    {
        var (chat, topic, from) = update switch
        {
            { Message: { } m } => (m.Chat, m.TopicId, m.From),
            { ChannelPost: { } p } => (p.Chat, p.TopicId, p.From),
            { CallbackQuery: { } c } => (c.Message?.Chat, c.Message?.TopicId, c.From),
            { MyChatMember: { } member } => (member.Chat, null, member.From),
            { StoppedMessageGeneration: { } s } => (s.Chat, s.MessageThreadId, null),
            _ => ((TgChat?)null, (int?)null, (TgUser?)null),
        };

        var linked = from is null ? null : await sp.GetRequiredService<TelegramAccountService>().LinkedUserAsync(from.Id);
        if (chat?.Type == "private" && SupportedLanguages.Find(linked?.Language) is { } own) return own;
        if (chat is not null)
        {
            var tg = sp.GetRequiredService<ITelegramRepository>();
            var binding = await tg.FindActiveBindingAsync(chat.Id, topic)
                          ?? (topic is null ? null : await tg.FindActiveBindingAsync(chat.Id, null));
            if (binding is not null) return await OfBookAsync(sp, binding.BookId);
        }
        return SupportedLanguages.Find(linked?.Language)
               ?? SupportedLanguages.FromTag(from?.LanguageCode)
               ?? SupportedLanguages.English;
    }
}
