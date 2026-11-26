using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PokerPlatform.Payment.API.Data.Migrations;

/// <inheritdoc />
public partial class _20261126171104_InitialCreate : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "Accounts",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                PlayerId = table.Column<Guid>(type: "uuid", nullable: false),
                ChipBalance = table.Column<long>(type: "bigint", nullable: false),
                RealBalance = table.Column<long>(type: "bigint", nullable: false),
                DailyDeposited = table.Column<long>(type: "bigint", nullable: false),
                DailyResetAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                IsSelfExcluded = table.Column<bool>(type: "boolean", nullable: false),
                UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Accounts", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "Transactions",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                AccountId = table.Column<Guid>(type: "uuid", nullable: false),
                Type = table.Column<int>(type: "integer", nullable: false),
                Amount = table.Column<long>(type: "bigint", nullable: false),
                Status = table.Column<int>(type: "integer", nullable: false),
                ProviderRef = table.Column<string>(type: "text", nullable: true),
                ProviderName = table.Column<string>(type: "text", nullable: true),
                CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Transactions", x => x.Id);
            });

        migrationBuilder.CreateIndex(
            name: "IX_Accounts_PlayerId",
            table: "Accounts",
            column: "PlayerId",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_Transactions_AccountId_CreatedAt",
            table: "Transactions",
            columns: new[] { "AccountId", "CreatedAt" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "Accounts");

        migrationBuilder.DropTable(
            name: "Transactions");
    }
}
