using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;

namespace FarmaDeyMuo.Api.Common.Storage;

/// <summary>
/// REQ-FLEX-02: Interfaz desacoplada para almacenamiento privado de facturas.
/// Hoy usa Supabase Storage; mañana puede cambiarse por Cloudflare R2 o AWS S3 cambiando una sola clase.
/// </summary>
public interface IFileStorageService
{
    Task<string> UploadPrivateAsync(string objectPath, byte[] data, string contentType, CancellationToken ct = default);
    Task<string> GetSignedUrlAsync(string objectPath, int expiresInSeconds = 300, CancellationToken ct = default);
    Task<(byte[] Data, string ContentType)?> ReadLocalFileAsync(string objectPath, CancellationToken ct = default);
}

public class StorageOptions
{
    public const string SectionName = "Storage";
    public string Provider { get; set; } = "Local"; // "Supabase" | "Local"
    public string LocalPath { get; set; } = "local_uploads";
}

public class SupabaseStorageOptions
{
    public const string SectionName = "Supabase";
    public string Url { get; set; } = string.Empty;
    public string ServiceRoleKey { get; set; } = string.Empty;
    public string BucketName { get; set; } = "facturas-privadas";
    public int SignedUrlSeconds { get; set; } = 300;
}

public class SupabaseStorageService(
    HttpClient httpClient,
    IOptions<SupabaseStorageOptions> options,
    ILogger<SupabaseStorageService> logger) : IFileStorageService
{
    private readonly SupabaseStorageOptions _opts = options.Value;

    public async Task<string> UploadPrivateAsync(string objectPath, byte[] data, string contentType, CancellationToken ct = default)
    {
        EnsureConfigured();
        var cleanPath = objectPath.TrimStart('/');
        var url = $"{_opts.Url.TrimEnd('/')}/storage/v1/object/{_opts.BucketName}/{cleanPath}";

        using var request = new HttpRequestMessage(HttpMethod.Post, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _opts.ServiceRoleKey);
        request.Headers.Add("apikey", _opts.ServiceRoleKey);
        request.Headers.Add("x-upsert", "true");
        request.Content = new ByteArrayContent(data);
        request.Content.Headers.ContentType = new MediaTypeHeaderValue(contentType);

        var response = await httpClient.SendAsync(request, ct);
        if (!response.IsSuccessStatusCode)
        {
            var body = await response.Content.ReadAsStringAsync(ct);
            logger.LogError("Error subiendo archivo a Supabase Storage ({Status}): {Body}", response.StatusCode, body);
            throw new DomainException("No se pudo guardar la imagen de la factura en Supabase Storage.", StatusCodes.Status502BadGateway, "STORAGE_UPLOAD_FAILED");
        }

        return cleanPath;
    }

    public async Task<string> GetSignedUrlAsync(string objectPath, int expiresInSeconds = 300, CancellationToken ct = default)
    {
        EnsureConfigured();
        var cleanPath = objectPath.TrimStart('/');
        var ttl = expiresInSeconds > 0 ? expiresInSeconds : _opts.SignedUrlSeconds;
        var url = $"{_opts.Url.TrimEnd('/')}/storage/v1/object/sign/{_opts.BucketName}/{cleanPath}";

        using var request = new HttpRequestMessage(HttpMethod.Post, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _opts.ServiceRoleKey);
        request.Headers.Add("apikey", _opts.ServiceRoleKey);
        request.Content = new StringContent(JsonSerializer.Serialize(new { expiresIn = ttl }), Encoding.UTF8, "application/json");

        var response = await httpClient.SendAsync(request, ct);
        var body = await response.Content.ReadAsStringAsync(ct);

        if (!response.IsSuccessStatusCode)
        {
            logger.LogError("Error generando Signed URL en Supabase Storage ({Status}): {Body}", response.StatusCode, body);
            throw new DomainException("No se pudo generar la URL temporal de la factura.", StatusCodes.Status502BadGateway, "STORAGE_SIGN_FAILED");
        }

        using var doc = JsonDocument.Parse(body);
        var signedSegment = doc.RootElement.GetProperty("signedURL").GetString()
            ?? throw new DomainException("Respuesta inválida de Supabase Storage.", StatusCodes.Status502BadGateway);

        return $"{_opts.Url.TrimEnd('/')}/storage/v1{signedSegment}";
    }

    public Task<(byte[] Data, string ContentType)?> ReadLocalFileAsync(string objectPath, CancellationToken ct = default)
        => Task.FromResult<(byte[] Data, string ContentType)?>(null);

    private void EnsureConfigured()
    {
        if (string.IsNullOrWhiteSpace(_opts.Url) || string.IsNullOrWhiteSpace(_opts.ServiceRoleKey))
            throw new DomainException("Supabase Storage no está configurado. Verifica Supabase__Url y Supabase__ServiceRoleKey.", StatusCodes.Status500InternalServerError, "STORAGE_NOT_CONFIGURED");
    }
}

public class LocalDevStorageService(IOptions<StorageOptions> options, IWebHostEnvironment env) : IFileStorageService
{
    private readonly string _root = Path.IsPathRooted(options.Value.LocalPath)
        ? options.Value.LocalPath
        : Path.Combine(env.ContentRootPath, options.Value.LocalPath);

    public async Task<string> UploadPrivateAsync(string objectPath, byte[] data, string contentType, CancellationToken ct = default)
    {
        var safePath = objectPath.Replace('\\', '/').TrimStart('/');
        var fullPath = Path.GetFullPath(Path.Combine(_root, safePath));
        if (!fullPath.StartsWith(Path.GetFullPath(_root), StringComparison.OrdinalIgnoreCase))
            throw new DomainException("Ruta de almacenamiento inválida.", StatusCodes.Status400BadRequest);

        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
        await File.WriteAllBytesAsync(fullPath, data, ct);
        return safePath;
    }

    public Task<string> GetSignedUrlAsync(string objectPath, int expiresInSeconds = 300, CancellationToken ct = default)
    {
        var encoded = Uri.EscapeDataString(objectPath.TrimStart('/'));
        return Task.FromResult($"/api/v1/facturas/local-preview?path={encoded}");
    }

    public async Task<(byte[] Data, string ContentType)?> ReadLocalFileAsync(string objectPath, CancellationToken ct = default)
    {
        var safePath = objectPath.Replace('\\', '/').TrimStart('/');
        var fullPath = Path.GetFullPath(Path.Combine(_root, safePath));
        if (!fullPath.StartsWith(Path.GetFullPath(_root), StringComparison.OrdinalIgnoreCase) || !File.Exists(fullPath))
            return null;

        var ext = Path.GetExtension(fullPath).ToLowerInvariant();
        var contentType = ext switch
        {
            ".png" => "image/png",
            ".webp" => "image/webp",
            _ => "image/jpeg"
        };
        return (await File.ReadAllBytesAsync(fullPath, ct), contentType);
    }
}
