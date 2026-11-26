using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using PitStop.Datos.Contexto;
using PitStop.Entidades.DTOs.Administracion;
using PitStop.Entidades.Modelos;

// Consulta y actualiza el IVA, los umbrales de mantenimiento, los datos del taller y la configuración SMTP.
namespace PitStop.Datos.Repositorios;

public sealed class ConfiguracionTallerRepositorio(PitStopDbContext db, TimeProvider reloj)
    : IConfiguracionTallerRepositorio
{
    private const string Iva = "IVA_PORCENTAJE",
        Km = "ALERTA_UMBRAL_KM",
        Dias = "ALERTA_UMBRAL_DIAS";

    private const string Taller = "TALLER_DATOS",
        Host = "SMTP_HOST",
        Puerto = "SMTP_PUERTO",
        Remitente = "SMTP_REMITENTE";

    // Las referencias fijas son nombres de configuración del servidor. No se aceptan del cliente.
    private const string RefUsuario = "SMTP_USUARIO_REF",
        RefContrasena = "SMTP_CONTRASENA_REF";

    private static readonly string[] Claves =
        [Iva, Km, Dias, Taller, Host, Puerto, Remitente, RefUsuario, RefContrasena];

    // Usa el mismo formato numérico al guardar y leer los valores.
    private static readonly CultureInfo Cultura = CultureInfo.InvariantCulture;

    public async Task<ConfiguracionConsulta> ConsultarAsync(CancellationToken ct)
    {
        var filas = await db.Configuraciones
            .AsNoTracking()
            .Where(c => Claves.Contains(c.Clave))
            .ToDictionaryAsync(c => c.Clave, ct);

        return Proyectar(filas);
    }

    public Task<ConfiguracionConsulta> CambiarAsync(
        int autorId,
        CambiarConfiguracionSolicitud s,
        CancellationToken ct) =>
        EscrituraAdministrativa.EjecutarAsync(db, autorId, async () =>
        {
            var filas = await db.Configuraciones
                .Where(c => Claves.Contains(c.Clave))
                .ToDictionaryAsync(c => c.Clave, ct);

            // Aplica únicamente los parámetros incluidos en la solicitud.
            if (s.IvaPorcentaje is decimal iva)
                Guardar(Iva, iva.ToString("0.##", Cultura));

            if (s.UmbralKm is int km)
                Guardar(Km, km.ToString(Cultura));

            if (s.UmbralDias is int dias)
                Guardar(Dias, dias.ToString(Cultura));

            if (s.DatosTaller is not null)
                Guardar(Taller, s.DatosTaller.Trim());

            if (s.Smtp is not null)
            {
                Guardar(Host, s.Smtp.Host.Trim());
                Guardar(Puerto, s.Smtp.Puerto.ToString(Cultura));
                Guardar(Remitente, s.Smtp.Remitente.Trim());

                // Guarda las claves de configuración donde el servidor obtiene las credenciales SMTP.
                Guardar(RefUsuario, "Smtp:Usuario");
                Guardar(RefContrasena, "Smtp:Contrasena");
            }

            return Proyectar(filas);

            // Actualiza o crea el parámetro y registra en bitácora únicamente los cambios efectivos.
            void Guardar(string clave, string valor)
            {
                if (filas.TryGetValue(clave, out var existente))
                {
                    if (existente.Valor == valor)
                        return;

                    existente.Valor = valor;
                }
                else
                {
                    var fila = new Configuracion
                    {
                        Clave = clave,
                        Valor = valor,
                        Descripcion = "Configuración del taller."
                    };

                    filas.Add(clave, fila);
                    db.Configuraciones.Add(fila);
                }

                // La PK es texto. El identificador 0 representa la configuración general y el detalle identifica la clave.
                db.Bitacoras.Add(new Bitacora
                {
                    UsuarioId = autorId,
                    Entidad = "Configuracion",
                    EntidadId = 0,
                    Accion = "Cambiar configuración",
                    Detalle = "Clave: " + clave,
                    Fecha = reloj.GetUtcNow().UtcDateTime
                });
            }
        }, ct);

    private static ConfiguracionConsulta Proyectar(Dictionary<string, Configuracion> filas)
    {
        string? Valor(string clave) => filas.TryGetValue(clave, out var fila) ? fila.Valor : null;

        // Lee los tres parámetros obligatorios y comprueba el rango y la precisión del IVA.
        if (!decimal.TryParse(Valor(Iva), NumberStyles.AllowDecimalPoint, Cultura, out decimal iva)
            || iva is < 0 or > 100
            || decimal.Round(iva, 2) != iva
            || !int.TryParse(Valor(Km), NumberStyles.None, Cultura, out int km)
            || !int.TryParse(Valor(Dias), NumberStyles.None, Cultura, out int dias))
            throw new InvalidOperationException("Revisa las tres configuraciones iniciales y sus formatos.");

        // SMTP es opcional. Si hay algún parámetro guardado, exige los tres y un puerto válido.
        ParametrosSmtp? smtp = null;
        if (Valor(Host) is not null || Valor(Puerto) is not null || Valor(Remitente) is not null)
        {
            if (Valor(Host) is not string host
                || Valor(Remitente) is not string remitente
                || !int.TryParse(Valor(Puerto), NumberStyles.None, Cultura, out int puerto)
                || puerto is < 1 or > 65535)
                throw new InvalidOperationException("La configuración SMTP guardada está incompleta.");

            smtp = new ParametrosSmtp
            {
                Host = host,
                Puerto = puerto,
                Remitente = remitente
            };
        }

        return new ConfiguracionConsulta(iva, km, dias, Valor(Taller), smtp);
    }
}