using BrainArena.Infrastructure.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BrainArena.Infrastructure.Data.Migrations
{
    /// <summary>
    /// Written by hand: the EF migration tool was blocked by Windows Application Control in this session.
    /// One string column for the ProductKind enum; existing products are all games, so they default to "Game".
    /// </summary>
    [DbContext(typeof(BrainArenaDbContext))]
    [Migration("20261220210000_AddProductKind")]
    public partial class AddProductKind : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Kind",
                table: "Products",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Game");
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Kind",
                table: "Products");
        }
    }
}
