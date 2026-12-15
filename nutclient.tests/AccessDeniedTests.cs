using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;

namespace NutClient.Tests;

public class AccessDeniedTests
{
    private sealed class Lifetime : IHostApplicationLifetime
    {
        public bool Stopped { get; private set; }
        public void StopApplication() => Stopped = true;
        public CancellationToken ApplicationStarted => default;
        public CancellationToken ApplicationStopped => default;
        public CancellationToken ApplicationStopping => default;
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task PublishesDeniedStatusBeforeOptionalExit(bool exit)
    {
        await using var server = new MockNutServer { AuthErrorResponse = "ERR ACCESS-DENIED" };
        var config = new Config();
        config.NutServer.Host = server.Host;
        config.NutServer.Port = server.Port;
        config.Monitoring.ExitOnAccessDenied = exit;
        config.Monitoring.ShutdownCommand = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
        config.Monitoring.StatusFile = Path.GetTempFileName();
        config.Monitoring.LogFile = Path.GetTempFileName();
        var lifetime = new Lifetime();
        using var service = new NutMonitorService(NullLogger<NutMonitorService>.Instance, config, lifetime);
        try
        {
            await service.StartAsync(default);
            await service.ExecuteTask!.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.Equal(exit ? 1 : 0, service.ExitCode);
            Assert.Equal(exit, lifetime.Stopped);
            Assert.Contains("Access Denied", File.ReadAllText(config.Monitoring.StatusFile));
        }
        finally
        {
            File.Delete(config.Monitoring.StatusFile);
            File.Delete(config.Monitoring.LogFile);
        }
    }
}
