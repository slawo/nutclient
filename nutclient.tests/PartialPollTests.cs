using Microsoft.Extensions.Logging.Abstractions;
using System.Text.Json;

namespace NutClient.Tests;

public class PartialPollTests
{
    [Theory]
    [InlineData("OB")]
    [InlineData("OL")]
    [InlineData("OB LB")]
    [InlineData("FSD")]
    [InlineData("FSD", false)]
    [InlineData("OB LB", false)]
    public async Task OptionalMeasurementsPreservePowerReport(string status, bool failed = true)
    {
        await using var server = new MockNutServer { OptionalError = failed ? "ERR DATA-STALE" : null };
        server.Variables["ups.status"] = status;
        var config = new Config();
        config.NutServer.Host = server.Host;
        config.NutServer.Port = server.Port;
        var cfg = config.Monitoring;
        cfg.LogFile = Path.GetTempFileName();
        cfg.StatusFile = Path.GetTempFileName();
        cfg.ShutdownCommand = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
        using var service = new NutMonitorService(NullLogger<NutMonitorService>.Instance, config);
        try
        {
            await service.StartAsync(default);
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            while (new FileInfo(cfg.StatusFile).Length == 0) await Task.Delay(20, timeout.Token);
            var snapshot = JsonSerializer.Deserialize<StatusSnapshot>(File.ReadAllText(cfg.StatusFile))!;
            Assert.Equal(status, snapshot.CurrentStatus);
            Assert.NotNull(snapshot.LastPoll);
            Assert.Equal(0, snapshot.ConsecutiveFailures);
            if (status is "OB LB" or "FSD")
            {
                Assert.Equal("Shutting Down", snapshot.State);
                if (!failed)
                {
                    Assert.Equal(100, snapshot.BatteryCharge);
                    Assert.Equal(3600, snapshot.BatteryRuntime);
                }
            }
        }
        finally
        {
            await service.StopAsync(default);
            File.Delete(cfg.LogFile);
            File.Delete(cfg.StatusFile);
        }
    }
}
