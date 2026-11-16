using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Text.Json;
using PitStop.Entidades.DTOs.Clientes;
using Xunit;

namespace PitStop.Pruebas.Clientes
{
    public sealed class ContratosClientesTests
    {
        [Fact]
        public void SolicitudCompleta_EsValida()
        {
            Assert.Empty(Errores(Valida()));
        }

        [Theory]
        [InlineData("8888111")]
        [InlineData("888811111")]
        [InlineData("8888A111")]
        [InlineData("8888-1111")]
        [InlineData("８８８８１１１１")]
        [InlineData("88881111 ")]
        public void TelefonoFueraDelFormato_SeRechaza(string telefono)
        {
            var solicitud = Valida();
            solicitud.Telefono = telefono;
            Assert.Contains(Errores(solicitud), e => e.MemberNames.Contains(nameof(solicitud.Telefono)));
        }

        [Theory]
        [InlineData("Identificacion")]
        [InlineData("Nombre")]
        [InlineData("Correo")]
        public void TextoObligatorioVacio_SeRechaza(string campo)
        {
            var solicitud = Valida();
            typeof(CrearClienteSolicitud).GetProperty(campo)!.SetValue(solicitud, " ");
            Assert.Contains(Errores(solicitud), e => e.MemberNames.Contains(campo));
        }

        [Fact]
        public void IdentificacionMayorQueLaColumna_SeRechaza()
        {
            var solicitud = Valida();
            solicitud.Identificacion = new string('A', 31);
            Assert.Contains(Errores(solicitud), e => e.MemberNames.Contains(nameof(solicitud.Identificacion)));
        }

        [Fact]
        public void IdentificacionEnElLimiteDeLaColumna_SeAcepta()
        {
            var solicitud = Valida();
            solicitud.Identificacion = new string('A', 30);
            Assert.Empty(Errores(solicitud));
        }

        [Theory]
        [InlineData(null, true)]
        [InlineData(0, false)]
        [InlineData(-1, false)]
        [InlineData(1, true)]
        public void VinculoOpcional_AdmiteNullOUnIdPositivo(int? id, bool valido)
        {
            var solicitud = Valida();
            solicitud.UsuarioId = id;
            Assert.Equal(valido, Errores(solicitud).Count == 0);
        }

        [Fact]
        public void DireccionNula_ConservaLaOpcionalidadDelEsquema()
        {
            var solicitud = Valida();
            solicitud.Direccion = null;
            Assert.Empty(Errores(solicitud));
        }

        [Theory]
        [InlineData("activo", "false")]
        [InlineData("id", "999")]
        [InlineData("contrasena", "\"DatoFicticio123\"")]
        public void PropiedadAjenaAlContrato_SeRechaza(string campo, string valor)
        {
            string entrada = "{\"identificacion\":\"M2-01\",\"nombre\":\"Cliente\","
                + "\"telefono\":\"88881111\",\"correo\":\"cliente@pitstop.example\","
                + "\"" + campo + "\":" + valor + "}";
            Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<CrearClienteSolicitud>(
                entrada, new JsonSerializerOptions(JsonSerializerDefaults.Web)));
        }

        private static CrearClienteSolicitud Valida() => new()
        {
            Identificacion = "M2-01", Nombre = "Cliente de prueba", Telefono = "88881111",
            Correo = "cliente@pitstop.example", Direccion = "Dirección de prueba"
        };

        private static List<ValidationResult> Errores(CrearClienteSolicitud solicitud)
        {
            var errores = new List<ValidationResult>();
            Validator.TryValidateObject(solicitud, new ValidationContext(solicitud), errores, validateAllProperties: true);
            return errores;
        }
    }
}
