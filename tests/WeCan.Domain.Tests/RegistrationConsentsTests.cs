using WeCan.Domain.Features.Registration;
using Xunit;

namespace WeCan.Domain.Tests;

public sealed class RegistrationConsentsTests
{
    [Theory]
    [InlineData("terms", ConsentAction.Accept, true)]
    [InlineData("terms", ConsentAction.Acknowledge, false)]
    [InlineData("terms", ConsentAction.Decline, false)]
    [InlineData("privacy", ConsentAction.Acknowledge, true)]
    [InlineData("privacy", ConsentAction.Accept, false)]
    [InlineData("privacy", ConsentAction.Decline, false)]
    [InlineData("marketing", ConsentAction.Accept, true)]
    [InlineData("marketing", ConsentAction.Decline, true)]
    [InlineData("marketing", ConsentAction.Acknowledge, false)]
    [InlineData("marketing", ConsentAction.Withdraw, false)]
    [InlineData("fitness", ConsentAction.Accept, false)]
    [InlineData("Terms", ConsentAction.Accept, false)]
    public void OnlyTheDocumentedDecisionsAreAllowed(string type, ConsentAction action, bool expected) =>
        Assert.Equal(expected, RegistrationConsents.IsAllowed(type, action));

    [Fact]
    public void OnlyTermsAndPrivacyAreRequired()
    {
        Assert.Equal(["terms", "privacy"], RegistrationConsents.DocumentTypes.Where(RegistrationConsents.IsRequired));
        Assert.Equal(["terms", "privacy", "marketing"], RegistrationConsents.DocumentTypes);
    }

    [Theory]
    [InlineData("accept", ConsentAction.Accept)]
    [InlineData("acknowledge", ConsentAction.Acknowledge)]
    [InlineData("decline", ConsentAction.Decline)]
    [InlineData("withdraw", null)]
    [InlineData("Accept", null)]
    [InlineData(" accept", null)]
    [InlineData("1", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void ActionsParseFromExactWireNames(string? value, ConsentAction? expected) =>
        Assert.Equal(expected, RegistrationConsents.ParseAction(value));

    [Fact]
    public void ActionCodesMatchStoredValues()
    {
        // The account trigger and the consent tables store these numbers. They must never change.
        Assert.Equal(1, (int)ConsentAction.Accept);
        Assert.Equal(2, (int)ConsentAction.Acknowledge);
        Assert.Equal(3, (int)ConsentAction.Decline);
        Assert.Equal(4, (int)ConsentAction.Withdraw);
        foreach (var action in Enum.GetValues<ConsentAction>().Where(action => action != ConsentAction.Withdraw))
        {
            Assert.Equal(action, RegistrationConsents.ParseAction(RegistrationConsents.Name(action)));
        }
    }
}
