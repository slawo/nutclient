namespace NutClient.Tests;

public class TimingTests
{
    private sealed class Clock : TimeProvider
    {
        public int WallSeconds;
        public int Elapsed;
        public override DateTimeOffset GetUtcNow() => DateTimeOffset.UnixEpoch.AddSeconds(WallSeconds);
        public override long GetTimestamp() => Elapsed;
        public override long TimestampFrequency => 1;
    }

    [Theory]
    [InlineData(0, 30, 60)]
    [InlineData(30, 30, 60)]
    [InlineData(60, 30, 60)]
    [InlineData(5, 0, 60)]
    [InlineData(5, 30, -1)]
    [InlineData(int.MaxValue, 30, 0)]
    public void RejectInvalidTiming(int poll, int dead, int delay)
    {
        var config = new MonitoringConfig { EnforceDeadTimeDeadline = true,
            PollIntervalSeconds = poll, DeadTimeSeconds = dead, ShutdownDelaySeconds = delay };
        Assert.Throws<ArgumentException>(config.ValidateTiming);
    }

    [Fact]
    public void WallClockChangesDoNotChangeDeadlines()
    {
        var clock = new Clock();
        var sm = new UpsStateMachine(new() { EnforceDeadTimeDeadline = true }, clock);
        sm.HandleStatus(new() { Status = "OB" });
        sm.OnPollSuccess();
        clock.WallSeconds = 3600;
        clock.Elapsed = 5;
        Assert.Equal(TimeSpan.FromSeconds(25), sm.RemainingDeadTime());
        Assert.Equal(55, sm.GetStatusSnapshot("local", 3493, "ups").ShutdownInSeconds);
        Assert.Null(sm.HandleStatus(new() { Status = "OB" }).Shutdown);
        clock.WallSeconds = -3600;
        clock.Elapsed = 30;
        Assert.Equal("dead_time", sm.OnPollFailure("timeout").Shutdown?.Reason);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(int.MaxValue)]
    public void LegacyDeadTimeDoesNotNeedATimer(int seconds)
    {
        var config = new MonitoringConfig { DeadTimeSeconds = seconds };
        config.ValidateTiming();
    }
}
