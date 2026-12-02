using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EbayManager.Api.Data.Migrations
{
    [DbContext(typeof(AppDbContext))]
    [Migration("20260826120000_AddOrderShipmentDetails")]
    public class AddOrderShipmentDetails : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ShipToPostalCode",
                table: "EbayOrders",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ItemId",
                table: "EbayOrderLines",
                type: "character varying(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ImageUrl",
                table: "EbayOrderLines",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TrackingNumber",
                table: "EbayOrderLines",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ShippingCarrier",
                table: "EbayOrderLines",
                type: "character varying(60)",
                maxLength: 60,
                nullable: true);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(name: "ShipToPostalCode", table: "EbayOrders");
            migrationBuilder.DropColumn(name: "ItemId", table: "EbayOrderLines");
            migrationBuilder.DropColumn(name: "ImageUrl", table: "EbayOrderLines");
            migrationBuilder.DropColumn(name: "TrackingNumber", table: "EbayOrderLines");
            migrationBuilder.DropColumn(name: "ShippingCarrier", table: "EbayOrderLines");
        }
    }
}
