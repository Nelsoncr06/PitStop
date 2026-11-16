using System.Collections.Generic;
using PitStop.Entidades.DTOs.Catalogos;

namespace PitStop.Datos.Inicializacion;

// Definiciones y fuentes: docs/Catalogo_OBD_inicial.md.
// Causas y gravedad son orientación académica; no constituyen diagnóstico automático.
public static class CatalogoObdInicial
{
    public static IReadOnlyList<CodigoObdSolicitud> Obtener()
    {
        var datos = new List<CodigoObdSolicitud>
        {
            new() { Codigo = "P0171", Descripcion = "Mezcla pobre en banco 1", Sistema = "Alimentación",
                CausasProbables = "Posibles entradas de aire o suministro insuficiente de combustible; requiere comprobar mediciones.", Gravedad = "Media" },
            new() { Codigo = "P0172", Descripcion = "Mezcla rica en banco 1", Sistema = "Alimentación",
                CausasProbables = "Posible exceso de combustible o medición incorrecta de mezcla; requiere diagnóstico.", Gravedad = "Media" },
            new() { Codigo = "P0300", Descripcion = "Fallo de combustión aleatorio o en varios cilindros", Sistema = "Combustión",
                CausasProbables = "Posibles problemas de encendido, inyección o condición mecánica; comprobar antes de sustituir piezas.", Gravedad = "Alta" },
            new() { Codigo = "P0420", Descripcion = "Eficiencia del catalizador por debajo del umbral en banco 1", Sistema = "Emisiones",
                CausasProbables = "Posible deterioro del catalizador o efecto de otra falla; requiere comprobar la causa.", Gravedad = "Media" }
        };
        for (int cilindro = 1; cilindro <= 4; cilindro++)
            datos.Add(new CodigoObdSolicitud
            {
                Codigo = "P030" + cilindro, Descripcion = "Fallo de combustión en cilindro " + cilindro,
                Sistema = "Combustión", Gravedad = "Alta",
                CausasProbables = "Posibles problemas de bujía, bobina o inyector del cilindro; confirmar con pruebas."
            });
        return datos;
    }
}
