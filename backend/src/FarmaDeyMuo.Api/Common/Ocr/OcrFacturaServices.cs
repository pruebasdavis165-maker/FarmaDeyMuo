using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;

namespace FarmaDeyMuo.Api.Common.Ocr;

/// <summary>
/// REQ-FLEX-02: Interfaz desacoplada para extracción OCR/Visión de facturas.
/// Hoy usa Gemini API; mañana se puede sustituir por Azure Document Intelligence, OpenAI o Tesseract.
/// </summary>
public interface IOcrFacturaService
{
    Task<OcrFacturaExtractionResult> ExtraerFacturaAsync(byte[] imageBytes, string contentType, CancellationToken ct = default);
}

public class OcrOptions
{
    public const string SectionName = "Ocr";
    public string Provider { get; set; } = "Mock"; // "Gemini" | "Mock"
}

public class GeminiOptions
{
    public const string SectionName = "Gemini";
    public string ApiKey { get; set; } = string.Empty;
    public string Model { get; set; } = "gemini-2.5-flash";
}

public record OcrFacturaExtractionResult(
    string? ProveedorDetectado,
    string? NumeroFacturaDetectado,
    DateOnly? FechaFacturaDetectada,
    List<OcrFacturaItemDetectado> Items,
    string ProveedorOcrUsado
);

public record OcrFacturaItemDetectado(
    string NombreDetectado,
    string? CodigoBarrasDetectado,
    int Cantidad,
    string UnidadCompra, // "Caja" | "Unidad"
    decimal CostoUnitario,
    string? NumeroLote,
    DateOnly? FechaVencimiento
);

