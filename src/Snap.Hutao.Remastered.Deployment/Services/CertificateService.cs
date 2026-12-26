using System;
using System.IO;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace Snap.Hutao.Remastered.Deployment.Services
{
    public sealed class CertificateService
    {
        private const string RootName = "Dakang233-Root-CA.cer";
        private const string RootSha256 = "94135C0CF2716E9F7371C9CAFCF9DE242E1267B293E25F58AB6C28F8787A900D";
        private const string IssuerName = "Dakang233-Code-Signing-Issuing-CA-01.cer";
        private const string IssuerSha256 = "DC371CB0C004AE8C0D254B900B3E4DFEBF4E5830A4F048ACB5BA97EBB38B7820";

        public bool IsCertificateInstalled()
        {
            using X509Store root = new(StoreName.Root, StoreLocation.LocalMachine);
            using X509Store issuer = new(StoreName.CertificateAuthority, StoreLocation.LocalMachine);
            root.Open(OpenFlags.ReadOnly);
            issuer.Open(OpenFlags.ReadOnly);
            return Contains(root, RootSha256) && Contains(issuer, IssuerSha256);
        }

        public void InstallCertificate()
        {
            using X509Certificate2 root = LoadCertificate(RootName, RootSha256);
            using X509Certificate2 issuer = LoadCertificate(IssuerName, IssuerSha256);
            AddIfMissing(issuer, StoreName.CertificateAuthority, IssuerSha256);
            AddIfMissing(root, StoreName.Root, RootSha256);
            if (!IsCertificateInstalled())
            {
                throw new CryptographicException(InstallerText.TrustMissing);
            }
        }

        private static X509Certificate2 LoadCertificate(string name, string fingerprint)
        {
            using Stream resource = typeof(CertificateService).Assembly.GetManifestResourceStream(name)
                ?? throw new InvalidOperationException(InstallerText.CertificateMissing);
            using MemoryStream buffer = new();
            resource.CopyTo(buffer);
            byte[] encoded = buffer.ToArray();
            if (!string.Equals(Convert.ToHexString(SHA256.HashData(encoded)), fingerprint, StringComparison.Ordinal))
            {
                throw new CryptographicException(InstallerText.FingerprintMismatch);
            }

            return X509CertificateLoader.LoadCertificate(encoded);
        }

        private static void AddIfMissing(X509Certificate2 certificate, StoreName storeName, string fingerprint)
        {
            using X509Store store = new(storeName, StoreLocation.LocalMachine);
            store.Open(OpenFlags.ReadWrite);
            if (!Contains(store, fingerprint))
            {
                store.Add(certificate);
            }
        }

        private static bool Contains(X509Store store, string fingerprint)
        {
            foreach (X509Certificate2 certificate in store.Certificates)
            {
                using (certificate)
                {
                    if (string.Equals(certificate.GetCertHashString(HashAlgorithmName.SHA256), fingerprint, StringComparison.Ordinal))
                    {
                        return true;
                    }
                }
            }

            return false;
        }
    }
}
