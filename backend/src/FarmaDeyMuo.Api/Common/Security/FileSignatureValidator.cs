namespace FarmaDeyMuo.Api.Common.Security;

/// <summary>
/// Valida tamaño máximo (2 MB) y firma binaria real (Magic Bytes) para JPEG, PNG y WebP.
/// Previene carga de archivos maliciosos disfrazados con extensión de imagen.
/// </summary>
public static class FileSignatureValidator
{
    public const long MaxInvoiceImageBytes = 2 * 1024 * 1024; // 2 MB

    public static (bool IsValid, string DetectedContentType, string Extension, string? Error) ValidateImage(byte[] data)
    {
        if (data == null || data.Length == 0)
            return (false, "", "", "El archivo está vacío.");

        if (data.Length > MaxInvoiceImageBytes)
            return (false, "", "", "El archivo excede el tamaño máximo permitido de 2 MB.");

        if (data.Length < 12)
            return (false, "", "", "Archivo demasiado pequeño para ser una imagen válida.");

        // JPEG: FF D8 FF
        if (data[0] == 0xFF && data[1] == 0xD8 && data[2] == 0xFF)
            return (true, "image/jpeg", ".jpg", null);

        // PNG: 89 50 4E 47 0D 0A 1A 0A
        if (data[0] == 0x89 && data[1] == 0x50 && data[2] == 0x4E && data[3] == 0x47 &&
            data[4] == 0x0D && data[5] == 0x0A && data[6] == 0x1A && data[7] == 0x0A)
            return (true, "image/png", ".png", null);

        // WebP: RIFF .... WEBP
        if (data[0] == 0x52 && data[1] == 0x49 && data[2] == 0x46 && data[3] == 0x46 &&
            data[8] == 0x57 && data[9] == 0x45 && data[10] == 0x42 && data[11] == 0x50)
            return (true, "image/webp", ".webp", null);

        return (false, "", "", "Firma binaria no válida. Solo se permiten imágenes JPEG, PNG o WebP.");
    }
}
