using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ABook.Infrastructure.Migrations
{
    /// <summary>
    /// Brings existing books' free-form language onto the supported spellings, so their agents get prompts in it:
    /// a language named in any of the supported languages (25 names) gets that name's exact spelling ("russian " →
    /// "Russian", "русский" → "Русский"); a code or other alias gets the English name ("de" → "German"). Anything
    /// else is left as it is (English prompts). The list is fixed here on purpose — later changes to
    /// SupportedLanguages must not change what this migration did.
    /// </summary>
    public partial class NormalizeBookLanguages : Migration
    {
        private static readonly (string Variant, string Canonical)[] Spellings =
        [
            ("English", "English"), ("Англійська", "Англійська"), ("Английский", "Английский"), ("Angielski", "Angielski"), ("Englisch", "Englisch"),
            ("en", "English"), ("eng", "English"),
            ("Ukrainian", "Ukrainian"), ("Українська", "Українська"), ("Украинский", "Украинский"), ("Ukraiński", "Ukraiński"), ("Ukrainisch", "Ukrainisch"),
            ("uk", "Ukrainian"), ("ua", "Ukrainian"), ("ukr", "Ukrainian"), ("українська мова", "Українська"),
            ("Russian", "Russian"), ("Російська", "Російська"), ("Русский", "Русский"), ("Rosyjski", "Rosyjski"), ("Russisch", "Russisch"),
            ("ru", "Russian"), ("rus", "Russian"), ("русский язык", "Русский"),
            ("Polish", "Polish"), ("Польська", "Польська"), ("Польский", "Польский"), ("Polski", "Polski"), ("Polnisch", "Polnisch"),
            ("pl", "Polish"), ("pol", "Polish"), ("język polski", "Polski"),
            ("German", "German"), ("Німецька", "Німецька"), ("Немецкий", "Немецкий"), ("Niemiecki", "Niemiecki"), ("Deutsch", "Deutsch"),
            ("de", "German"), ("deu", "German"), ("ger", "German"),
        ];

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            foreach (var (variant, canonical) in Spellings)
                migrationBuilder.Sql(
                    $"UPDATE \"Books\" SET \"Language\" = '{canonical}' " +
                    $"WHERE lower(btrim(\"Language\")) = lower('{variant}') AND \"Language\" <> '{canonical}';");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // The original spellings are not kept; the normalised ones mean the same language.
        }
    }
}
