using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using OntologyPlayground.Application.Ports;
using OntologyPlayground.Infrastructure.Querying;

namespace OntologyPlayground.Infrastructure.Tests;

public sealed class QueryQuotaTests
{
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 6, 23, 0, 0, TimeSpan.Zero));

    [Fact]
    public void Is_off_by_default_and_then_gives_no_questions()
    {
        var quota = new InMemoryQueryQuota(Options.Create(new QueryQuotaSettings()), _time);

        quota.Status("1.2.3.4").ShouldBe(new QuotaStatus(false, null, null));
        quota.TryAcquire("1.2.3.4").ShouldBeFalse();
        new QueryQuotaSettings().PerIpPerDay.ShouldBe(3);
        new QueryQuotaSettings().GlobalPerDay.ShouldBe(30);
    }

    [Fact]
    public void Counts_per_address_and_in_total_gives_back_failed_questions_and_starts_again_each_day()
    {
        var quota = new InMemoryQueryQuota(Options.Create(new QueryQuotaSettings { Enabled = true, PerIpPerDay = 2, GlobalPerDay = 3 }), _time);

        quota.TryAcquire("a").ShouldBeTrue();
        quota.TryAcquire("a").ShouldBeTrue();
        quota.TryAcquire("a").ShouldBeFalse();
        quota.Status("a").Remaining.ShouldBe(0);
        quota.Release("a");
        quota.Status("a").ShouldBe(new QuotaStatus(true, 1, 2));
        quota.TryAcquire("b").ShouldBeTrue();
        quota.TryAcquire("c").ShouldBeTrue();
        quota.TryAcquire("d").ShouldBeFalse("the total of 3 is used up");
        quota.Status("d").Remaining.ShouldBe(0);
        quota.Release("never-asked");

        _time.Advance(TimeSpan.FromHours(2));

        quota.Status("a").Remaining.ShouldBe(2);
        quota.TryAcquire("d").ShouldBeTrue();
    }
}
