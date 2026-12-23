using RoTam.Application;

namespace RoTam.UnitTests;

public class FeatureAvailabilityTests
{
    [Theory]
    [InlineData("profile", false, false, false, true)]
    [InlineData("career_matching", false, false, false, true)]
    [InlineData("kpss_eligibility", false, false, false, true)]
    [InlineData("ai_chat", false, true, true, false)]
    [InlineData("interview", true, false, false, true)]
    [InlineData("cv_analysis", true, false, true, false)]
    [InlineData("cv_analysis", true, true, false, true)]
    [InlineData("whatsapp", true, true, false, false)]
    [InlineData("whatsapp", false, true, true, false)]
    [InlineData("whatsapp", true, false, true, true)]
    public void MarksFeaturesWithoutTheirServiceUnavailable(string feature, bool ai, bool cv, bool whatsApp, bool expected) =>
        Assert.Equal(expected, FeatureAvailability.IsAvailable(feature, ai, cv, whatsApp));

    [Theory]
    [InlineData("İstanbul, , Türkiye", "İstanbul, Türkiye")]
    [InlineData(" Istanbul,Türkiye, ", "Istanbul, Türkiye")]
    [InlineData("Ankara", "Ankara")]
    [InlineData(", ,", "Türkiye")]
    public void CleansEmptyLocationParts(string raw, string expected) => Assert.Equal(expected, JobRules.CleanLocation(raw));
}
