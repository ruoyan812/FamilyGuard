namespace FamilyGuard.Application.Abstractions;

public sealed record IssuedCertificate(string CertificatePem, string CaCertificatePem, string Serial, string Sha256Fingerprint, DateTimeOffset ExpiresAt);

/// <summary>为设备签发 X.509 证书（V1 私有 CA）。</summary>
public interface IDeviceCertificateService
{
    IssuedCertificate Issue(string deviceId, string csrPem, DateTimeOffset expiresAt);
}
