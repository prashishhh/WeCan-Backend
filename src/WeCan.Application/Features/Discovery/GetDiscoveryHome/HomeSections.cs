using WeCan.Application.Features.Activities.Activities;
using WeCan.Application.Features.Communities.Communities;
using WeCan.Application.Features.Events.Events;
using WeCan.Application.Features.Opportunities.Opportunities;
using WeCan.Application.Features.Places.Places;

namespace WeCan.Application.Features.Discovery.GetDiscoveryHome;

/// <summary>The lists of the features that show something of an area on the first screen.</summary>
public sealed record HomeSections(IActivities Activities, IEvents Events, ICommunities Communities, IPlaces Places,
    IOpportunities Opportunities);
