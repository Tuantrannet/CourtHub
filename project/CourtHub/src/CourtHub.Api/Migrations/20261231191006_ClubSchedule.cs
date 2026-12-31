using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CourtHub.Api.Migrations
{
    /// <inheritdoc />
    public partial class ClubSchedule : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "OpeningHours",
                columns: table => new
                {
                    ClubId = table.Column<Guid>(type: "uuid", nullable: false),
                    Day = table.Column<string>(type: "character varying(9)", maxLength: 9, nullable: false),
                    OpensAt = table.Column<int>(type: "integer", nullable: false),
                    ClosesAt = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OpeningHours", x => new { x.ClubId, x.Day });
                    table.CheckConstraint("CK_OpeningHours_Range", "0 <= \"OpensAt\" AND \"OpensAt\" < \"ClosesAt\" AND \"ClosesAt\" <= 1440");
                    table.ForeignKey(
                        name: "FK_OpeningHours_Clubs_ClubId",
                        column: x => x.ClubId,
                        principalTable: "Clubs",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "PricingRules",
                columns: table => new
                {
                    ClubId = table.Column<Guid>(type: "uuid", nullable: false),
                    Day = table.Column<string>(type: "character varying(9)", maxLength: 9, nullable: false),
                    From = table.Column<int>(type: "integer", nullable: false),
                    To = table.Column<int>(type: "integer", nullable: false),
                    PricePerHour = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PricingRules", x => new { x.ClubId, x.Day, x.From });
                    table.CheckConstraint("CK_PricingRules_Price", "\"PricePerHour\" >= 0");
                    table.CheckConstraint("CK_PricingRules_Range", "0 <= \"From\" AND \"From\" < \"To\" AND \"To\" <= 1440");
                    table.ForeignKey(
                        name: "FK_PricingRules_OpeningHours_ClubId_Day",
                        columns: x => new { x.ClubId, x.Day },
                        principalTable: "OpeningHours",
                        principalColumns: new[] { "ClubId", "Day" },
                        onDelete: ReferentialAction.Cascade);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "PricingRules");

            migrationBuilder.DropTable(
                name: "OpeningHours");
        }
    }
}
