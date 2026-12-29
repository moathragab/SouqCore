using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SouqCore.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddControlPlaneSwitches : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "CardSandboxEnabled",
                table: "platform_settings",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<bool>(
                name: "MaintenanceModeEnabled",
                table: "platform_settings",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "PaymobCheckoutEnabled",
                table: "platform_settings",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<bool>(
                name: "PromoCodesEnabled",
                table: "platform_settings",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<bool>(
                name: "RegistrationOpen",
                table: "platform_settings",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<bool>(
                name: "ReviewsEnabled",
                table: "platform_settings",
                type: "boolean",
                nullable: false,
                defaultValue: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "CardSandboxEnabled",
                table: "platform_settings");

            migrationBuilder.DropColumn(
                name: "MaintenanceModeEnabled",
                table: "platform_settings");

            migrationBuilder.DropColumn(
                name: "PaymobCheckoutEnabled",
                table: "platform_settings");

            migrationBuilder.DropColumn(
                name: "PromoCodesEnabled",
                table: "platform_settings");

            migrationBuilder.DropColumn(
                name: "RegistrationOpen",
                table: "platform_settings");

            migrationBuilder.DropColumn(
                name: "ReviewsEnabled",
                table: "platform_settings");
        }
    }
}
