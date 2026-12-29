using WeCan.Domain.Features.Plans;
using Xunit;

namespace WeCan.Domain.Tests;

public sealed class PlanChangesTests
{
    [Fact]
    public void EveryChangeHasItsCodeInOneOrder()
    {
        Assert.Empty(PlanChangeCodes.Codes(PlanChanges.None));
        Assert.Equal(["link"], PlanChangeCodes.Codes(PlanChanges.Link));
        Assert.Equal(["time", "place", "link", "details"],
            PlanChangeCodes.Codes(PlanChanges.Details | PlanChanges.Link | PlanChanges.Place | PlanChanges.Time));
    }
}
