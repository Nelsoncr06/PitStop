using System;

namespace PitStop.Entidades.DTOs.Ordenes;

// Reglas exclusivas de órdenes; no cambia contratos de otros módulos.
// se comunica con el front-end a través de la API, y se usa para mapear la información
// de la base de datos a un objeto DTO que se pueda serializar a JSON.
public static class ReglasOrdenes
{
    public const string Recibida = "Recibida";
    public const string EnDiagnostico = "En diagnóstico";
    public const string EnReparacion = "En reparación";
    public const string ListaParaEntrega = "Lista para entrega";
    public const string Entregada = "Entregada";
    public const string Cancelada = "Cancelada";

    public const decimal MaximoDecimal = 9999999999.99m;

    public static bool EstadoValido(string estado) =>
        estado is Recibida or EnDiagnostico or EnReparacion
            or ListaParaEntrega or Entregada or Cancelada;

    public static bool Cerrada(string estado) =>
        estado is Entregada or Cancelada;

    public static bool EnTrabajo(string estado) =>
        estado is EnDiagnostico or EnReparacion;

    // Define el avance entre estados y permite cancelar desde los tres primeros.
    public static bool TransicionValida(string anterior, string siguiente) =>
        (anterior, siguiente) switch
        {
            (Recibida, EnDiagnostico)
                or (EnDiagnostico, EnReparacion)
                or (EnReparacion, ListaParaEntrega)
                or (ListaParaEntrega, Entregada) => true,
            (Recibida or EnDiagnostico or EnReparacion, Cancelada) => true,
            _ => false
        };

    // Redondea el importe a dos decimales y, en caso de empate, se aleja de cero.
    public static decimal TotalLinea(decimal cantidad, decimal precioUnitario) =>
        decimal.Round(cantidad * precioUnitario, 2, MidpointRounding.AwayFromZero);
}

public enum MotivoErrorOrdenes
{
    DatosInvalidos,
    SinPermiso,
    NoEncontrado,
    Conflicto
}

// Conserva el motivo del error junto con su mensaje.
public sealed class ErrorOrdenes(MotivoErrorOrdenes motivo, string mensaje) : Exception(mensaje)
{
    public MotivoErrorOrdenes Motivo { get; } = motivo;
}