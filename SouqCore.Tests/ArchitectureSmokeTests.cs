using SouqCore.Domain;

namespace SouqCore.Tests;

public class ArchitectureSmokeTests
{
    private sealed record SampleDomainEvent(DateTimeOffset OccurredAtUtc) : IDomainEvent;

    [Fact]
    public void Domain_Event_Contract_Is_Accessible()
    {
        var evt = new SampleDomainEvent(DateTimeOffset.UtcNow);
        Assert.True(evt.OccurredAtUtc <= DateTimeOffset.UtcNow.AddSeconds(1));
    }
}
