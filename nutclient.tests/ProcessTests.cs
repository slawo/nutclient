using Microsoft.Extensions.Logging.Abstractions;

namespace NutClient.Tests;

public class ProcessTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task DrainsStderrAndBoundsHungHooks(bool hang)
    {
        var config = new Config();
        config.Monitoring.LogFile = Path.GetTempFileName();
        try
        {
            var service = new NutMonitorService(NullLogger<NutMonitorService>.Instance, config);
            var windows = OperatingSystem.IsWindows();
            var args = windows
                ? (hang ? "/c ping -n 20 127.0.0.1" : "/c for /L %i in (1,1,10000) do @echo stderr 1>&2")
                : (hang ? "-c \"sleep 20\"" : "-c \"yes stderr | head -10000 >&2\"");
            var ok = await service.RunProcessAsync(windows ? "cmd.exe" : "/bin/sh", args,
                "Test", hang ? 300 : 10000).WaitAsync(TimeSpan.FromSeconds(12));
            Assert.Equal(!hang, ok);
            Assert.True(new FileInfo(config.Monitoring.LogFile).Length < 1024);
            Assert.DoesNotContain("stderr", File.ReadAllText(config.Monitoring.LogFile));
            if (hang) Assert.Contains("timed out", File.ReadAllText(config.Monitoring.LogFile));
        }
        finally { File.Delete(config.Monitoring.LogFile); }
    }

    [Fact]
    public async Task StartupDoesNotLogArguments()
    {
        await using var server = new MockNutServer { AuthErrorResponse = "ERR ACCESS-DENIED" };
        var cfg = new Config();
        cfg.NutServer.Host = server.Host;
        cfg.NutServer.Port = server.Port;
        cfg.Monitoring.ShutdownArguments = "PRIVATE_ARGUMENT";
        cfg.Monitoring.LogFile = Path.GetTempFileName();
        cfg.Monitoring.StatusFile = Path.GetTempFileName();
        using var service = new NutMonitorService(NullLogger<NutMonitorService>.Instance, cfg);
        try
        {
            await service.StartAsync(default);
            await service.ExecuteTask!.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.DoesNotContain("PRIVATE_ARGUMENT", File.ReadAllText(cfg.Monitoring.LogFile));
        }
        finally
        {
            File.Delete(cfg.Monitoring.LogFile);
            File.Delete(cfg.Monitoring.StatusFile);
        }
    }
}
