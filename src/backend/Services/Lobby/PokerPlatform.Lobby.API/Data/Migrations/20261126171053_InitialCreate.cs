using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PokerPlatform.Lobby.API.Data.Migrations;

/// <inheritdoc />
public partial class _20261126171053_InitialCreate : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "Tables",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                Name = table.Column<string>(type: "text", nullable: false),
                GameType = table.Column<int>(type: "integer", nullable: false),
                TableType = table.Column<int>(type: "integer", nullable: false),
                MinBuyIn = table.Column<long>(type: "bigint", nullable: false),
                MaxBuyIn = table.Column<long>(type: "bigint", nullable: false),
                SmallBlind = table.Column<long>(type: "bigint", nullable: false),
                BigBlind = table.Column<long>(type: "bigint", nullable: false),
                MaxSeats = table.Column<int>(type: "integer", nullable: false),
                Status = table.Column<int>(type: "integer", nullable: false),
                CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Tables", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "Waitlist",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                TableId = table.Column<Guid>(type: "uuid", nullable: false),
                PlayerId = table.Column<Guid>(type: "uuid", nullable: false),
                JoinedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Waitlist", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "TableSeats",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                TableId = table.Column<Guid>(type: "uuid", nullable: false),
                SeatNumber = table.Column<int>(type: "integer", nullable: false),
                PlayerId = table.Column<Guid>(type: "uuid", nullable: true),
                DisplayName = table.Column<string>(type: "text", nullable: true),
                Stack = table.Column<long>(type: "bigint", nullable: false),
                IsSittingOut = table.Column<bool>(type: "boolean", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_TableSeats", x => x.Id);
                table.ForeignKey(
                    name: "FK_TableSeats_Tables_TableId",
                    column: x => x.TableId,
                    principalTable: "Tables",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_Tables_Status_TableType",
            table: "Tables",
            columns: new[] { "Status", "TableType" });

        migrationBuilder.CreateIndex(
            name: "IX_TableSeats_TableId_SeatNumber",
            table: "TableSeats",
            columns: new[] { "TableId", "SeatNumber" },
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "TableSeats");

        migrationBuilder.DropTable(
            name: "Waitlist");

        migrationBuilder.DropTable(
            name: "Tables");
    }
}
