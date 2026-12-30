using Formio.Application.Comunes.Interfaces;
using SkiaSharp;

namespace Formio.Infrastructure.Almacenamiento;

/// <summary>
/// Imágenes de ejercicios con SkiaSharp (MIT): valida el formato por contenido, respeta la orientación EXIF, achica a
/// 800 px de lado mayor y guarda en JPEG calidad 85 (sin metadatos).
/// </summary>
public sealed class ProcesadorImagenes : IProcesadorImagenes
{
    public const int LadoMaximo = 800;
    public const int Calidad = 85;

    private static readonly SKEncodedImageFormat[] Admitidos = [SKEncodedImageFormat.Jpeg, SKEncodedImageFormat.Png, SKEncodedImageFormat.Webp];

    public async Task<byte[]?> NormalizarAsync(Stream contenido, CancellationToken ct)
    {
        using var copia = new MemoryStream();
        await contenido.CopyToAsync(copia, ct);
        copia.Position = 0;
        return Normalizar(copia.ToArray());
    }

    public static byte[]? Normalizar(byte[] bytes)
    {
        using var datos = SKData.CreateCopy(bytes);
        using var codec = SKCodec.Create(datos);
        if (codec is null || !Admitidos.Contains(codec.EncodedFormat))
        {
            return null;
        }

        using var original = SKBitmap.Decode(codec);
        if (original is null || original.Width == 0 || original.Height == 0)
        {
            return null;
        }

        using var orientada = Orientar(original, codec.EncodedOrigin);
        var escala = Math.Min(1d, (double)LadoMaximo / Math.Max(orientada.Width, orientada.Height));
        var ancho = Math.Max(1, (int)Math.Round(orientada.Width * escala));
        var alto = Math.Max(1, (int)Math.Round(orientada.Height * escala));

        using var lienzo = new SKBitmap(new SKImageInfo(ancho, alto, SKColorType.Rgba8888, SKAlphaType.Premul));
        using (var canvas = new SKCanvas(lienzo))
        {
            // JPEG no tiene transparencia: el fondo de un PNG o WebP transparente queda blanco.
            canvas.Clear(SKColors.White);
            using var imagen = SKImage.FromBitmap(orientada);
            canvas.DrawImage(imagen, new SKRect(0, 0, ancho, alto), new SKSamplingOptions(SKCubicResampler.Mitchell));
        }

        using var final = SKImage.FromBitmap(lienzo);
        using var jpeg = final.Encode(SKEncodedImageFormat.Jpeg, Calidad);
        return jpeg?.ToArray();
    }

    /// <summary>Aplica la orientación EXIF: el resultado queda "derecho" (TopLeft).</summary>
    private static SKBitmap Orientar(SKBitmap origen, SKEncodedOrigin orientacion)
    {
        float w = origen.Width, h = origen.Height;
        // x' = ScaleX·x + SkewX·y + TransX ; y' = SkewY·x + ScaleY·y + TransY
        var matriz = orientacion switch
        {
            SKEncodedOrigin.TopRight => Matriz(-1, 0, w, 0, 1, 0),
            SKEncodedOrigin.BottomRight => Matriz(-1, 0, w, 0, -1, h),
            SKEncodedOrigin.BottomLeft => Matriz(1, 0, 0, 0, -1, h),
            SKEncodedOrigin.LeftTop => Matriz(0, 1, 0, 1, 0, 0),
            SKEncodedOrigin.RightTop => Matriz(0, -1, h, 1, 0, 0),
            SKEncodedOrigin.RightBottom => Matriz(0, -1, h, -1, 0, w),
            SKEncodedOrigin.LeftBottom => Matriz(0, 1, 0, -1, 0, w),
            _ => SKMatrix.Identity
        };

        var rota = orientacion is SKEncodedOrigin.LeftTop or SKEncodedOrigin.RightTop or SKEncodedOrigin.RightBottom or SKEncodedOrigin.LeftBottom;
        var destino = new SKBitmap(rota ? origen.Height : origen.Width, rota ? origen.Width : origen.Height, origen.ColorType, origen.AlphaType);
        using var canvas = new SKCanvas(destino);
        canvas.SetMatrix(matriz);
        using var imagen = SKImage.FromBitmap(origen);
        canvas.DrawImage(imagen, 0, 0, new SKSamplingOptions(SKFilterMode.Linear));
        return destino;
    }

    private static SKMatrix Matriz(float scaleX, float skewX, float transX, float skewY, float scaleY, float transY) => new()
    {
        ScaleX = scaleX, SkewX = skewX, TransX = transX, SkewY = skewY, ScaleY = scaleY, TransY = transY, Persp2 = 1
    };
}
