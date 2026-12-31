using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SouqCore.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddRefundApprovalWorkflow : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "RefundReason",
                table: "vendor_orders",
                type: "character varying(400)",
                maxLength: 400,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RefundRequestStatus",
                table: "vendor_orders",
                type: "character varying(32)",
                maxLength: 32,
                nullable: false,
                defaultValue: "None");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "RefundRequestedAtUtc",
                table: "vendor_orders",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RefundReviewNote",
                table: "vendor_orders",
                type: "character varying(400)",
                maxLength: 400,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "RefundReviewedAtUtc",
                table: "vendor_orders",
                type: "timestamp with time zone",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "RefundReason",
                table: "vendor_orders");

            migrationBuilder.DropColumn(
                name: "RefundRequestStatus",
                table: "vendor_orders");

            migrationBuilder.DropColumn(
                name: "RefundRequestedAtUtc",
                table: "vendor_orders");

            migrationBuilder.DropColumn(
                name: "RefundReviewNote",
                table: "vendor_orders");

            migrationBuilder.DropColumn(
                name: "RefundReviewedAtUtc",
                table: "vendor_orders");
        }
    }
}
