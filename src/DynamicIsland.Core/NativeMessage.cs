using System.Buffers.Binary;
using System.Text;

namespace DynamicIsland.Core;

/// <summary>
/// Formato das mensagens nativas do Chrome e do Edge: 4 bytes com o tamanho e o JSON em UTF-8.
/// </summary>
public static class NativeMessage
{
    public const int MaxBytes = 64 * 1024;

    /// <returns>O JSON, ou nulo quando o navegador fecha a conexão.</returns>
    /// <exception cref="InvalidDataException">O tamanho anunciado é inválido.</exception>
    public static async Task<string?> ReadAsync(Stream stream, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(stream);

        var header = new byte[sizeof(int)];
        if (await stream.ReadAtLeastAsync(header, header.Length, throwOnEndOfStream: false, cancellationToken) < header.Length)
        {
            return null;
        }

        var length = BinaryPrimitives.ReadInt32LittleEndian(header);
        if (length is <= 0 or > MaxBytes)
        {
            throw new InvalidDataException($"Mensagem do navegador com tamanho inválido: {length}.");
        }

        var body = new byte[length];
        return await stream.ReadAtLeastAsync(body, length, throwOnEndOfStream: false, cancellationToken) == length
            ? Encoding.UTF8.GetString(body)
            : null;
    }

    public static async Task WriteAsync(Stream stream, string json, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(stream);

        var body = Encoding.UTF8.GetBytes(json);
        var message = new byte[sizeof(int) + body.Length];
        BinaryPrimitives.WriteInt32LittleEndian(message, body.Length);
        body.CopyTo(message, sizeof(int));
        await stream.WriteAsync(message, cancellationToken);
        await stream.FlushAsync(cancellationToken);
    }
}
