using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using Microsoft.Extensions.Logging.Abstractions;

namespace NutClient.Tests;

public class TlsTests
{
    [Fact]
    public async Task RequireTlsNeverSendsCredentialsOnRefusal()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var config = System.Text.Json.JsonSerializer.Deserialize<Config>(
            """{"NutServer":{"RequireTls":true,"Username":"monitor","Password":"private"}}""")!;
        config.NutServer.Host = "127.0.0.1";
        config.NutServer.Port = ((IPEndPoint)listener.LocalEndpoint).Port;
        config.Monitoring.LogFile = Path.GetTempFileName();
        config.Monitoring.StatusFile = Path.GetTempFileName();
        config.Monitoring.ShutdownCommand = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
        using var service = new NutMonitorService(NullLogger<NutMonitorService>.Instance, config);
        try
        {
            await service.StartAsync(deadline.Token);
            using var peer = await listener.AcceptTcpClientAsync(deadline.Token);
            using var stream = peer.GetStream();
            using var reader = new StreamReader(stream);
            Assert.Equal("STARTTLS", await reader.ReadLineAsync(deadline.Token));
            await stream.WriteAsync("ERR FEATURE-NOT-SUPPORTED\n"u8.ToArray(), deadline.Token);
            Assert.Null(await reader.ReadLineAsync(deadline.Token));
        }
        finally
        {
            await service.StopAsync(default);
            File.Delete(config.Monitoring.LogFile);
            File.Delete(config.Monitoring.StatusFile);
        }
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task VerifyPeerBeforeAuthentication(bool trusted, bool correctName)
    {
        using var key = RSA.Create(2048);
        var request = new CertificateRequest("CN=localhost", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        var names = new SubjectAlternativeNameBuilder();
        names.AddIpAddress(correctName ? IPAddress.Loopback : IPAddress.IPv6Loopback);
        request.CertificateExtensions.Add(names.Build());
        using var generated = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1));
        // Schannel requires a key handle backed by a user key container.
        using var cert = new X509Certificate2(generated.Export(X509ContentType.Pfx));
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var ct = timeout.Token;
        using var client = new NutConnection("127.0.0.1", ((IPEndPoint)listener.LocalEndpoint).Port,
            "monitor", "test", requireTls: true);
        if (trusted)
            client.ChainPolicy = new X509ChainPolicy
            {
                TrustMode = X509ChainTrustMode.CustomRootTrust,
                CustomTrustStore = { cert },
                RevocationMode = X509RevocationMode.NoCheck
            };

        var connecting = client.ConnectAsync(ct);
        using var peer = await listener.AcceptTcpClientAsync(ct);
        var stream = peer.GetStream();
        using var reader = new StreamReader(stream, leaveOpen: true);
        Assert.Equal("STARTTLS", await reader.ReadLineAsync(ct));
        await stream.WriteAsync("OK STARTTLS\n"u8.ToArray(), ct);
        using var secure = new SslStream(stream);
        var handshake = secure.AuthenticateAsServerAsync(new SslServerAuthenticationOptions { ServerCertificate = cert }, ct);
        if (!trusted || !correctName)
        {
            var failure = await Assert.ThrowsAsync<NutException>(() => connecting);
            Assert.IsType<System.Security.Authentication.AuthenticationException>(failure.InnerException);
            Assert.False(client.IsConnected);
            try { await handshake; }
            catch (System.Security.Authentication.AuthenticationException) { }
            catch (IOException) { }
            return;
        }
        await handshake;
        using var encrypted = new StreamReader(secure);
        foreach (var expected in new[] { "USERNAME monitor", "PASSWORD test", "LOGIN ups1" })
        {
            Assert.Equal(expected, await encrypted.ReadLineAsync(ct));
            await secure.WriteAsync("OK\n"u8.ToArray(), ct);
            if (expected == "PASSWORD test")
            {
                await connecting;
                connecting = client.LoginAsync("ups1", ct);
            }
        }
        await connecting;
        Assert.True(client.IsConnected);
    }
}
