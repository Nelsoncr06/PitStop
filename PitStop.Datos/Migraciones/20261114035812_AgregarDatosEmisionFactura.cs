using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PitStop.Datos.Migraciones
{
    /// <inheritdoc />
    public partial class AgregarDatosEmisionFactura : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "DatosEmisionJson",
                table: "Facturas",
                type: "varchar(max)",
                unicode: false,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "DatosEmisionJson",
                table: "Facturas");
        }
    }
}
