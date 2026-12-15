using Formio.Application.Comunes.Interfaces;
using Minio;
using Minio.DataModel.Args;
using Minio.Exceptions;

namespace Formio.Infrastructure.Almacenamiento;

public sealed class OpcionesMinio
{
    public const string Seccion = "Minio";

    public string? Endpoint { get; set; }

    public string? AccessKey { get; set; }

    public string? SecretKey { get; set; }

    public string Bucket { get; set; } = "formio-ejercicios";

    public bool UsarSsl { get; set; }

    public string UrlPublica { get; set; } = "https://formio.canchayasoft.com/media";

    public bool EstaConfigurado =>
        !string.IsNullOrWhiteSpace(Endpoint) && !string.IsNullOrWhiteSpace(AccessKey) && !string.IsNullOrWhiteSpace(SecretKey);

    public string? Url(string? clave) => string.IsNullOrWhiteSpace(clave) ? null : $"{UrlPublica.TrimEnd('/')}/{clave}";
}

public sealed class AlmacenMinio(IMinioClient cliente, OpcionesMinio opciones) : IAlmacenObjetos
{
    public bool EstaConfigurado => true;

    public async Task PrepararBucketPublicoAsync(CancellationToken ct)
    {
        var existe = await cliente.BucketExistsAsync(new BucketExistsArgs().WithBucket(opciones.Bucket), ct);
        if (!existe)
        {
            await cliente.MakeBucketAsync(new MakeBucketArgs().WithBucket(opciones.Bucket), ct);
        }

        var politica = $$"""
            {
              "Version": "2012-10-17",
              "Statement": [
                {
                  "Effect": "Allow",
                  "Principal": { "AWS": ["*"] },
                  "Action": ["s3:GetObject"],
                  "Resource": ["arn:aws:s3:::{{opciones.Bucket}}/*"]
                }
              ]
            }
            """;
        await cliente.SetPolicyAsync(new SetPolicyArgs().WithBucket(opciones.Bucket).WithPolicy(politica), ct);
    }

    public async Task SubirAsync(string clave, Stream contenido, string contentType, CancellationToken ct)
    {
        var buffer = contenido;
        if (!contenido.CanSeek)
        {
            buffer = new MemoryStream();
            await contenido.CopyToAsync(buffer, ct);
        }

        buffer.Position = 0;
        await cliente.PutObjectAsync(new PutObjectArgs()
            .WithBucket(opciones.Bucket)
            .WithObject(clave)
            .WithStreamData(buffer)
            .WithObjectSize(buffer.Length)
            .WithContentType(contentType), ct);

        if (!ReferenceEquals(buffer, contenido))
        {
            await buffer.DisposeAsync();
        }
    }

    public async Task<bool> ExisteAsync(string clave, CancellationToken ct)
    {
        try
        {
            await cliente.StatObjectAsync(new StatObjectArgs().WithBucket(opciones.Bucket).WithObject(clave), ct);
            return true;
        }
        catch (ObjectNotFoundException)
        {
            return false;
        }
    }

    public string? UrlPublica(string? clave) => opciones.Url(clave);
}

public sealed class AlmacenNoConfigurado(OpcionesMinio opciones) : IAlmacenObjetos
{
    public bool EstaConfigurado => false;

    public Task PrepararBucketPublicoAsync(CancellationToken ct) => throw NoConfigurado();

    public Task SubirAsync(string clave, Stream contenido, string contentType, CancellationToken ct) => throw NoConfigurado();

    public Task<bool> ExisteAsync(string clave, CancellationToken ct) => throw NoConfigurado();

    public string? UrlPublica(string? clave) => opciones.Url(clave);

    private static InvalidOperationException NoConfigurado() => new("MinIO no está configurado.");
}
