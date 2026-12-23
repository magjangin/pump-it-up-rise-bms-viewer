using System.Security.Cryptography;
using System.Text;

namespace PiuRiseBmsViewer.Services;

public static class PiuRiseCrypto
{
    private static readonly byte[] Salt = BitConverter.GetBytes(7154828076139744524L);
    private const string Password = "qoffbzleheocnd654.krerkxdmsrjsjgdjtj";
    private static readonly byte[] Key;
    private static readonly byte[] Iv;

    static PiuRiseCrypto()
    {
        byte[] derived = Rfc2898DeriveBytes.Pbkdf2(
            Encoding.UTF8.GetBytes(Password),
            Salt,
            1000,
            HashAlgorithmName.SHA1,
            48);
        Key = derived[..32];
        Iv = derived[32..48];
    }

    public static string GetHashStr(string prefix, string originStr)
    {
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(prefix + originStr));
        return Convert.ToHexString(hash);
    }

    public static byte[] DecryptFile(string path) => Decrypt(File.ReadAllBytes(path));

    public static byte[] Decrypt(byte[] encrypted)
    {
        using var aes = Aes.Create();
        aes.KeySize = 256;
        aes.BlockSize = 128;
        aes.Mode = CipherMode.CBC;
        aes.Padding = PaddingMode.PKCS7;
        aes.Key = Key;
        aes.IV = Iv;
        using var dec = aes.CreateDecryptor();
        return dec.TransformFinalBlock(encrypted, 0, encrypted.Length);
    }
}
