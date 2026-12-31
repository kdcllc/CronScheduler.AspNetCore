using System;

using CronScheduler.Dashboard;

using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

using Xunit;

namespace CronScheduler.UnitTest.Dashboard;

public class DashboardRegistrationTests
{
    [Fact]
    public void Map_without_AddCronSchedulerDashboard_throws()
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Services.AddScheduler();
        using var app = builder.Build();

        var error = Assert.Throws<InvalidOperationException>(() => app.MapCronSchedulerDashboard());

        Assert.Contains("AddCronSchedulerDashboard", error.Message);
    }

    [Fact]
    public void Map_without_AddScheduler_throws()
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Services.AddCronSchedulerDashboard();
        using var app = builder.Build();

        var error = Assert.Throws<InvalidOperationException>(() => app.MapCronSchedulerDashboard());

        Assert.Contains("AddScheduler", error.Message);
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, true)]
    [InlineData(300, true)]
    [InlineData(301, false)]
    public void Refresh_interval_is_validated(int seconds, bool valid)
    {
        using var provider = new ServiceCollection()
            .AddCronSchedulerDashboard(o => o.RefreshIntervalSeconds = seconds)
            .BuildServiceProvider();
        var options = provider.GetRequiredService<IOptions<CronSchedulerDashboardOptions>>();

        if (valid)
        {
            Assert.Equal(seconds, options.Value.RefreshIntervalSeconds);
        }
        else
        {
            Assert.Throws<OptionsValidationException>(() => options.Value);
        }
    }
}
