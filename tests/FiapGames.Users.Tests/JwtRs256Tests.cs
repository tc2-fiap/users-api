using System.IdentityModel.Tokens.Jwt;
using System.Security.Cryptography;
using System.Text;
using FiapGames.Shared.Infrastructure.Auth;
using FiapGames.Shared.Infrastructure.Settings;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace FiapGames.Users.Tests;

public class JwtRs256Tests
{
    private static (string Private, string Public) NewPair()
    {
        using var rsa = RSA.Create(2048);
        return (rsa.ExportPkcs8PrivateKeyPem(), rsa.ExportSubjectPublicKeyInfoPem());
    }

    private static TokenValidationParameters Validation(string publicPem) => new()
    {
        ValidIssuer = "iss", ValidAudience = "aud",
        IssuerSigningKey = JwtKeys.LoadPublic(publicPem),
        ValidAlgorithms = [SecurityAlgorithms.RsaSha256],
        ClockSkew = TimeSpan.Zero
    };

    private static JwtTokenService Service(string? privatePem, string publicPem) =>
        new(Options.Create(new JwtSettings { PrivateKeyPem = privatePem ?? "", PublicKeyPem = publicPem, Issuer = "iss", Audience = "aud" }));

    [Fact]
    public void Token_signed_with_private_key_validates_with_public_key_only()
    {
        var (priv, pub) = NewPair();
        var token = Service(priv, pub).GenerateToken(Guid.NewGuid(), "a@b.c", "Player");

        new JwtSecurityTokenHandler().ValidateToken(token, Validation(pub), out var validated);

        Assert.Equal("RS256", ((JwtSecurityToken)validated).Header.Alg);
    }

    [Fact]
    public void Token_signed_by_another_key_is_rejected()
    {
        var (priv, _) = NewPair();
        var (_, otherPub) = NewPair();
        var token = Service(priv, otherPub).GenerateToken(Guid.NewGuid(), "a@b.c", "Player");

        Assert.ThrowsAny<SecurityTokenException>(() =>
            new JwtSecurityTokenHandler().ValidateToken(token, Validation(otherPub), out _));
    }

    [Fact]
    public void Hs256_token_keyed_with_the_public_key_is_rejected()
    {
        var (_, pub) = NewPair();
        var forged = new JwtSecurityTokenHandler().WriteToken(new JwtSecurityToken("iss", "aud", null,
            expires: DateTime.UtcNow.AddMinutes(5),
            signingCredentials: new SigningCredentials(new SymmetricSecurityKey(Encoding.UTF8.GetBytes(pub.PadRight(64))), SecurityAlgorithms.HmacSha256)));

        Assert.ThrowsAny<SecurityTokenException>(() =>
            new JwtSecurityTokenHandler().ValidateToken(forged, Validation(pub), out _));
    }

    [Fact]
    public void Service_without_private_key_can_start_but_cannot_issue()
    {
        var (_, pub) = NewPair();
        var service = Service(null, pub);

        Assert.Throws<InvalidOperationException>(() => service.GenerateToken(Guid.NewGuid(), "a@b.c", "Player"));
    }
}
