using TablesToMeaning.Application.Ports;
using TablesToMeaning.Domain.Guided;

namespace TablesToMeaning.Application.Tests.Fakes;

internal sealed class FakeWalkthroughRepository(Walkthrough? walkthrough) : IWalkthroughRepository
{
    public Walkthrough? Find(string sampleId) => walkthrough;
}
