using Microsoft.AspNetCore.Components.Forms;

namespace COCOBOLOERPNEW.Services;

/// <summary>
/// قاعدة الصور الموحدة: المخزن لا يتجاوز 5MB وأطول ضلع 2560px.
/// الصورة الأكبر تُصغّر وتُضغط تلقائيًا بدل رفضها، والأصغر تُقبل كما هي.
/// </summary>
public static class ImageUploadHelper
{
    public const long MaxStoredBytes = 5 * 1024 * 1024;
    public const long MaxSourceBytes = 100 * 1024 * 1024;
    public const int MaxEdge = 2560;

    public sealed record Result(byte[] Bytes, string Extension, string MimeType, string FileName);

    public static bool IsImage(string? name, string? contentType = null)
    {
        var ext = Path.GetExtension(name ?? "").ToLowerInvariant();
        return ext is ".jpg" or ".jpeg" or ".png" or ".webp" or ".gif" or ".bmp"
            || (contentType ?? "").StartsWith("image/", StringComparison.OrdinalIgnoreCase);
    }

    public static async Task<Result?> ReadAsync(IBrowserFile file, long maxStoredBytes = MaxStoredBytes)
    {
        if (file == null || file.Size <= 0 || file.Size > MaxSourceBytes) return null;
        var ext = Path.GetExtension(file.Name ?? "").ToLowerInvariant();
        var mime = (file.ContentType ?? "").ToLowerInvariant();
        if (mime is not ("image/jpeg" or "image/png" or "image/webp" or "image/gif" or "image/bmp"))
            mime = ext switch
            {
                ".jpg" or ".jpeg" => "image/jpeg",
                ".png" => "image/png",
                ".webp" => "image/webp",
                ".gif" => "image/gif",
                ".bmp" => "image/bmp",
                _ => mime
            };
        if (!IsImage(file.Name, mime)) return null;

        if (file.Size <= maxStoredBytes)
        {
            using var stream = file.OpenReadStream(maxStoredBytes);
            using var memory = new MemoryStream();
            await stream.CopyToAsync(memory);
            var bytes = memory.ToArray();
            var (w, h) = Dimensions(bytes);
            if (Math.Max(w, h) <= MaxEdge)
                return new Result(bytes, string.IsNullOrEmpty(ext) ? ".jpg" : ext, mime, file.Name ?? "image.jpg");
        }

        foreach (var edge in new[] { 2560, 1920, 1600, 1280, 1024, 800 })
        {
            try
            {
                var resized = await file.RequestImageFileAsync("image/jpeg", edge, edge);
                if (resized.Size > maxStoredBytes) continue;
                using var stream = resized.OpenReadStream(maxStoredBytes);
                using var memory = new MemoryStream();
                await stream.CopyToAsync(memory);
                if (memory.Length == 0 || memory.Length > maxStoredBytes) continue;
                var name = Path.ChangeExtension(file.Name ?? "image.jpg", ".jpg");
                return new Result(memory.ToArray(), ".jpg", "image/jpeg", name);
            }
            catch { /* جرّب مقاسًا أصغر */ }
        }
        return null;
    }

    private static (int Width, int Height) Dimensions(byte[] b)
    {
        try
        {
            if (b.Length >= 24 && b[0] == 0x89 && b[1] == 0x50)
                return ((b[16] << 24) | (b[17] << 16) | (b[18] << 8) | b[19],
                        (b[20] << 24) | (b[21] << 16) | (b[22] << 8) | b[23]);
            if (b.Length >= 30 && System.Text.Encoding.ASCII.GetString(b, 0, 4) == "RIFF"
                && System.Text.Encoding.ASCII.GetString(b, 12, 4) == "VP8X")
                return (1 + b[24] + (b[25] << 8) + (b[26] << 16),
                        1 + b[27] + (b[28] << 8) + (b[29] << 16));
            for (var i = 2; i + 9 < b.Length;)
            {
                if (b[i] != 0xFF) { i++; continue; }
                var marker = b[i + 1];
                if (marker is >= 0xC0 and <= 0xCF and not 0xC4 and not 0xC8 and not 0xCC)
                    return ((b[i + 7] << 8) | b[i + 8], (b[i + 5] << 8) | b[i + 6]);
                if (i + 3 >= b.Length) break;
                i += 2 + ((b[i + 2] << 8) | b[i + 3]);
            }
        }
        catch { }
        return (0, 0);
    }
}
