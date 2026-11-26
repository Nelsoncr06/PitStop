using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PitStop.Datos.Migraciones
{
    /// <inheritdoc />
    public partial class CierreFacturacionM9 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "FacturaSustituidaId",
                table: "Facturas",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "PagoReconocidoId",
                table: "Facturas",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<byte[]>(
                name: "PdfOriginal",
                table: "Facturas",
                type: "varbinary(max)",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Facturas_FacturaSustituidaId",
                table: "Facturas",
                column: "FacturaSustituidaId",
                unique: true,
                filter: "[FacturaSustituidaId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Facturas_PagoReconocidoId",
                table: "Facturas",
                column: "PagoReconocidoId");

            migrationBuilder.AddForeignKey(
                name: "FK_Facturas_Facturas_FacturaSustituidaId",
                table: "Facturas",
                column: "FacturaSustituidaId",
                principalTable: "Facturas",
                principalColumn: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_Facturas_Pagos_PagoReconocidoId",
                table: "Facturas",
                column: "PagoReconocidoId",
                principalTable: "Pagos",
                principalColumn: "Id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Facturas_Facturas_FacturaSustituidaId",
                table: "Facturas");

            migrationBuilder.DropForeignKey(
                name: "FK_Facturas_Pagos_PagoReconocidoId",
                table: "Facturas");

            migrationBuilder.DropIndex(
                name: "IX_Facturas_FacturaSustituidaId",
                table: "Facturas");

            migrationBuilder.DropIndex(
                name: "IX_Facturas_PagoReconocidoId",
                table: "Facturas");

            migrationBuilder.DropColumn(
                name: "FacturaSustituidaId",
                table: "Facturas");

            migrationBuilder.DropColumn(
                name: "PagoReconocidoId",
                table: "Facturas");

            migrationBuilder.DropColumn(
                name: "PdfOriginal",
                table: "Facturas");
        }
    }
}
