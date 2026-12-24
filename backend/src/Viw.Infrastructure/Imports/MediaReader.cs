using Amazon.Runtime;
using Amazon.S3;
using Amazon.S3.Model;
using Microsoft.Extensions.Options;

namespace Viw.Infrastructure.Imports;

/// <summary>Lê arquivos locais ou assina a leitura direta de objetos privados do R2.</summary>
public sealed class MediaReader(IOptions<MediaOptions> options) : IDisposable
{
    private readonly AmazonS3Client? client = options.Value.Driver == "R2"
        ? new AmazonS3Client(new BasicAWSCredentials(options.Value.AccessKeyId, options.Value.SecretAccessKey),
            new AmazonS3Config { ServiceURL = options.Value.R2Endpoint, ForcePathStyle = true, AuthenticationRegion = "auto" })
        : null;

    public string Sign(string key)
    {
        if (client is null) throw new InvalidOperationException("R2 não configurado.");
        if (string.IsNullOrWhiteSpace(key) || key is "." or ".." || key.Contains('/') || key.Contains('\\'))
            throw new ArgumentException("Chave de arquivo inválida.", nameof(key));
        return client.GetPreSignedURL(new GetPreSignedUrlRequest {
            BucketName = options.Value.Bucket, Key = "media/" + key, Verb = HttpVerb.GET,
            Expires = DateTime.UtcNow.AddHours(2)
        });
    }

    public void Dispose() => client?.Dispose();

    public async Task<byte[]?> ReadAsync(string key, CancellationToken ct)
    {
        if (Path.GetFileName(key) != key) return null;
        var settings = options.Value;
        if (settings.Driver != "Local") throw new InvalidOperationException("Leitura local desabilitada.");
        var path = Path.Combine(Path.GetFullPath(settings.LocalPath), key);
        if (!File.Exists(path) || new FileInfo(path).Length > settings.MaxBytes) return null;
        return await File.ReadAllBytesAsync(path, ct);
    }
}
