using ABook.Core.Models;
using ABook.Infrastructure.VectorStore;
using Microsoft.EntityFrameworkCore;

namespace ABook.Infrastructure.Data;

public partial class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }

    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
    {
        base.OnConfiguring(optionsBuilder);
        // Suppress pending model changes warning during startup migration — harmless, migration applies anyway.
        optionsBuilder.ConfigureWarnings(warnings => warnings.Ignore(
            Microsoft.EntityFrameworkCore.Diagnostics.RelationalEventId.PendingModelChangesWarning));
    }

    public DbSet<Book> Books => Set<Book>();
    public DbSet<Chapter> Chapters => Set<Chapter>();
    public DbSet<Section> Sections => Set<Section>();
    public DbSet<ChapterVersion> ChapterVersions => Set<ChapterVersion>();
    public DbSet<AgentMessage> AgentMessages => Set<AgentMessage>();
    public DbSet<LlmConfiguration> LlmConfigurations => Set<LlmConfiguration>();
    public DbSet<AppUser> Users => Set<AppUser>();
    public DbSet<TokenUsageRecord> TokenUsageRecords => Set<TokenUsageRecord>();
    public DbSet<StoryBible> StoryBibles => Set<StoryBible>();
    public DbSet<CharacterCard> CharacterCards => Set<CharacterCard>();
    public DbSet<PlotThread> PlotThreads => Set<PlotThread>();
    public DbSet<LocationCard> LocationCards => Set<LocationCard>();
    public DbSet<StoryChange> StoryChanges => Set<StoryChange>();
    public DbSet<AgentRun> AgentRuns => Set<AgentRun>();
    public DbSet<ChapterEmbedding> ChapterEmbeddings => Set<ChapterEmbedding>();
    public DbSet<LlmPreset> LlmPresets => Set<LlmPreset>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<ServerSecret> ServerSecrets => Set<ServerSecret>();
    public DbSet<StoryBibleSnapshot> StoryBibleSnapshots => Set<StoryBibleSnapshot>();
    public DbSet<CharactersSnapshot> CharactersSnapshots => Set<CharactersSnapshot>();
    public DbSet<PlotThreadsSnapshot> PlotThreadsSnapshots => Set<PlotThreadsSnapshot>();
    public DbSet<BookSnapshot> BookSnapshots => Set<BookSnapshot>();
    public DbSet<CharacterCardVersion> CharacterCardVersions => Set<CharacterCardVersion>();
    public DbSet<PlotThreadVersion> PlotThreadVersions => Set<PlotThreadVersion>();
    public DbSet<ClarificationVersion> ClarificationVersions => Set<ClarificationVersion>();
    public DbSet<Illustration> Illustrations => Set<Illustration>();
    public DbSet<BookImage> BookImages => Set<BookImage>();
    public DbSet<VisualAsset> VisualAssets => Set<VisualAsset>();
    public DbSet<Clarification> Clarifications => Set<Clarification>();
    public DbSet<BookChatMessage> BookChatMessages => Set<BookChatMessage>();
    public DbSet<ChatProposal> ChatProposals => Set<ChatProposal>();
    public DbSet<TelegramBinding> TelegramBindings => Set<TelegramBinding>();
    public DbSet<TelegramBindCode> TelegramBindCodes => Set<TelegramBindCode>();
    public DbSet<TelegramMessageLink> TelegramMessageLinks => Set<TelegramMessageLink>();
    public DbSet<ContentRevision> ContentRevisions => Set<ContentRevision>();
    public DbSet<TelegramAccountCode> TelegramAccountCodes => Set<TelegramAccountCode>();
    public DbSet<TelegramCard> TelegramCards => Set<TelegramCard>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.HasPostgresExtension("vector");

        modelBuilder.Entity<AppUser>(u =>
        {
            u.HasKey(x => x.Id);
            u.HasIndex(x => x.Username).IsUnique();
            u.Property(x => x.Username).IsRequired().HasMaxLength(100);
            // One Telegram account per abook user and the other way round (nulls — not linked — don't count).
            u.HasIndex(x => x.TelegramUserId).IsUnique();
            u.Property(x => x.TelegramUsername).HasMaxLength(100);
            u.Property(x => x.TelegramFileFormat).HasMaxLength(10);
            u.Property(x => x.Language).HasMaxLength(10);
            u.Property(x => x.PasswordHash).IsRequired();
            u.HasOne(x => x.DefaultPreset)
             .WithMany()
             .HasForeignKey(x => x.DefaultPresetId)
             .OnDelete(DeleteBehavior.SetNull)
             .IsRequired(false);
        });

        modelBuilder.Entity<Book>(b =>
        {
            b.HasKey(x => x.Id);
            b.Property(x => x.Title).IsRequired().HasMaxLength(500);
            b.Property(x => x.Premise).IsRequired();
            b.Property(x => x.Genre).HasMaxLength(100);
            b.Property(x => x.Status).HasConversion<string>();
            b.Property(x => x.Language).HasMaxLength(100).HasDefaultValue("English");
            b.Property(x => x.IllustrationsEnabled).HasDefaultValue(false);
            b.Property(x => x.ShowSectionsInOutput).HasDefaultValue(false);
            b.Property(x => x.ChatPartRequestsEnabled).HasDefaultValue(false);
            b.Property(x => x.PlanReviewEnabled).HasDefaultValue(true).HasSentinel(true);
            b.Property(x => x.Mode).HasConversion<string>().HasMaxLength(20);
            b.Property(x => x.ChatMemory).HasDefaultValue(string.Empty);
            b.HasMany(x => x.Chapters).WithOne(x => x.Book).HasForeignKey(x => x.BookId).OnDelete(DeleteBehavior.Cascade);
            b.HasMany(x => x.AgentMessages).WithOne(x => x.Book).HasForeignKey(x => x.BookId).OnDelete(DeleteBehavior.Cascade);
            b.HasMany(x => x.LlmConfigurations).WithOne(x => x.Book).HasForeignKey(x => x.BookId).OnDelete(DeleteBehavior.Cascade);
            b.HasOne(x => x.User)
             .WithMany(x => x.Books)
             .HasForeignKey(x => x.UserId)
             .OnDelete(DeleteBehavior.SetNull)
             .IsRequired(false);
              b.HasOne(x => x.BaseBook)
               .WithMany(x => x.DerivedBooks)
               .HasForeignKey(x => x.BaseBookId)
               .OnDelete(DeleteBehavior.SetNull)
               .IsRequired(false);
        });

        modelBuilder.Entity<Chapter>(c =>
        {
            c.HasKey(x => x.Id);
            c.Property(x => x.Title).HasMaxLength(500);
            c.Property(x => x.Status).HasConversion<string>();
            c.Property(x => x.PovCharacter).HasDefaultValue(string.Empty);
            c.Property(x => x.CharactersInvolvedJson).HasDefaultValue("[]");
            c.Property(x => x.PlotThreadsJson).HasDefaultValue("[]");
            c.Property(x => x.ForeshadowingNotes).HasDefaultValue(string.Empty);
            c.Property(x => x.PayoffNotes).HasDefaultValue(string.Empty);
            c.Property(x => x.MustInclude).HasDefaultValue(string.Empty);
            c.Property(x => x.InnerLine).HasDefaultValue(string.Empty);
            c.Property(x => x.KeepOut).HasDefaultValue(string.Empty);
            c.Property(x => x.StoryDate).HasDefaultValue(string.Empty);
            c.Property(x => x.InnerAfter).HasDefaultValue(string.Empty);
            c.Property(x => x.RelationshipsAfter).HasDefaultValue(string.Empty);
            c.Property(x => x.IsArchived).HasDefaultValue(false);
            c.HasIndex(x => new { x.BookId, x.SortOrder });
            c.HasOne(x => x.Book)
             .WithMany(x => x.Chapters)
             .HasForeignKey(x => x.BookId)
             .OnDelete(DeleteBehavior.Cascade);
            c.HasOne(x => x.Section)
             .WithMany(x => x.Chapters)
             .HasForeignKey(x => x.SectionId)
             .OnDelete(DeleteBehavior.SetNull)
             .IsRequired(false);
        });

        modelBuilder.Entity<Section>(s =>
        {
            s.HasKey(x => x.Id);
            s.Property(x => x.Title).HasMaxLength(500);
            s.Property(x => x.CharactersInvolvedJson).HasDefaultValue("[]");
            s.Property(x => x.PlotThreadsJson).HasDefaultValue("[]");
            s.Property(x => x.MustInclude).HasDefaultValue(string.Empty);
            s.Property(x => x.InnerLine).HasDefaultValue(string.Empty);
            s.Property(x => x.KeepOut).HasDefaultValue(string.Empty);
            s.Property(x => x.StoryDate).HasDefaultValue(string.Empty);
            s.Property(x => x.PlannedChapters).HasDefaultValue(1);
            s.HasIndex(x => new { x.BookId, x.SortOrder });
            s.HasOne(x => x.Book)
             .WithMany(x => x.Sections)
             .HasForeignKey(x => x.BookId)
             .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<AgentMessage>(m =>
        {
            m.HasKey(x => x.Id);
            m.Property(x => x.AgentRole).HasConversion<string>();
            m.Property(x => x.MessageType).HasConversion<string>();
            m.Property(x => x.IsDeleted).HasDefaultValue(false);
            m.HasOne(x => x.Book)
             .WithMany(x => x.AgentMessages)
             .HasForeignKey(x => x.BookId)
             .OnDelete(DeleteBehavior.Cascade);
            m.HasOne(x => x.Chapter)
             .WithMany(x => x.AgentMessages)
             .HasForeignKey(x => x.ChapterId)
             .OnDelete(DeleteBehavior.SetNull);
            m.HasIndex(x => x.BookId);
            m.HasIndex(x => x.ChapterId);
        });

        modelBuilder.Entity<LlmConfiguration>(l =>
        {
            l.HasKey(x => x.Id);
            l.Property(x => x.Provider).HasConversion<string>();
            l.Property(x => x.ModelName).IsRequired().HasMaxLength(200);
            l.Property(x => x.Endpoint).HasMaxLength(500);
            l.Property(x => x.ImageProvider).HasConversion<string>().HasMaxLength(50);
            l.Property(x => x.ImageEndpoint).HasMaxLength(500);
            l.Property(x => x.ImageApiKey).HasMaxLength(500);
            l.Property(x => x.ImageModel).HasMaxLength(500);
            l.Property(x => x.UnloadLlmBeforeRender).HasDefaultValue(false);
            l.HasOne(x => x.Book)
             .WithMany(x => x.LlmConfigurations)
             .HasForeignKey(x => x.BookId)
             .OnDelete(DeleteBehavior.Cascade);
            l.HasIndex(x => x.BookId).IsUnique();
        });

        modelBuilder.Entity<TokenUsageRecord>(t =>
        {
            t.HasKey(x => x.Id);
            t.Property(x => x.AgentRole).HasConversion<string>();
            t.Property(x => x.IsDeleted).HasDefaultValue(false);
            t.Property(x => x.FailureReason).HasMaxLength(1000);
            t.HasOne(x => x.Book)
             .WithMany()
             .HasForeignKey(x => x.BookId)
             .OnDelete(DeleteBehavior.Cascade);
            t.HasOne(x => x.Chapter)
             .WithMany()
             .HasForeignKey(x => x.ChapterId)
             .OnDelete(DeleteBehavior.SetNull)
             .IsRequired(false);
            t.HasIndex(x => x.BookId);
        });

        modelBuilder.Entity<StoryBible>(s =>
        {
            s.HasKey(x => x.Id);
            s.HasOne(x => x.Book)
             .WithOne(x => x.StoryBible)
             .HasForeignKey<StoryBible>(x => x.BookId)
             .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<CharacterCard>(c =>
        {
            c.HasKey(x => x.Id);
            c.Property(x => x.Name).IsRequired().HasMaxLength(200);
            c.Property(x => x.Role).HasConversion<string>();
            c.Property(x => x.IsArchived).HasDefaultValue(false);
            c.Property(x => x.VisualPrompt).HasDefaultValue(string.Empty);
            c.Property(x => x.BirthDate).HasDefaultValue(string.Empty);
            c.Property(x => x.VisualPromptSourceHash).HasMaxLength(64);
            c.HasOne(x => x.Book)
             .WithMany(x => x.CharacterCards)
             .HasForeignKey(x => x.BookId)
             .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<Clarification>(c =>
        {
            c.HasKey(x => x.Id);
            c.Property(x => x.Source).HasConversion<string>().HasMaxLength(20);
            c.Property(x => x.Kind).HasConversion<string>().HasMaxLength(20).HasDefaultValue(ClarificationKind.Memo);
            c.Ignore(x => x.FromChapterNumber);
            c.Ignore(x => x.ToChapterNumber);
            c.Property(x => x.Question).IsRequired();
            c.Property(x => x.Answer).IsRequired();
            c.Property(x => x.IsArchived).HasDefaultValue(false);
            c.HasOne(x => x.Book)
             .WithMany()
             .HasForeignKey(x => x.BookId)
             .OnDelete(DeleteBehavior.Cascade);
            c.HasIndex(x => x.BookId);
        });

        modelBuilder.Entity<BookChatMessage>(m =>
        {
            m.HasKey(x => x.Id);
            m.Property(x => x.Role).HasConversion<string>().HasMaxLength(20);
            m.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            m.Property(x => x.ConflictsJson).HasDefaultValue("[]");
            m.HasOne(x => x.Book)
             .WithMany()
             .HasForeignKey(x => x.BookId)
             .OnDelete(DeleteBehavior.Cascade);
            m.HasMany(x => x.Proposals)
             .WithOne(x => x.Message)
             .HasForeignKey(x => x.MessageId)
             .OnDelete(DeleteBehavior.Cascade);
            m.HasIndex(x => x.BookId);
        });

        modelBuilder.Entity<ChatProposal>(p =>
        {
            p.HasKey(x => x.Id);
            p.Property(x => x.Type).IsRequired().HasMaxLength(50);
            p.Property(x => x.Label).HasMaxLength(500);
            p.Property(x => x.Target).HasMaxLength(400);
            p.Property(x => x.OptionGroup).HasMaxLength(20);
            p.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            p.HasIndex(x => new { x.BookId, x.Status });
        });

        modelBuilder.Entity<CharacterCardVersion>(v =>
        {
            v.HasKey(x => x.Id);
            v.Property(x => x.Name).IsRequired().HasMaxLength(200);
            v.Property(x => x.Role).HasConversion<string>();
            v.Property(x => x.CreatedBy).HasMaxLength(100);
            v.Property(x => x.BirthDate).HasDefaultValue(string.Empty);
            v.HasOne(x => x.CharacterCard)
             .WithMany()
             .HasForeignKey(x => x.CharacterCardId)
             .OnDelete(DeleteBehavior.Cascade);
            v.HasIndex(x => new { x.CharacterCardId, x.VersionNumber }).IsUnique();
        });

        modelBuilder.Entity<PlotThread>(p =>
        {
            p.HasKey(x => x.Id);
            p.Property(x => x.Name).IsRequired().HasMaxLength(300);
            p.Property(x => x.Type).HasConversion<string>();
            p.Property(x => x.Status).HasConversion<string>();
            p.Property(x => x.IsArchived).HasDefaultValue(false);
            p.HasOne(x => x.Book)
             .WithMany(x => x.PlotThreads)
             .HasForeignKey(x => x.BookId)
             .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<LocationCard>(l =>
        {
            l.HasKey(x => x.Id);
            l.Property(x => x.Name).IsRequired().HasMaxLength(300);
            l.Property(x => x.IsArchived).HasDefaultValue(false);
            l.HasOne(x => x.Book)
             .WithMany(x => x.Locations)
             .HasForeignKey(x => x.BookId)
             .OnDelete(DeleteBehavior.Cascade);
            l.HasIndex(x => x.BookId);
        });

        modelBuilder.Entity<StoryChange>(c =>
        {
            c.HasKey(x => x.Id);
            c.Property(x => x.IsArchived).HasDefaultValue(false);
            c.HasOne(x => x.Book).WithMany(x => x.StoryChanges).HasForeignKey(x => x.BookId).OnDelete(DeleteBehavior.Cascade);
            c.HasOne(x => x.CharacterCard).WithMany().HasForeignKey(x => x.CharacterCardId).OnDelete(DeleteBehavior.Cascade);
            c.HasOne(x => x.LocationCard).WithMany().HasForeignKey(x => x.LocationCardId).OnDelete(DeleteBehavior.Cascade);
            c.HasOne(x => x.FromChapter).WithMany().HasForeignKey(x => x.FromChapterId).OnDelete(DeleteBehavior.Cascade);
            c.HasIndex(x => x.BookId);
        });

        modelBuilder.Entity<PlotThreadVersion>(v =>
        {
            v.HasKey(x => x.Id);
            v.Property(x => x.Name).IsRequired().HasMaxLength(300);
            v.Property(x => x.Type).HasConversion<string>();
            v.Property(x => x.Status).HasConversion<string>();
            v.Property(x => x.CreatedBy).HasMaxLength(100);
            v.HasOne(x => x.PlotThread)
             .WithMany()
             .HasForeignKey(x => x.PlotThreadId)
             .OnDelete(DeleteBehavior.Cascade);
            v.HasIndex(x => new { x.PlotThreadId, x.VersionNumber }).IsUnique();
        });

        modelBuilder.Entity<ClarificationVersion>(v =>
        {
            v.HasKey(x => x.Id);
            v.Property(x => x.CreatedBy).HasMaxLength(100);
            v.HasOne(x => x.Clarification)
             .WithMany()
             .HasForeignKey(x => x.ClarificationId)
             .OnDelete(DeleteBehavior.Cascade);
            v.HasIndex(x => new { x.ClarificationId, x.VersionNumber }).IsUnique();
        });

        modelBuilder.Entity<RefreshToken>(r =>
        {
            r.HasKey(x => x.Id);
            r.Property(x => x.TokenHash).IsRequired().HasMaxLength(64);
            r.Property(x => x.ReplacedByHash).HasMaxLength(64);
            r.HasIndex(x => x.TokenHash).IsUnique();
            r.HasIndex(x => x.UserId);
            r.HasOne(x => x.User)
             .WithMany()
             .HasForeignKey(x => x.UserId)
             .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<ServerSecret>(s =>
        {
            s.HasKey(x => x.Name);
            s.Property(x => x.Name).HasMaxLength(100);
            s.Property(x => x.Value).IsRequired();
        });

        modelBuilder.Entity<LlmPreset>(p =>
        {
            p.HasKey(x => x.Id);
            p.Property(x => x.Name).IsRequired().HasMaxLength(200);
            p.Property(x => x.Provider).HasConversion<string>();
            p.Property(x => x.ModelName).IsRequired().HasMaxLength(200);
            p.Property(x => x.Endpoint).HasMaxLength(500);
            p.Property(x => x.ImageProvider).HasConversion<string>().HasMaxLength(50);
            p.Property(x => x.ImageEndpoint).HasMaxLength(500);
            p.Property(x => x.ImageApiKey).HasMaxLength(500);
            p.Property(x => x.ImageModel).HasMaxLength(500);
            p.Property(x => x.UnloadLlmBeforeRender).HasDefaultValue(false);
            // UserId null = shared preset. A user's own presets go with them; they must never turn shared.
            p.HasOne(x => x.User)
             .WithMany()
             .HasForeignKey(x => x.UserId)
             .OnDelete(DeleteBehavior.Cascade)
             .IsRequired(false);
        });

        modelBuilder.Entity<AgentRun>(r =>
        {
            r.HasKey(x => x.Id);
            r.Property(x => x.RunType).IsRequired().HasMaxLength(50);
            r.Property(x => x.Status).HasConversion<string>();
            r.Property(x => x.CurrentRole).HasConversion<string>();
            r.HasOne(x => x.Book)
             .WithMany()
             .HasForeignKey(x => x.BookId)
             .OnDelete(DeleteBehavior.Cascade);
            r.HasOne(x => x.PendingMessage)
             .WithMany()
             .HasForeignKey(x => x.PendingMessageId)
             .OnDelete(DeleteBehavior.SetNull)
             .IsRequired(false);
            r.HasIndex(x => new { x.BookId, x.Status });
        });

        modelBuilder.Entity<ChapterVersion>(v =>
        {
            v.HasKey(x => x.Id);
            v.Property(x => x.Title).HasMaxLength(500);
            v.Property(x => x.Status).HasConversion<string>();
            v.Property(x => x.CreatedBy).HasMaxLength(100);
            v.Property(x => x.PovCharacter).HasDefaultValue(string.Empty);
            v.Property(x => x.CharactersInvolvedJson).HasDefaultValue("[]");
            v.Property(x => x.PlotThreadsJson).HasDefaultValue("[]");
            v.Property(x => x.ForeshadowingNotes).HasDefaultValue(string.Empty);
            v.Property(x => x.PayoffNotes).HasDefaultValue(string.Empty);
            v.Property(x => x.MustInclude).HasDefaultValue(string.Empty);
            v.Property(x => x.InnerLine).HasDefaultValue(string.Empty);
            v.Property(x => x.KeepOut).HasDefaultValue(string.Empty);
            v.Property(x => x.StoryDate).HasDefaultValue(string.Empty);
            v.Property(x => x.IsActive).HasDefaultValue(false);
            v.Property(x => x.HasEmbeddings).HasDefaultValue(false);
            v.HasOne(x => x.Chapter)
             .WithMany(x => x.Versions)
             .HasForeignKey(x => x.ChapterId)
             .OnDelete(DeleteBehavior.Cascade);
            v.HasIndex(x => new { x.ChapterId, x.VersionNumber }).IsUnique();
            v.HasIndex(x => new { x.ChapterId, x.IsActive });
        });

        // Update ChapterEmbedding to include optional FK to ChapterVersion
        modelBuilder.Entity<ChapterEmbedding>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Text).IsRequired();
            e.Property(x => x.Embedding).HasColumnType("vector");
            e.HasIndex(x => new { x.BookId, x.ChapterId, x.ChunkIndex }).IsUnique()
             .HasFilter("\"ChapterVersionId\" IS NULL");
            e.HasIndex(x => new { x.BookId, x.ChapterVersionId, x.ChunkIndex }).IsUnique()
             .HasFilter("\"ChapterVersionId\" IS NOT NULL");
            e.HasIndex(x => x.BookId);
        });

        modelBuilder.Entity<Illustration>(i =>
        {
            i.HasKey(x => x.Id);
            i.Property(x => x.Kind).HasConversion<string>().HasMaxLength(20);
            i.Property(x => x.Orientation).HasConversion<string>().HasMaxLength(20);
            i.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            i.Property(x => x.CharacterNamesJson).HasDefaultValue("[]");
            i.HasOne(x => x.Book)
             .WithMany()
             .HasForeignKey(x => x.BookId)
             .OnDelete(DeleteBehavior.Cascade);
            i.HasOne(x => x.Chapter)
             .WithMany()
             .HasForeignKey(x => x.ChapterId)
             .OnDelete(DeleteBehavior.Cascade)
             .IsRequired(false);
            i.HasOne<CharacterCard>()
             .WithMany()
             .HasForeignKey(x => x.CharacterCardId)
             .OnDelete(DeleteBehavior.Cascade)
             .IsRequired(false);
            i.HasOne<CharacterCard>()
             .WithMany()
             .HasForeignKey(x => x.FocusCharacterId)
             .OnDelete(DeleteBehavior.SetNull)
             .IsRequired(false);
            i.HasOne(x => x.Image)
             .WithMany()
             .HasForeignKey(x => x.ImageId)
             .OnDelete(DeleteBehavior.SetNull)
             .IsRequired(false);
            i.HasIndex(x => new { x.BookId, x.ChapterId });
        });

        modelBuilder.Entity<BookImage>(b =>
        {
            b.HasKey(x => x.Id);
            b.Property(x => x.ContentType).HasMaxLength(100);
            b.HasOne(x => x.Book)
             .WithMany()
             .HasForeignKey(x => x.BookId)
             .OnDelete(DeleteBehavior.Cascade);
            b.HasIndex(x => x.BookId);
        });

        modelBuilder.Entity<VisualAsset>(a =>
        {
            a.HasKey(x => x.Id);
            a.Property(x => x.Name).HasMaxLength(200);
            a.Property(x => x.Kind).HasConversion<string>().HasMaxLength(20);
            a.HasOne(x => x.Book)
             .WithMany()
             .HasForeignKey(x => x.BookId)
             .OnDelete(DeleteBehavior.Cascade);
            // Characters are recreated when the Characters phase re-runs; the outfit is re-linked by name.
            a.HasOne<CharacterCard>()
             .WithMany()
             .HasForeignKey(x => x.CharacterCardId)
             .OnDelete(DeleteBehavior.SetNull)
             .IsRequired(false);
            a.HasIndex(x => new { x.BookId, x.Name }).IsUnique();
        });

        modelBuilder.Entity<StoryBibleSnapshot>(s =>
        {
            s.HasKey(x => x.Id);
            s.Property(x => x.Reason).HasMaxLength(500);
            s.HasIndex(x => x.BookId);
        });

        modelBuilder.Entity<CharactersSnapshot>(c =>
        {
            c.HasKey(x => x.Id);
            c.Property(x => x.Reason).HasMaxLength(500);
            c.Property(x => x.Source).HasMaxLength(100).HasDefaultValue("phase-reset");
            c.HasIndex(x => x.BookId);
        });

        modelBuilder.Entity<PlotThreadsSnapshot>(p =>
        {
            p.HasKey(x => x.Id);
            p.Property(x => x.Reason).HasMaxLength(500);
            p.Property(x => x.Source).HasMaxLength(100).HasDefaultValue("phase-reset");
            p.HasIndex(x => x.BookId);
        });

        modelBuilder.Entity<BookSnapshot>(b =>
        {
            b.HasKey(x => x.Id);
            b.Property(x => x.Title).HasMaxLength(500);
            b.Property(x => x.Genre).HasMaxLength(100);
            b.Property(x => x.Language).HasMaxLength(100);
            b.Property(x => x.Mode).HasConversion<string>().HasMaxLength(20);
            b.Property(x => x.Reason).HasMaxLength(500);
            b.HasIndex(x => x.BookId);
        });

        modelBuilder.Entity<TelegramBinding>(b =>
        {
            b.HasKey(x => x.Id);
            b.Property(x => x.ChatType).HasMaxLength(20);
            b.Property(x => x.ChatTitle).HasMaxLength(300);
            b.Property(x => x.Level).HasConversion<string>().HasMaxLength(20);
            b.Property(x => x.FileFormat).HasMaxLength(10).HasDefaultValue(TelegramFileFormats.Default);
            b.Property(x => x.LiveDrafts).HasDefaultValue(true);
            b.Property(x => x.RevokedReason).HasMaxLength(300);
            b.HasOne(x => x.Book)
             .WithMany()
             .HasForeignKey(x => x.BookId)
             .OnDelete(DeleteBehavior.Cascade);
            b.HasIndex(x => x.BookId);
            // One book per chat + topic; a null topic (whole chat / General) counts as a value too.
            b.HasIndex(x => new { x.ChatId, x.ThreadId })
             .IsUnique()
             .AreNullsDistinct(false)
             .HasFilter("\"RevokedAt\" IS NULL");
            b.Ignore(x => x.IsActive);
            b.Ignore(x => x.IsPrivate);
            b.Ignore(x => x.IsChannel);
        });

        modelBuilder.Entity<TelegramBindCode>(c =>
        {
            c.HasKey(x => x.Id);
            c.Property(x => x.CodeHash).HasMaxLength(64).IsRequired();
            c.Property(x => x.FileFormat).HasMaxLength(10);
            c.Property(x => x.Level).HasConversion<string>().HasMaxLength(20);
            c.HasIndex(x => x.CodeHash).IsUnique();
            c.HasOne(x => x.Book)
             .WithMany()
             .HasForeignKey(x => x.BookId)
             .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<TelegramCard>(c =>
        {
            c.HasKey(x => x.Id);
            c.HasIndex(x => new { x.ChatId, x.MessageId }).IsUnique();
            c.HasOne<Book>()
             .WithMany()
             .HasForeignKey(x => x.BookId)
             .OnDelete(DeleteBehavior.Cascade)
             .IsRequired(false);
        });

        modelBuilder.Entity<TelegramAccountCode>(c =>
        {
            c.HasKey(x => x.Id);
            c.Property(x => x.CodeHash).HasMaxLength(64).IsRequired();
            c.HasIndex(x => x.CodeHash).IsUnique();
            c.HasOne(x => x.User)
             .WithMany()
             .HasForeignKey(x => x.UserId)
             .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<TelegramMessageLink>(l =>
        {
            l.HasKey(x => x.Id);
            l.Property(x => x.Kind).HasConversion<string>().HasMaxLength(20);
            l.Property(x => x.ContentHash).HasMaxLength(64);
            l.HasOne(x => x.Binding)
             .WithMany()
             .HasForeignKey(x => x.BindingId)
             .OnDelete(DeleteBehavior.Cascade);
            l.HasIndex(x => new { x.BindingId, x.Kind, x.RefId });
            l.HasIndex(x => new { x.BindingId, x.MessageId });
        });

        modelBuilder.Entity<ContentRevision>(r =>
        {
            r.HasKey(x => x.Id);
            r.Property(x => x.EntityType).HasMaxLength(40).IsRequired();
            r.Property(x => x.Op).HasConversion<string>().HasMaxLength(10);
            r.Property(x => x.DataHash).HasMaxLength(64);
            r.HasOne<Book>()
             .WithMany()
             .HasForeignKey(x => x.BookId)
             .OnDelete(DeleteBehavior.Cascade);
            r.HasIndex(x => new { x.BookId, x.At });
            r.HasIndex(x => new { x.EntityType, x.EntityId, x.Id });
        });

        modelBuilder.Entity<AgentMessage>().Property(x => x.Origin).HasMaxLength(300);
        modelBuilder.Entity<BookChatMessage>().Property(x => x.Origin).HasMaxLength(300);
        modelBuilder.Entity<Clarification>().Property(x => x.Origin).HasMaxLength(300);
    }
}
