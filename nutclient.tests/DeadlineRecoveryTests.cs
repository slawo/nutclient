using Microsoft.Extensions.Logging.Abstractions;

namespace NutClient.Tests;

public class DeadlineRecoveryTests
{
    [Theory]
    [InlineData(1, "On Battery")]
    [InlineData(2, "Online")]
    public async Task StalledTelemetryPreservesPowerReport(int stalledPoll, string expected)
    {
        await using var server = new MockNutServer();
        int polls = 0;
        server.BeforeVariable = async variable =>
        {
            if (variable == "ups.status")
                server.Variables[variable] = ++polls == 1 ? "OB" : "OL";
            if (variable == "battery.charge" && polls == stalledPoll)
                await Task.Delay(6000);
        };
        var cfg = new Config();
        cfg.NutServer.Host = server.Host;
        cfg.NutServer.Port = server.Port;
        cfg.Monitoring = new()
        {
            LogFile = Path.GetTempFileName(), StatusFile = Path.GetTempFileName(),
            PollIntervalSeconds = 1, DeadTimeSeconds = 2, EnforceDeadTimeDeadline = true,
            ShutdownCommand = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString())
        };
        using var service = new NutMonitorService(NullLogger<NutMonitorService>.Instance, cfg);
        try
        {
            await service.StartAsync(default);
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(4));
            while (true)
            {
                var json = await File.ReadAllTextAsync(cfg.Monitoring.StatusFile, timeout.Token);
                Assert.DoesNotContain("dead_time", json);
                if (json.Contains(expected)) break;
                await Task.Delay(50, timeout.Token);
            }
        }
        finally
        {
            await service.StopAsync(default);
            File.Delete(cfg.Monitoring.LogFile);
            File.Delete(cfg.Monitoring.StatusFile);
        }
    }
}
