using TablesToMeaning.Application.Ports;
using TablesToMeaning.Application.Sessions;

namespace TablesToMeaning.Application.Tests.Fakes;

internal sealed class FakeScheduler(bool accept = true) : IPipelineScheduler
{
    public List<SessionId> Scheduled { get; } = [];

    public bool TrySchedule(SessionId sessionId)
    {
        if (accept)
        {
            Scheduled.Add(sessionId);
        }

        return accept;
    }
}

internal sealed class FakeSampleCatalog : ISampleCatalog
{
    public static readonly Samples.SampleInfo Chinook = new("chinook", "Chinook", "Music", "MIT", "Luis Rocha", "/samples/chinook/db.sqlite");

    public IReadOnlyList<Samples.SampleInfo> List() => [Chinook];

    public Samples.SampleInfo? Find(string sampleId) => sampleId == Chinook.Id ? Chinook : null;
}
