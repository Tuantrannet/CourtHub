using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CourtHub.Api.Migrations
{
    /// <inheritdoc />
    public partial class PreventOverlappingBookings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // btree_gist lets a GiST index compare uuid values with "=".
            migrationBuilder.Sql("CREATE EXTENSION IF NOT EXISTS btree_gist;");

            // Two rows conflict when the court is equal and the time ranges overlap. '[)' leaves out the end, so
            // back-to-back bookings are fine. Cancelled, expired and completed bookings do not hold the court.
            migrationBuilder.Sql("""
                ALTER TABLE "Bookings" ADD CONSTRAINT "EX_Bookings_NoOverlap"
                EXCLUDE USING gist ("CourtId" WITH =, tstzrange("StartAt", "EndAt", '[)') WITH &&)
                WHERE ("Status" IN ('Held', 'Confirmed'));
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // The extension stays: other objects may use it by now.
            migrationBuilder.Sql("""ALTER TABLE "Bookings" DROP CONSTRAINT "EX_Bookings_NoOverlap";""");
        }
    }
}