public class GeminiOcrFacturaService(
    HttpClient httpClient,
    IOptions<GeminiOptions> options,
    ILogger<GeminiOcrFacturaService> logger) : IOcrFacturaService
{
    private readonly GeminiOptions _opts = options.Value;

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNameCaseInsensitive = true,
        NumberHandling = JsonNumberHandling.AllowReadingFromString
    };

    public async Task<OcrFacturaExtractionResult> ExtraerFacturaAsync(byte[] imageBytes, string contentType, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(_opts.ApiKey))
        {
            throw new DomainException(
                "Gemini API Key no configurada. Define Gemini__ApiKey o cambia Ocr__Provider=Mock para pruebas.",
                StatusCodes.Status503ServiceUnavailable,
                "OCR_NOT_CONFIGURED");
        }

        var prompt = """
            Eres un experto en lectura de facturas de proveedores farmacéuticos en Nicaragua.
            Extrae la información de la factura en esta imagen y devuelve EXCLUSIVAMENTE un objeto JSON válido con la siguiente estructura exacta:
            {
              "proveedorDetectado": "string o null",
              "numeroFacturaDetectado": "string o null",
              "fechaFacturaDetectada": "YYYY-MM-DD o null",
              "items": [
                {
                  "nombreDetectado": "nombre del producto o medicamento",
                  "codigoBarrasDetectado": "string o null",
                  "cantidad": 1,
                  "unidadCompra": "Caja o Unidad",
                  "costoUnitario": 0.00,
                  "numeroLote": "string o null",
                  "fechaVencimiento": "YYYY-MM-DD o null"
                }
              ]
            }
            Reglas:
            - Si una fecha solo tiene mes y año (ej. 08/2027), devuelve el último día de ese mes (2027-08-31).
            - Los montos deben ser numéricos sin símbolo de moneda.
            - Si no detectas un campo opcional, devuelve null.
            - No incluyas texto adicional ni bloques markdown, solo JSON puro.
            """;

        var payload = new
        {
            contents = new[]
            {
                new
                {
                    parts = new object[]
                    {
                        new { text = prompt },
                        new
                        {
                            inline_data = new
                            {
                                mime_type = contentType,
                                data = Convert.ToBase64String(imageBytes)
                            }
                        }
                    }
                }
            },
            generationConfig = new
            {
                temperature = 0.1,
                responseMimeType = "application/json"
            }
        };

        var endpoint = $"https://generativelanguage.googleapis.com/v1beta/models/{_opts.Model}:generateContent?key={_opts.ApiKey}";
        using var req = new HttpRequestMessage(HttpMethod.Post, endpoint)
        {
            Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json")
        };

        var response = await httpClient.SendAsync(req, ct);
        var responseText = await response.Content.ReadAsStringAsync(ct);

        if (!response.IsSuccessStatusCode)
        {
            logger.LogError("Error invocando Gemini OCR ({Status}): {Body}", response.StatusCode, responseText);
            throw new DomainException("Error al procesar la imagen con Gemini OCR.", StatusCodes.Status502BadGateway, "OCR_PROVIDER_ERROR");
        }

        try
        {
            using var doc = JsonDocument.Parse(responseText);
            var text = doc.RootElement
                .GetProperty("candidates")[0]
                .GetProperty("content")
                .GetProperty("parts")[0]
                .GetProperty("text")
                .GetString();

            if (string.IsNullOrWhiteSpace(text))
                throw new InvalidOperationException("Respuesta vacía del modelo.");

            var parsed = JsonSerializer.Deserialize<GeminiRawFactura>(text, JsonOpts)
                ?? throw new InvalidOperationException("No se pudo deserializar JSON de factura.");

            var items = (parsed.Items ?? []).Select(i => new OcrFacturaItemDetectado(
                string.IsNullOrWhiteSpace(i.NombreDetectado) ? "Producto sin nombre" : i.NombreDetectado.Trim(),
                string.IsNullOrWhiteSpace(i.CodigoBarrasDetectado) ? null : i.CodigoBarrasDetectado.Trim(),
                Math.Max(1, i.Cantidad),
                string.Equals(i.UnidadCompra, "Caja", StringComparison.OrdinalIgnoreCase) ? "Caja" : "Unidad",
                Math.Max(0, i.CostoUnitario),
                string.IsNullOrWhiteSpace(i.NumeroLote) ? null : i.NumeroLote.Trim(),
                ParseDateOnly(i.FechaVencimiento)
            )).ToList();

            return new OcrFacturaExtractionResult(
                parsed.ProveedorDetectado?.Trim(),
                parsed.NumeroFacturaDetectado?.Trim(),
                ParseDateOnly(parsed.FechaFacturaDetectada),
                items,
                $"Gemini ({_opts.Model})"
            );
        }
        catch (Exception ex) when (ex is not DomainException)
        {
            logger.LogError(ex, "Error parseando respuesta de Gemini OCR: {Raw}", responseText);
            throw new DomainException("No se pudo interpretar la factura escaneada. Intenta con una foto más nítida.", StatusCodes.Status422UnprocessableEntity, "OCR_PARSE_FAILED");
        }
    }

    private static DateOnly? ParseDateOnly(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        return DateOnly.TryParse(value.Trim(), out var d) ? d : null;
    }

    private sealed class GeminiRawFactura
    {
        public string? ProveedorDetectado { get; set; }
        public string? NumeroFacturaDetectado { get; set; }
        public string? FechaFacturaDetectada { get; set; }
        public List<GeminiRawItem>? Items { get; set; }
    }

    private sealed class GeminiRawItem
    {
        public string? NombreDetectado { get; set; }
        public string? CodigoBarrasDetectado { get; set; }
        public int Cantidad { get; set; } = 1;
        public string? UnidadCompra { get; set; }
        public decimal CostoUnitario { get; set; }
        public string? NumeroLote { get; set; }
        public string? FechaVencimiento { get; set; }
    }
}

public class MockOcrFacturaService : IOcrFacturaService
{
    public Task<OcrFacturaExtractionResult> ExtraerFacturaAsync(byte[] imageBytes, string contentType, CancellationToken ct = default)
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var result = new OcrFacturaExtractionResult(
            ProveedorDetectado: "Distribuidora Farmacéutica Demo S.A.",
            NumeroFacturaDetectado: $"FAC-{Random.Shared.Next(10000, 99999)}",
            FechaFacturaDetectada: today,
            Items:
            [
                new OcrFacturaItemDetectado(
                    "Acetaminofén 500mg Caja x 100",
                    null,
                    2,
                    "Caja",
                    185.00m,
                    "LT-2027A",
                    today.AddMonths(14)),
                new OcrFacturaItemDetectado(
                    "Amoxicilina 500mg Cápsulas",
                    null,
                    1,
                    "Caja",
                    320.00m,
                    "LT-2027B",
                    today.AddMonths(8)),
                new OcrFacturaItemDetectado(
                    "Bolsa de Regalo Mediana",
                    null,
                    20,
                    "Unidad",
                    12.50m,
                    null,
                    null)
            ],
            ProveedorOcrUsado: "Mock (Modo Pruebas)"
        );

        return Task.FromResult(result);
    }
}
