using System;
using System.Threading;
using System.Threading.Tasks;
using System.Linq;
using Microsoft.EntityFrameworkCore;
using PitStop.Datos.Contexto;
using PitStop.Entidades.DTOs.Mantenimiento;

// Calcula y consulta las alertas de mantenimiento preventivo de los vehículos de PitStop.
namespace PitStop.Datos.Repositorios;

public sealed class AlertasRepositorio(PitStopDbContext db, TimeProvider reloj)
{
    public async Task CalcularDiarioAsync(CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);

        // Mismo primer bloqueo que administración, vehículos y entrega de órdenes.
        await EscrituraAdministrativa.BloquearAsync(db, "PitStop.M1.Administracion", ct);

        // Sin un vehículo específico, el cálculo diario abarca todos los vehículos.
        await CalcularAsync(null, null, ct);
        await tx.CommitAsync(ct);
    }

    // Al entregar una orden, recalcula las alertas del vehículo y cierra los ciclos de los servicios realizados.
    internal Task AlEntregarAsync(int vehiculoId, int ordenId, CancellationToken ct) =>
        CalcularAsync(vehiculoId, ordenId, ct);

    private async Task CalcularAsync(int? vehiculoId, int? ordenId, CancellationToken ct)
    {
        // Obtiene los umbrales del taller y usa la misma hora UTC para todo el cálculo.
        var parametros = await new ConfiguracionTallerRepositorio(db, reloj).ConsultarAsync(ct);
        DateTime ahora = reloj.GetUtcNow().UtcDateTime;

        // Calcula el próximo vencimiento a partir de la última entrega de cada servicio preventivo.
        // Guarda los plazos y su clasificación en @ciclo antes de actualizar las alertas.
        // Los parámetros interpolados se envían por separado a SQL Server.
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            DECLARE @vehiculo int={vehiculoId}, @orden int={ordenId}, @ahora datetime2={ahora};
            DECLARE @umbralKm int={parametros.UmbralKm}, @umbralDias int={parametros.UmbralDias};
            DECLARE @ciclo TABLE(VehiculoId int,TipoServicioId int,Km int NULL,Fecha date NULL,
                Estado nvarchar(20) NULL, PRIMARY KEY(VehiculoId,TipoServicioId));

            -- Una entrega concluye el ciclo de cada servicio efectivamente realizado.
            UPDATE a SET Estado=N'Cerrada', FechaCalculo=@ahora
            FROM dbo.AlertasMantenimiento a
            WHERE a.VehiculoId=@vehiculo AND a.Estado<>N'Cerrada'
              AND EXISTS(SELECT 1 FROM dbo.OrdenesDetalle l WHERE l.OrdenId=@orden
                AND l.Tipo='Servicio' AND l.TipoServicioId=a.TipoServicioId);

            ;WITH Servicios AS (
                SELECT DISTINCT o.VehiculoId,l.TipoServicioId,o.Id,o.KmIngreso,o.FechaEntrega
                FROM dbo.OrdenesTrabajo o JOIN dbo.OrdenesDetalle l ON l.OrdenId=o.Id
                WHERE o.Estado=N'Entregada' AND o.FechaEntrega IS NOT NULL
                  AND l.Tipo='Servicio' AND l.TipoServicioId IS NOT NULL
                  AND (@vehiculo IS NULL OR o.VehiculoId=@vehiculo)
            ), Ultimos AS (
                SELECT *, ROW_NUMBER() OVER(PARTITION BY VehiculoId,TipoServicioId
                    ORDER BY FechaEntrega DESC,Id DESC) AS Posicion FROM Servicios
            ), Plazos AS (
                SELECT u.VehiculoId,u.TipoServicioId,v.KilometrajeActual,
                    TRY_CONVERT(int,CONVERT(bigint,u.KmIngreso)+t.IntervaloKm) AS Km,
                    DATEADD(month,CASE WHEN t.IntervaloMeses BETWEEN 1 AND
                        DATEDIFF(month,u.FechaEntrega,CONVERT(date,'99991231')) THEN t.IntervaloMeses END,
                        CONVERT(date,u.FechaEntrega)) AS Fecha
                FROM Ultimos u JOIN dbo.Vehiculos v ON v.Id=u.VehiculoId
                JOIN dbo.TiposServicio t ON t.Id=u.TipoServicioId
                WHERE u.Posicion=1 AND v.Activo=1 AND t.Activo=1 AND t.Categoria='Preventivo'
            )
            INSERT @ciclo SELECT VehiculoId,TipoServicioId,Km,Fecha,NULL FROM Plazos;

            -- Migración lógica de alertas previas con un vencimiento ya registrado.
            ;WITH Previas AS (
                SELECT a.*, ROW_NUMBER() OVER(PARTITION BY a.VehiculoId,a.TipoServicioId ORDER BY a.Id DESC) AS Posicion
                FROM dbo.AlertasMantenimiento a
                JOIN dbo.TiposServicio t ON t.Id=a.TipoServicioId AND t.Activo=1 AND t.Categoria='Preventivo'
                JOIN dbo.Vehiculos v ON v.Id=a.VehiculoId AND v.Activo=1
                WHERE (@vehiculo IS NULL OR a.VehiculoId=@vehiculo)
            )
            INSERT @ciclo SELECT p.VehiculoId,p.TipoServicioId,p.KmVencimiento,p.FechaVencimiento,NULL
            FROM Previas p WHERE p.Posicion=1 AND NOT EXISTS(SELECT 1 FROM @ciclo c
                WHERE c.VehiculoId=p.VehiculoId AND c.TipoServicioId=p.TipoServicioId);

            UPDATE c SET Estado=CASE WHEN c.Km<v.KilometrajeActual OR c.Fecha<CONVERT(date,@ahora) THEN N'Vencido'
                     WHEN CONVERT(bigint,c.Km)-v.KilometrajeActual<=@umbralKm
                        OR DATEDIFF(day,@ahora,c.Fecha)<=@umbralDias THEN N'Próximo' END
            FROM @ciclo c JOIN dbo.Vehiculos v ON v.Id=c.VehiculoId;

            -- Una fila vigente por par. Se conserva el historial de filas cerradas.
            ;WITH Abiertas AS (
                SELECT a.*, ROW_NUMBER() OVER(PARTITION BY a.VehiculoId,a.TipoServicioId ORDER BY a.Id DESC) AS Posicion
                FROM dbo.AlertasMantenimiento a WHERE a.Estado<>N'Cerrada'
                  AND (@vehiculo IS NULL OR a.VehiculoId=@vehiculo)
            )
            UPDATE a SET Estado=N'Cerrada',FechaCalculo=@ahora FROM Abiertas a
            WHERE a.Posicion>1 OR EXISTS(SELECT 1 FROM @ciclo c WHERE c.VehiculoId=a.VehiculoId
                AND c.TipoServicioId=a.TipoServicioId AND c.Estado IS NULL)
                OR EXISTS(SELECT 1 FROM dbo.TiposServicio t WHERE t.Id=a.TipoServicioId
                    AND (t.Activo=0 OR t.Categoria<>'Preventivo'))
                OR EXISTS(SELECT 1 FROM dbo.Vehiculos v WHERE v.Id=a.VehiculoId AND v.Activo=0);

            UPDATE a SET Estado=c.Estado,KmVencimiento=c.Km,FechaVencimiento=c.Fecha,FechaCalculo=@ahora
            FROM dbo.AlertasMantenimiento a JOIN @ciclo c ON c.VehiculoId=a.VehiculoId AND c.TipoServicioId=a.TipoServicioId
            WHERE a.Estado<>N'Cerrada' AND c.Estado IS NOT NULL AND EXISTS(
                SELECT a.Estado,a.KmVencimiento,a.FechaVencimiento EXCEPT SELECT c.Estado,c.Km,c.Fecha);

            INSERT dbo.AlertasMantenimiento(VehiculoId,TipoServicioId,Estado,KmVencimiento,FechaVencimiento,FechaCalculo)
            SELECT c.VehiculoId,c.TipoServicioId,c.Estado,c.Km,c.Fecha,@ahora FROM @ciclo c
            WHERE c.Estado IS NOT NULL AND NOT EXISTS(SELECT 1 FROM dbo.AlertasMantenimiento a
                WHERE a.VehiculoId=c.VehiculoId AND a.TipoServicioId=c.TipoServicioId AND a.Estado<>N'Cerrada');
            """, ct);
    }

    public Task<AlertaConsulta[]> ConsultarAsync(
        int usuarioId,
        string rol,
        int? vehiculoId,
        int? clienteId,
        string? estado,
        CancellationToken ct)
    {
        // La autorización se evalúa en la misma consulta.
        // Si no se indica un estado, devuelve únicamente las alertas que siguen abiertas.
        return db.Database.SqlQuery<AlertaConsulta>($"""
        SELECT
            a.Id,
            a.VehiculoId,
            a.TipoServicioId,
            t.Nombre AS Servicio,
            a.Estado,
            a.KmVencimiento,
            CONVERT(datetime2, a.FechaVencimiento) AS FechaVencimiento
        FROM dbo.AlertasMantenimiento a
        JOIN dbo.Vehiculos v ON v.Id = a.VehiculoId
        JOIN dbo.Clientes c ON c.Id = v.ClienteId
        JOIN dbo.TiposServicio t ON t.Id = a.TipoServicioId
        WHERE ({vehiculoId} IS NULL OR a.VehiculoId = {vehiculoId})
          AND ({clienteId} IS NULL OR v.ClienteId = {clienteId})
          AND (
              ({estado} IS NULL AND a.Estado <> N'Cerrada')
              OR a.Estado = {estado}
          )
          AND (
              {rol} IN ('Administrador', 'Recepcionista')
              OR (
                  {rol} = 'Cliente'
                  AND c.Activo = 1
                  AND c.UsuarioId = {usuarioId}
              )
              OR (
                  {rol} = N'Mecánico'
                  AND EXISTS (
                      SELECT 1
                      FROM dbo.OrdenesTrabajo o
                      WHERE o.VehiculoId = v.Id
                        AND o.ClienteId = v.ClienteId
                        AND o.MecanicoId = {usuarioId}
                  )
              )
          )
        """)
            .OrderBy(a => a.VehiculoId)
            .ThenBy(a => a.TipoServicioId)
            .ThenByDescending(a => a.Id)
            .ToArrayAsync(ct);
    }
}