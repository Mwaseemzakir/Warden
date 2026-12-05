using System.Threading.Tasks;
using Xunit;
using Verify = Warden.Tests.Verifiers.CSharpAnalyzerVerifier<Warden.Security.HardCodedSigningKeyAnalyzer>;

namespace Warden.Tests.Security;

public class HardCodedSigningKeyTests
{
    private static string Code(string body) => $$"""
        using System;
        using System.Collections.Generic;
        using System.Text;
        using Microsoft.IdentityModel.Tokens;

        class Tokens
        {
        {{body}}
        }
        """;

    private static Task VerifyAsync(string body) =>
        Verify.VerifyAnalyzerAsync(Code(body), Stubs.IdentityModelTokens);

    // Reported

    [Fact]
    public async Task String_literal_is_reported()
    {
        await VerifyAsync("""
                SecurityKey Key() => {|WRD5005:new SymmetricSecurityKey(Encoding.UTF8.GetBytes("my-super-secret-key-that-is-long-enough"))|};
            """);
    }

    [Fact]
    public async Task Constant_is_reported()
    {
        await VerifyAsync("""
                private const string Secret = "my-super-secret-key-that-is-long-enough";

                SecurityKey Key() => {|WRD5005:new SymmetricSecurityKey(Encoding.ASCII.GetBytes(Secret))|};
            """);
    }

    [Fact]
    public async Task Base64_literal_is_reported()
    {
        await VerifyAsync("""
                SecurityKey Key() => {|WRD5005:new SymmetricSecurityKey(Convert.FromBase64String("c2VjcmV0LWtleS1mb3ItdGVzdGluZy1vbmx5LTEyMzQ1Njc4"))|};
            """);
    }

    [Fact]
    public async Task Utf8_literal_is_reported()
    {
        await VerifyAsync("""
                SecurityKey Key() => {|WRD5005:new SymmetricSecurityKey("my-super-secret-key-that-is-long-enough"u8.ToArray())|};
            """);
    }

    [Fact]
    public async Task Byte_array_of_constants_is_reported()
    {
        await VerifyAsync("""
                SecurityKey Key() => {|WRD5005:new SymmetricSecurityKey(new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 })|};
            """);
    }

    // Not reported

    [Fact]
    public async Task Key_from_configuration_is_not_reported()
    {
        await VerifyAsync("""
                SecurityKey Key(IDictionary<string, string> configuration) =>
                    new SymmetricSecurityKey(Encoding.UTF8.GetBytes(configuration["Jwt:Key"]));
            """);
    }

    [Fact]
    public async Task Key_from_a_parameter_is_not_reported()
    {
        await VerifyAsync("""
                SecurityKey Key(byte[] secret) => new SymmetricSecurityKey(secret);
            """);
    }

    [Fact]
    public async Task Base64_from_a_variable_is_not_reported()
    {
        await VerifyAsync("""
                SecurityKey Key() =>
                    new SymmetricSecurityKey(Convert.FromBase64String(Environment.GetEnvironmentVariable("JWT_KEY")));
            """);
    }
}
