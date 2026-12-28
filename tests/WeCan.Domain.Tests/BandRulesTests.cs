using WeCan.Domain.Features.Bands;
using Xunit;

namespace WeCan.Domain.Tests;

public sealed class BandRulesTests
{
    [Fact]
    public void EveryPermissionHasItsOwnCode()
    {
        Assert.Equal(Enum.GetValues<BandConsent>(), BandConsentCodes.All);
        Assert.Equal(["health_data", "band_collection"], BandConsentCodes.All.Select(BandConsentCodes.Code));
        Assert.All(BandConsentCodes.All, permission =>
            Assert.Equal(permission, BandConsentCodes.Parse(BandConsentCodes.Code(permission))));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Health_Data")]
    [InlineData("discovery")]
    public void OtherCodesAreUnknown(string? code) => Assert.Null(BandConsentCodes.Parse(code));

    [Theory]
    [InlineData("hk50", true)]
    [InlineData("HK50", false)]
    [InlineData("hk60", false)]
    [InlineData(null, false)]
    public void OnlySupportedModelsAreKnown(string? model, bool known) =>
        Assert.Equal(known, BandRules.IsKnownModel(model));

    [Theory]
    [InlineData("1", true)]
    [InlineData("HK50_1.00.01-240101", true)]
    [InlineData("", false)]
    [InlineData("1.0 beta", false)]
    [InlineData("१.०", false)]
    [InlineData("1.0\n", false)]
    public void AFirmwareVersionIsNoFreeText(string version, bool valid) =>
        Assert.Equal(valid, BandRules.IsFirmwareVersion(version));

    [Fact]
    public void AFirmwareVersionIsShort()
    {
        Assert.True(BandRules.IsFirmwareVersion(new string('1', BandRules.FirmwareVersionMaxLength)));
        Assert.False(BandRules.IsFirmwareVersion(new string('1', BandRules.FirmwareVersionMaxLength + 1)));
    }
}
