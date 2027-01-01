using Microsoft.EntityFrameworkCore.Migrations;
using NpgsqlTypes;
using Pgvector;

#nullable disable

namespace SupportAssistant.Data.Migrations
{
    /// <inheritdoc />
    public partial class Search : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "EmbeddingDimensions",
                table: "Documents",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "EmbeddingModel",
                table: "Documents",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<Vector>(
                name: "Embedding",
                table: "Chunks",
                type: "vector",
                nullable: true);

            migrationBuilder.AddColumn<NpgsqlTsVector>(
                name: "SearchVector",
                table: "Chunks",
                type: "tsvector",
                nullable: false,
                computedColumnSql: "to_tsvector('turkish', coalesce(\"Heading\", '') || ' ' || \"Text\" ) || to_tsvector('turkish', translate(coalesce(\"Heading\", '') || ' ' || \"Text\" , 'Iİ', 'ıi'))",
                stored: true);

            migrationBuilder.CreateIndex(
                name: "IX_Chunks_SearchVector",
                table: "Chunks",
                column: "SearchVector")
                .Annotation("Npgsql:IndexMethod", "GIN");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Chunks_SearchVector",
                table: "Chunks");

            migrationBuilder.DropColumn(
                name: "SearchVector",
                table: "Chunks");

            migrationBuilder.DropColumn(
                name: "EmbeddingDimensions",
                table: "Documents");

            migrationBuilder.DropColumn(
                name: "EmbeddingModel",
                table: "Documents");

            migrationBuilder.DropColumn(
                name: "Embedding",
                table: "Chunks");
        }
    }
}
