using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using PitStop.Web.Services;

namespace PitStop.Web.Models;

// Definiciones usadas tanto para mostrar el campo como para construir el cuerpo JSON permitido.
public sealed record Campo(string Clave, string Etiqueta, string Tipo = "text", bool Obligatorio = true,
    string? Min = null, string? Max = null, string? Patron = null, string? Ayuda = null,
    IReadOnlyList<Opcion>? Opciones = null, bool Id = false)
{
    public static Campo Elegir(string clave, string etiqueta, params string[] valores) =>
        new(clave, etiqueta, "select", Opciones: valores.Select(v => new Opcion(v, v)).ToList());
}

// Reúne los campos permitidos, los valores introducidos y los errores de un formulario.
public sealed class Editor(string titulo, string volver, string boton, List<Campo> campos)
{
    public string Titulo { get; } = titulo;
    public string Volver { get; } = volver;
    public string Boton { get; } = boton;
    public List<Campo> Campos { get; } = campos;
    public string? Contexto { get; set; }
    public string? Confirmacion { get; set; }
    public string? Version { get; set; }
    public Dictionary<string, string?> Valores { get; } = new(StringComparer.OrdinalIgnoreCase);
    public string? Valor(string clave) => Valores.GetValueOrDefault(clave);

    // Recupera los valores editables de un registro existente.
    public void Cargar(JsonElement registro)
    {
        foreach (var campo in Campos.Where(c => c.Tipo != "password"))
        {
            if (registro.TryGetProperty(campo.Clave, out var valor) && valor.ValueKind != JsonValueKind.Null)
                Valores[campo.Clave] = valor.ToString();
        }
    }

    // Convierte los campos declarados al tipo esperado y conserva los valores corregibles.
    public Dictionary<string, object?> Leer(IFormCollection form, ModelStateDictionary errores)
    {
        var body = new Dictionary<string, object?>();
        foreach (var campo in Campos)
        {
            var enviado = form[campo.Clave].ToString();
            var valor = campo.Tipo == "password" ? enviado : enviado.Trim();
            Valores[campo.Clave] = campo.Tipo == "password" ? null : valor;
            body[campo.Clave] = null;
            if (string.IsNullOrEmpty(valor))
            {
                if (campo.Obligatorio)
                    errores.AddModelError(campo.Clave, $"Completa el campo «{campo.Etiqueta}».");
                continue;
            }

            if (campo.Tipo == "select" && campo.Opciones?.Any(o => o.Valor == valor) != true)
            {
                errores.AddModelError(campo.Clave, "Selecciona una opción válida.");
                continue;
            }

            if (campo.Id || campo.Tipo == "entero")
            {
                if (int.TryParse(valor, NumberStyles.Integer, CultureInfo.InvariantCulture, out var numero) &&
                    (!campo.Id || numero > 0))
                    body[campo.Clave] = numero;
                else
                    errores.AddModelError(campo.Clave, "Escribe un número entero válido.");
            }
            else if (campo.Tipo == "importe")
            {
                if (decimal.TryParse(valor, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
                    CultureInfo.InvariantCulture, out var numero) && decimal.Round(numero, 2) == numero)
                    body[campo.Clave] = numero;
                else
                    errores.AddModelError(campo.Clave, "Escribe un importe con hasta dos decimales.");
            }
            else if (campo.Tipo == "email" && !new EmailAddressAttribute().IsValid(valor))
                errores.AddModelError(campo.Clave, "Escribe un correo válido.");
            else
                body[campo.Clave] = valor;

            if (body[campo.Clave] is int or decimal)
            {
                var numero = Convert.ToDecimal(body[campo.Clave], CultureInfo.InvariantCulture);
                if (campo.Min is not null && numero < decimal.Parse(campo.Min, CultureInfo.InvariantCulture) ||
                    campo.Max is not null && numero > decimal.Parse(campo.Max, CultureInfo.InvariantCulture))
                    errores.AddModelError(campo.Clave, "El valor está fuera del intervalo permitido.");
            }

            if (campo.Patron is not null && !System.Text.RegularExpressions.Regex.IsMatch(valor, "^(" + campo.Patron + ")$"))
                errores.AddModelError(campo.Clave, campo.Ayuda ?? "El formato es incorrecto.");
        }
        return body;
    }

    // Relaciona los nombres de campo del contrato HTTP con los del editor.
    public void Anotar(ErrorApi error, ModelStateDictionary errores)
    {
        errores.AddModelError("", error.Message);
        foreach (var (clave, mensajes) in error.Campos)
        {
            var nombre = clave.Split('.').Last();
            var campo = Campos.FirstOrDefault(c => string.Equals(c.Clave, nombre, StringComparison.OrdinalIgnoreCase));
            foreach (var mensaje in mensajes)
                errores.AddModelError(campo?.Clave ?? "", mensaje);
        }
    }
}
