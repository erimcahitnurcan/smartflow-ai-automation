using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartFlow.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddNeedsReview : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "NeedsReview",
                table: "SupportRequests",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateIndex(
                name: "IX_SupportRequests_NeedsReview",
                table: "SupportRequests",
                column: "NeedsReview");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_SupportRequests_NeedsReview",
                table: "SupportRequests");

            migrationBuilder.DropColumn(
                name: "NeedsReview",
                table: "SupportRequests");
        }
    }
}
