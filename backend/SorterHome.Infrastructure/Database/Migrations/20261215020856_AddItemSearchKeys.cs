using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SorterHome.Infrastructure.Database.Migrations
{
    /// <inheritdoc />
    public partial class AddItemSearchKeys : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterDatabase()
                .Annotation("Npgsql:CollationDefinition:category_order", "en-u-ks-level1,en-u-ks-level1,icu,False")
                .Annotation("Npgsql:CollationDefinition:natural", "en-u-kn-true-ks-level1,en-u-kn-true-ks-level1,icu,False");

            migrationBuilder.AddColumn<string>(
                name: "category_key",
                table: "items",
                type: "text",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "description_key",
                table: "items",
                type: "text",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<bool>(
                name: "has_default_name",
                table: "items",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "name_key",
                table: "items",
                type: "text",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<int>(
                name: "search_keys_version",
                table: "items",
                type: "integer",
                nullable: false,
                defaultValue: 0);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "category_key",
                table: "items");

            migrationBuilder.DropColumn(
                name: "description_key",
                table: "items");

            migrationBuilder.DropColumn(
                name: "has_default_name",
                table: "items");

            migrationBuilder.DropColumn(
                name: "name_key",
                table: "items");

            migrationBuilder.DropColumn(
                name: "search_keys_version",
                table: "items");

            migrationBuilder.AlterDatabase()
                .OldAnnotation("Npgsql:CollationDefinition:category_order", "en-u-ks-level1,en-u-ks-level1,icu,False")
                .OldAnnotation("Npgsql:CollationDefinition:natural", "en-u-kn-true-ks-level1,en-u-kn-true-ks-level1,icu,False");
        }
    }
}
