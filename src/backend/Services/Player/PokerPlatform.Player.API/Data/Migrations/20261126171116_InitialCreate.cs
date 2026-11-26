using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PokerPlatform.Player.API.Data.Migrations;

/// <inheritdoc />
public partial class _20261126171116_InitialCreate : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "Players",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                Username = table.Column<string>(type: "text", nullable: false),
                DisplayName = table.Column<string>(type: "text", nullable: false),
                AvatarUrl = table.Column<string>(type: "text", nullable: true),
                CountryCode = table.Column<string>(type: "text", nullable: true),
                CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Players", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "PlayerStats",
            columns: table => new
            {
                PlayerId = table.Column<Guid>(type: "uuid", nullable: false),
                Vpip = table.Column<decimal>(type: "numeric", nullable: false),
                Pfr = table.Column<decimal>(type: "numeric", nullable: false),
                AggressionFactor = table.Column<decimal>(type: "numeric", nullable: false),
                WinRateBb100 = table.Column<decimal>(type: "numeric", nullable: false),
                TotalHandsPlayed = table.Column<int>(type: "integer", nullable: false),
                UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_PlayerStats", x => x.PlayerId);
                table.ForeignKey(
                    name: "FK_PlayerStats_Players_PlayerId",
                    column: x => x.PlayerId,
                    principalTable: "Players",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_Players_Username",
            table: "Players",
            column: "Username",
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "PlayerStats");

        migrationBuilder.DropTable(
            name: "Players");
    }
}
