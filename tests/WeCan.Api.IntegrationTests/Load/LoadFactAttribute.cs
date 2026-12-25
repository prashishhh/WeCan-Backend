using Xunit;
using Xunit.Abstractions;
using Xunit.Sdk;

namespace WeCan.Api.IntegrationTests.Load;

/// <summary>
/// A test that needs minutes and a quiet machine. It exists only with the environment variable <c>WECAN_LOAD_TEST=1</c>,
/// so the full check has no skipped test.
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
[XunitTestCaseDiscoverer("WeCan.Api.IntegrationTests.Load.LoadFactDiscoverer", "WeCan.Api.IntegrationTests")]
internal sealed class LoadFactAttribute : FactAttribute;

/// <summary>Finds load tests only when somebody asked for them.</summary>
internal sealed class LoadFactDiscoverer(IMessageSink messages) : IXunitTestCaseDiscoverer
{
    public IEnumerable<IXunitTestCase> Discover(ITestFrameworkDiscoveryOptions options, ITestMethod method,
        IAttributeInfo attribute) =>
        Environment.GetEnvironmentVariable("WECAN_LOAD_TEST") == "1"
            ? new FactDiscoverer(messages).Discover(options, method, attribute)
            : [];
}
