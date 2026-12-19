using BrainArena.Infrastructure.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BrainArena.Infrastructure.Data.Migrations
{
    /// <summary>
    /// Written by hand: the EF migration tool was blocked by Windows Application Control in this session.
    /// The change is one nullable column, so it's equivalent to what `migrations add` would generate.
    /// </summary>
    [DbContext(typeof(BrainArenaDbContext))]
    [Migration("20261022220000_AddPurchasePaymentReference")]
    public partial class AddPurchasePaymentReference : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ExternalPaymentId",
                table: "Purchases",
                type: "text",
                nullable: true);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ExternalPaymentId",
                table: "Purchases");
        }
    }
}
