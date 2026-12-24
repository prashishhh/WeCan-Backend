using WeCan.Infrastructure.Features.Registration.Delivery;
using Xunit;

namespace WeCan.Api.IntegrationTests;

public sealed class PhoneNumberParserTests
{
    private static readonly LibPhoneNumberParser Parser = new();

    [Theory]
    [InlineData("+9779841234567", "+9779841234567", 977)]
    [InlineData(" +977 984-123-4567 ", "+9779841234567", 977)]
    [InlineData("+977 (984) 123.4567", "+9779841234567", 977)]
    [InlineData("+977 980 123 4567", "+9779801234567", 977)]
    [InlineData("+91 98765 43210", "+919876543210", 91)]
    [InlineData("+44 7400 123456", "+447400123456", 44)]
    [InlineData("+1 (201) 555-0123", "+12015550123", 1)]
    public void EverySpellingOfAMobileNumberReducesToOneE164Form(string input, string e164, int countryCode)
    {
        var phone = Parser.TryParse(input);
        Assert.NotNull(phone);
        Assert.Equal(e164, phone.Number);
        Assert.Equal(countryCode, phone.CountryCode);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("+")]
    [InlineData("9841234567")]
    [InlineData("009779841234567")]
    [InlineData("(+977) 9841234567")]
    [InlineData("+977 1 4123456")]
    [InlineData("+977 984")]
    [InlineData("+977 98412345678901")]
    [InlineData("+977 984 123 4567 ext 12")]
    [InlineData("+977 984 123 4567;ext=12")]
    [InlineData("+977 984 123 4567 x12")]
    [InlineData("+977 984 CALL NOW")]
    [InlineData("+977 ९८४१२३४५६७")]
    [InlineData("+977 ９８４１２３４５６７")]
    [InlineData("+977\u00a09841234567")]
    [InlineData("+977\t9841234567")]
    [InlineData("+999 9841234567")]
    [InlineData("+977 9841234567 9841234567 98")]
    public void AnythingButAnInternationalMobileNumberIsRefused(string? input) => Assert.Null(Parser.TryParse(input));

    [Fact]
    public void OverlongInputIsRefusedBeforeParsing()
    {
        var padded = "+977" + new string(' ', LibPhoneNumberParser.MaxInputLength) + "9841234567";
        Assert.Null(Parser.TryParse(padded));
        Assert.Null(Parser.TryParse("+" + new string('9', 10_000)));
    }
}
