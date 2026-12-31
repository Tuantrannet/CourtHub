using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CourtHub.Api.Migrations
{
    /// <inheritdoc />
    public partial class BookingRequests : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Bookings_PlayerId",
                table: "Bookings");

            migrationBuilder.AddColumn<Guid>(
                name: "RequestId",
                table: "Bookings",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Bookings_HoldExpiresAt",
                table: "Bookings",
                column: "HoldExpiresAt",
                filter: "\"Status\" = 'Held'");

            migrationBuilder.CreateIndex(
                name: "IX_Bookings_PlayerId_RequestId",
                table: "Bookings",
                columns: new[] { "PlayerId", "RequestId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Bookings_HoldExpiresAt",
                table: "Bookings");

            migrationBuilder.DropIndex(
                name: "IX_Bookings_PlayerId_RequestId",
                table: "Bookings");

            migrationBuilder.DropColumn(
                name: "RequestId",
                table: "Bookings");

            migrationBuilder.CreateIndex(
                name: "IX_Bookings_PlayerId",
                table: "Bookings",
                column: "PlayerId");
        }
    }
}
