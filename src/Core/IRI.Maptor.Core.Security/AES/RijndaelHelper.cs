using System;
using System.IO;
using System.Security.Cryptography;

namespace IRI.Maptor.Core.Security;

/// <summary>
/// AES-CBC (PKCS7) encryption of UTF-8 text with an explicit key and IV, returned as base64.
/// The name is kept from the RijndaelManaged days: Rijndael with a 128-bit block is AES, so text
/// encrypted by the old implementation decrypts here and the other way round.
/// </summary>
public static class RijndaelHelper
{
    public static string AesEncrypt(string value, byte[] key, byte[] iv)
    {
        using (var aes = Aes.Create())
        using (var encryptor = aes.CreateEncryptor(key, iv))
        {
            var original = System.Text.Encoding.UTF8.GetBytes(value);

            return Convert.ToBase64String(Transform(original, encryptor));
        }
    }

    public static string AesDecrypt(string base64String, byte[] key, byte[] iv)
    {
        using (var aes = Aes.Create())
        using (var decryptor = aes.CreateDecryptor(key, iv))
        {
            var original = Convert.FromBase64String(base64String);

            return System.Text.Encoding.UTF8.GetString(Transform(original, decryptor));
        }
    }

    private static byte[] Transform(byte[] buffer, ICryptoTransform transform)
    {
        MemoryStream stream = new MemoryStream();

        using (CryptoStream cs = new CryptoStream(stream, transform, CryptoStreamMode.Write))
        {
            cs.Write(buffer, 0, buffer.Length);
        }

        return stream.ToArray();
    }
}
