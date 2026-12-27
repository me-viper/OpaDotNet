using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

using Microsoft.IdentityModel.Tokens;

namespace OpaDotNet.Wasm.Internal;

internal static class SecurityKeyHelpers
{
    public static bool TryReadPemKey(string pem, out SecurityKey? result)
    {
        result = null;

        if (pem.Contains("-----BEGIN CERTIFICATE"))
        {
#pragma warning disable CA2000
            var cert = X509Certificate2.CreateFromPem(pem);
#pragma warning restore CA2000

            SecurityKey k;

            if (cert.GetECDsaPublicKey() != null)
                k = new ECDsaSecurityKey(cert.GetECDsaPublicKey());
            else if (cert.GetRSAPublicKey() != null)
                k = new RsaSecurityKey(cert.GetRSAPublicKey());
            else
                k = new X509SecurityKey(cert);

            EnsureValidPemBlockEnd(pem);

            result = k;

            return true;
        }

        if (pem.Contains("-----BEGIN"))
        {
            result = ReadKey(pem);

            EnsureValidPemBlockEnd(pem);

            return true;
        }

        return false;

        static SecurityKey ReadKey(string s)
        {
            try
            {
                using var rsa = RSA.Create();
                rsa.ImportFromPem(s);

                return new RsaSecurityKey(rsa.ExportParameters(false));
            }
            catch (Exception ex) when (ex is CryptographicException or ArgumentException)
            {
                // PEM label doesn't tell the type of the key.
#pragma warning disable CA2000
                var ecdsa = ECDsa.Create();
#pragma warning restore CA2000

                try
                {
                    ecdsa.ImportFromPem(s);
                    return new ECDsaSecurityKey(ecdsa);
                }
                catch
                {
                    ecdsa.Dispose();
                    throw;
                }
            }
        }

        void EnsureValidPemBlockEnd(string s)
        {
            // For compatibility purposes only.
            // Although we were able to parse PEM, OPA expects to return an error if there is extra data besides PEM block.
            for (var i = s.Length - 1; i > 0; i--)
            {
                if (char.IsControl(s[i]))
                    continue;

                if (s[i] == '-')
                    break;

                throw new FormatException("Extra data after a PEM certificate block");
            }
        }
    }
}