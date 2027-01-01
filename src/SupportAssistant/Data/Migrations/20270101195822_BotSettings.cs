using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SupportAssistant.Data.Migrations
{
    /// <inheritdoc />
    public partial class BotSettings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "BotName",
                table: "Tenants",
                type: "character varying(60)",
                maxLength: 60,
                nullable: false,
                defaultValue: "Destek Asistanı");

            migrationBuilder.AddColumn<string>(
                name: "WelcomeMessage",
                table: "Tenants",
                type: "character varying(300)",
                maxLength: 300,
                nullable: false,
                defaultValue: "Merhaba! Size nasıl yardımcı olabilirim?");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "BotName",
                table: "Tenants");

            migrationBuilder.DropColumn(
                name: "WelcomeMessage",
                table: "Tenants");
        }
    }
}
