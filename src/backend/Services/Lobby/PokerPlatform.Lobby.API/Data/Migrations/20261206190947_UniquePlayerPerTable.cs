using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PokerPlatform.Lobby.API.Data.Migrations;

/// <inheritdoc />
public partial class _20261206190947_UniquePlayerPerTable : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateIndex(
            name: "IX_TableSeats_TableId_PlayerId",
            table: "TableSeats",
            columns: new[] { "TableId", "PlayerId" },
            unique: true,
            filter: "\"PlayerId\" IS NOT NULL");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_TableSeats_TableId_PlayerId",
            table: "TableSeats");
    }
}
