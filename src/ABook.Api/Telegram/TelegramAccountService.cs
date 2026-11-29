using System.Collections.Concurrent;
using System.Security.Cryptography;
using ABook.Core.Interfaces;
using ABook.Core.Models;
using static ABook.Api.Telegram.TelegramFormat;

namespace ABook.Api.Telegram;

/// <summary>
/// Linking a Telegram account to an abook user, one each way. The user makes a one-time code in Settings and opens
/// <c>t.me/&lt;bot&gt;?start=acc_CODE</c>; the bot links whoever sends it, in a private chat. A linked account manages
/// its own books in the private chat with the bot, and has full rights on them in any connected chat.
/// </summary>
public sealed class TelegramAccountService(
    ITelegramRepository tg,
    IUserRepository users,
    TelegramBotState bot,
    ILogger<TelegramAccountService> logger)
{
    public const string StartPrefix = "acc_";
    public static readonly TimeSpan CodeLifetime = TimeSpan.FromMinutes(15);

    // Telegram user → abook user, for the access check on every update (short-lived: unlinking takes effect quickly).
    private static readonly ConcurrentDictionary<long, (int? UserId, DateTime Until)> LinkedCache = new();

    public sealed record AccountCode(string Code, string StartParameter, string? Link, DateTime ExpiresAt);

    public async Task<AccountCode> CreateCodeAsync(int userId)
    {
        var code = Convert.ToBase64String(RandomNumberGenerator.GetBytes(18)).Replace('+', '-').Replace('/', '_');
        var expires = DateTime.UtcNow + CodeLifetime;
        await tg.AddAccountCodeAsync(new TelegramAccountCode
        {
            CodeHash = TelegramBindingService.HashCode(code), UserId = userId, ExpiresAt = expires,
        });
        var start = StartPrefix + code;
        return new AccountCode(code, start, bot.Username is null ? null : $"https://t.me/{bot.Username}?start={start}", expires);
    }

    /// <summary>Links the sender to the code's user. Returns the reply (HTML) either way.</summary>
    public async Task<string> LinkAsync(TgMessage message, string code)
    {
        if (message.Chat.Type != "private" || message.From is null)
            return Texts.T("tgbind.linkPrivate");
        var found = TelegramBindingService.LooksLikeCode(code) ? await tg.FindAccountCodeAsync(TelegramBindingService.HashCode(code)) : null;
        if (found is null) return Texts.T("tgbind.linkInvalid");
        if (found.UsedAt is not null) return Texts.T("tgbind.linkUsed");
        if (found.ExpiresAt < DateTime.UtcNow) return Texts.T("tgbind.linkExpired");

        var user = await users.GetByIdAsync(found.UserId);
        if (user is null) return Texts.T("tgbind.accountGone");
        var from = message.From;
        if (await users.GetByTelegramIdAsync(from.Id) is { } other && other.Id != user.Id)
            return Texts.T("tgbind.alreadyLinked", new { name = H(other.Username) });
        if (!await tg.TryUseAccountCodeAsync(found.Id)) return Texts.T("tgbind.linkUsedShort");

        // A user links one Telegram account: a new link replaces the old one.
        user.TelegramUserId = from.Id;
        user.TelegramUsername = Clip(from.Display, 100);
        user.TelegramLinkedAt = DateTime.UtcNow;
        await users.UpdateAsync(user);
        LinkedCache.TryRemove(from.Id, out _);
        logger.LogInformation("Telegram: abook user {UserId} linked Telegram account {TelegramId}.", user.Id, from.Id);
        // From now on the private chat speaks the account's language.
        using var texts = Texts.Use(SupportedLanguages.Find(user.Language) ?? Texts.Current);
        return Texts.T("tgbind.linked", new { name = H(user.Username) });
    }

    public async Task<bool> UnlinkAsync(AppUser user)
    {
        if (user.TelegramUserId is not long telegramId) return false;
        user.TelegramUserId = null;
        user.TelegramUsername = null;
        user.TelegramLinkedAt = null;
        await users.UpdateAsync(user);
        LinkedCache.TryRemove(telegramId, out _);
        return true;
    }

    /// <summary>The abook user a Telegram account is linked to (cached for a minute).</summary>
    public async Task<AppUser?> LinkedUserAsync(long telegramUserId)
    {
        if (LinkedCache.TryGetValue(telegramUserId, out var cached) && cached.Until > DateTime.UtcNow)
            return cached.UserId is int id ? await users.GetByIdAsync(id) : null;
        var user = await users.GetByTelegramIdAsync(telegramUserId);
        LinkedCache[telegramUserId] = (user?.Id, DateTime.UtcNow.AddMinutes(1));
        return user;
    }
}
