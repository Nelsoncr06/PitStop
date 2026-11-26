using Microsoft.AspNetCore.Mvc;

// Controlador de ejemplo que genera pronósticos del tiempo simulados.
namespace PitStop.API.Controllers
{
    [ApiController]
    // [controller] toma el nombre de la clase sin el sufijo Controller.
    [Route("[controller]")]
    public class WeatherForecastController : ControllerBase
    {
        private static readonly string[] Summaries =
        [
            "Freezing", "Bracing", "Chilly", "Cool", "Mild", "Warm", "Balmy", "Hot", "Sweltering", "Scorching"
        ];

        [HttpGet(Name = "GetWeatherForecast")]
        public IEnumerable<WeatherForecast> Get()
        {
            // Genera un pronóstico por día para los próximos cinco días, a partir de mañana.
            return Enumerable.Range(1, 5).Select(index => new WeatherForecast
            {
                Date = DateOnly.FromDateTime(DateTime.Now.AddDays(index)),
                // El límite superior es exclusivo, así que la temperatura va de -20 a 54 °C.
                TemperatureC = Random.Shared.Next(-20, 55),
                // Elige una descripción al azar, independientemente de la temperatura.
                Summary = Summaries[Random.Shared.Next(Summaries.Length)]
            })
            .ToArray();
        }
    }
}