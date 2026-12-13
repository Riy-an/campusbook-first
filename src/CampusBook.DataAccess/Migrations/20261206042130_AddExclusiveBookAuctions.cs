using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CampusBook.DataAccess.Migrations
{
    /// <inheritdoc />
    public partial class AddExclusiveBookAuctions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "AuctionEndsAt",
                table: "Books",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "AuctionFinalized",
                table: "Books",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<decimal>(
                name: "CurrentHighestBid",
                table: "Books",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "HighestBidderId",
                table: "Books",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsExclusive",
                table: "Books",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "BookBids",
                columns: table => new
                {
                    BidId = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    BookId = table.Column<int>(type: "int", nullable: false),
                    BidderId = table.Column<int>(type: "int", nullable: false),
                    Amount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BookBids", x => x.BidId);
                    table.ForeignKey(
                        name: "FK_BookBids_Books_BookId",
                        column: x => x.BookId,
                        principalTable: "Books",
                        principalColumn: "BookId",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_BookBids_Users_BidderId",
                        column: x => x.BidderId,
                        principalTable: "Users",
                        principalColumn: "UserId",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Books_HighestBidderId",
                table: "Books",
                column: "HighestBidderId");

            migrationBuilder.CreateIndex(
                name: "IX_Books_IsExclusive_Status_AuctionEndsAt",
                table: "Books",
                columns: new[] { "IsExclusive", "Status", "AuctionEndsAt" });

            migrationBuilder.CreateIndex(
                name: "IX_BookBids_BidderId",
                table: "BookBids",
                column: "BidderId");

            migrationBuilder.CreateIndex(
                name: "IX_BookBids_BookId_Amount",
                table: "BookBids",
                columns: new[] { "BookId", "Amount" });

            migrationBuilder.AddForeignKey(
                name: "FK_Books_Users_HighestBidderId",
                table: "Books",
                column: "HighestBidderId",
                principalTable: "Users",
                principalColumn: "UserId",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Books_Users_HighestBidderId",
                table: "Books");

            migrationBuilder.DropTable(
                name: "BookBids");

            migrationBuilder.DropIndex(
                name: "IX_Books_HighestBidderId",
                table: "Books");

            migrationBuilder.DropIndex(
                name: "IX_Books_IsExclusive_Status_AuctionEndsAt",
                table: "Books");

            migrationBuilder.DropColumn(
                name: "AuctionEndsAt",
                table: "Books");

            migrationBuilder.DropColumn(
                name: "AuctionFinalized",
                table: "Books");

            migrationBuilder.DropColumn(
                name: "CurrentHighestBid",
                table: "Books");

            migrationBuilder.DropColumn(
                name: "HighestBidderId",
                table: "Books");

            migrationBuilder.DropColumn(
                name: "IsExclusive",
                table: "Books");
        }
    }
}
