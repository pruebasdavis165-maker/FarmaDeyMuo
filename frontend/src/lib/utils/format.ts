export function formatMoney(amount: number, symbol = "C$"): string {
  return `${symbol} ${Number(amount || 0).toLocaleString("es-NI", {
    minimumFractionDigits: 2,
    maximumFractionDigits: 2,
  })}`;
}

export function formatDateTime(iso: string): string {
  if (!iso) return "-";
  const d = new Date(iso);
  return d.toLocaleString("es-NI", {
    day: "2-digit",
    month: "2-digit",
    year: "numeric",
    hour: "2-digit",
    minute: "2-digit",
  });
}

export function formatDateOnly(dateStr: string | null | undefined): string {
  if (!dateStr) return "-";
  const parts = dateStr.split("-");
  if (parts.length !== 3) return dateStr;
  return `${parts[2]}/${parts[1]}/${parts[0]}`;
}

/**
 * RF-06: Comprime una foto capturada desde la cámara móvil en el navegador a WebP/JPEG < 200 KB
 * antes de enviarla al backend para ahorrar ancho de banda y almacenamiento.
 */
export async function compressInvoiceImage(
  file: File,
  maxSizeKb = 195
): Promise<{ file: File; originalKb: number; compressedKb: number }> {
  const originalKb = Math.round(file.size / 1024);

  const imageBitmap = await createImageBitmap(file);
  const maxDimension = 1600;
  let { width, height } = imageBitmap;

  if (width > maxDimension || height > maxDimension) {
    const ratio = Math.min(maxDimension / width, maxDimension / height);
    width = Math.round(width * ratio);
    height = Math.round(height * ratio);
  }

  const canvas = document.createElement("canvas");
  canvas.width = width;
  canvas.height = height;
  const ctx = canvas.getContext("2d");
  if (!ctx) throw new Error("No se pudo inicializar el compresor de imágenes.");

  ctx.drawImage(imageBitmap, 0, 0, width, height);
  imageBitmap.close();

  const targetBytes = maxSizeKb * 1024;
  let mimeType = "image/webp";
  let quality = 0.82;
  let blob: Blob | null = null;

  const toBlob = (type: string, q: number) =>
    new Promise<Blob | null>((resolve) => canvas.toBlob(resolve, type, q));

  blob = await toBlob(mimeType, quality);
  if (!blob || blob.type !== "image/webp") {
    mimeType = "image/jpeg";
    blob = await toBlob(mimeType, quality);
  }

  // Reducir calidad progresivamente si supera 200 KB
  while (blob && blob.size > targetBytes && quality > 0.35) {
    quality -= 0.1;
    blob = await toBlob(mimeType, quality);
  }

  // Si aún excede, reducir resolución
  if (blob && blob.size > targetBytes) {
    const scale = 0.72;
    canvas.width = Math.round(width * scale);
    canvas.height = Math.round(height * scale);
    const ctx2 = canvas.getContext("2d");
    if (ctx2) {
      const bmp2 = await createImageBitmap(file);
      ctx2.drawImage(bmp2, 0, 0, canvas.width, canvas.height);
      bmp2.close();
      blob = await toBlob(mimeType, 0.55);
    }
  }

  if (!blob) throw new Error("No se pudo comprimir la imagen.");

  const ext = mimeType === "image/webp" ? ".webp" : ".jpg";
  const compressedFile = new File([blob], `factura_${Date.now()}${ext}`, { type: mimeType });
  return {
    file: compressedFile,
    originalKb,
    compressedKb: Math.max(1, Math.round(compressedFile.size / 1024)),
  };
}
