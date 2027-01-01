using System.Security.Cryptography;
using System.Text;

namespace Architect;

/// <summary>
/// Der Bungie-API-Schlüssel. Er wird beim Bauen verschlüsselt (Architect.csproj) und steht so nirgends lesbar in den
/// Dateien. Die App muss ihn aber selbst entschlüsseln können, deshalb hält das niemanden auf, der gezielt danach sucht.
/// </summary>
public static class ApiKey
{
    private const int SaltSize = 32, VectorSize = 16;

    /// <summary>Leer, wenn die App ohne Schlüssel gebaut wurde.</summary>
    public static string Read()
    {
        using var stream = typeof(ApiKey).Assembly.GetManifestResourceStream("daten");
        if (stream == null) return "";
        var data = new byte[stream.Length];
        stream.ReadExactly(data);

        using var aes = Aes.Create();
        aes.Key = SHA256.HashData([.. data[..SaltSize], .. Encoding.UTF8.GetBytes("Architect")]); // wie in Architect.csproj
        return Encoding.UTF8.GetString(aes.DecryptCbc(data[(SaltSize + VectorSize)..], data[SaltSize..(SaltSize + VectorSize)]));
    }
}
