using Microsoft.AspNetCore.Http;

namespace VehicleVision.PleasanterTools.Questionnaire.Web.Tests;

public class PublicOriginOptionsTests
{
    [Theory]
    [InlineData(null, "https://backend.example.com:8443/vt/quest/api/admin/saml/acs")]
    [InlineData("https://public.example.com/", "https://public.example.com/vt/quest/api/admin/saml/acs")]
    public void AcsCombinesOriginAndPathBase(string? setting, string expected)
    {
        var request = new DefaultHttpContext().Request;
        request.Scheme = "https";
        request.Host = new HostString("backend.example.com", 8443);
        request.PathBase = "/vt/quest";
        request.Headers["X-Forwarded-Host"] = "untrusted.example.com";
        Assert.Equal(expected, PublicOriginOptions.Parse(setting).SamlAcsUrl(request).AbsoluteUri);
    }

    [Theory]
    [InlineData("http://example.com")]
    [InlineData("https://example.com/a/..")]
    [InlineData("https://example.com//")]
    [InlineData("https://example.com?")]
    [InlineData("https://example.com/#")]
    [InlineData("https://user@example.com")]
    public void OriginRejectsNonOriginValues(string value)
    {
        Assert.Throws<InvalidOperationException>(() => PublicOriginOptions.Parse(value));
    }
}
