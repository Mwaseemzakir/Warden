using System.Threading.Tasks;
using Xunit;
using Verify = Warden.Tests.Verifiers.CSharpAnalyzerVerifier<Warden.Security.TokenValidationDisabledAnalyzer>;

namespace Warden.Tests.Security;

public class TokenValidationDisabledTests
{
    private static string Code(string body) => $$"""
        using Microsoft.IdentityModel.Tokens;

        class Auth
        {
        {{body}}
        }
        """;

    private static Task VerifyAsync(string body) =>
        Verify.VerifyAnalyzerAsync(Code(body), Stubs.IdentityModelTokens);

    // Reported

    [Fact]
    public async Task Each_disabled_check_in_an_initializer_is_reported()
    {
        await VerifyAsync("""
                TokenValidationParameters Create() => new TokenValidationParameters
                {
                    {|WRD5003:ValidateIssuer = false|},
                    {|WRD5003:ValidateAudience = false|},
                    {|WRD5003:ValidateLifetime = false|},
                    {|WRD5003:RequireExpirationTime = false|},
                    {|WRD5003:RequireSignedTokens = false|},
                };
            """);
    }

    [Fact]
    public async Task Disabled_check_in_a_statement_is_reported()
    {
        await VerifyAsync("""
                void Configure(TokenValidationParameters parameters)
                {
                    {|WRD5003:parameters.ValidateLifetime = false|};
                }
            """);
    }

    // Not reported

    [Fact]
    public async Task Enabled_checks_are_not_reported()
    {
        await VerifyAsync("""
                TokenValidationParameters Create() => new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidateAudience = true,
                    ValidateLifetime = true,
                    ValidIssuer = "https://login.example.com",
                };
            """);
    }

    [Fact]
    public async Task Issuer_check_replaced_by_a_custom_validator_is_not_reported()
    {
        await VerifyAsync("""
                TokenValidationParameters Create() => new TokenValidationParameters
                {
                    ValidateIssuer = false,
                    IssuerValidator = (issuer, token, parameters) => issuer,
                };
            """);
    }

    [Fact]
    public async Task Audience_check_replaced_by_a_custom_validator_is_not_reported()
    {
        await VerifyAsync("""
                TokenValidationParameters Create() => new TokenValidationParameters
                {
                    ValidateAudience = false,
                    AudienceValidator = (audiences, token, parameters) => true,
                };
            """);
    }

    [Fact]
    public async Task Custom_issuer_validator_does_not_excuse_other_checks()
    {
        await VerifyAsync("""
                TokenValidationParameters Create() => new TokenValidationParameters
                {
                    ValidateIssuer = false,
                    IssuerValidator = (issuer, token, parameters) => issuer,
                    {|WRD5003:ValidateLifetime = false|},
                };
            """);
    }

    [Fact]
    public async Task Signing_key_check_is_not_reported()
    {
        // ValidateIssuerSigningKey is false by default and does not turn off signature validation.
        await VerifyAsync("""
                TokenValidationParameters Create() => new TokenValidationParameters { ValidateIssuerSigningKey = false };
            """);
    }

    [Fact]
    public async Task Value_from_configuration_is_not_reported()
    {
        await VerifyAsync("""
                TokenValidationParameters Create(bool isDevelopment) => new TokenValidationParameters { ValidateLifetime = !isDevelopment };
            """);
    }
}
