using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Hekutenantcoreapp.Infrastructure.Migrations
{
    /// <summary>
    /// Data-only migration, runs once. The saved language now decides the screen language at sign-in.
    /// Until now it had no visible effect and every account started as "en" while the screens opened
    /// in Spanish, so "en" says nothing about what the person wants. Decision 2026-12-27 (user):
    /// move them all to "es"; whoever prefers English picks it once, and it is remembered.
    /// </summary>
    public partial class DefaultPreferredLanguageToSpanish : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                UPDATE "AspNetUsers" SET preferred_language = 'es' WHERE preferred_language <> 'es';
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Nothing to undo: which accounts had "en" isn't recorded, and it had no effect anyway.
        }
    }
}
