using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace wedding_system_api.Migrations
{
    /// <inheritdoc />
    public partial class AddAvailableToPresents : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "Available",
                table: "presentsModel",
                type: "bit",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Available",
                table: "presentsModel");
        }
    }
}
