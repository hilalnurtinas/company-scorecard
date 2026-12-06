using System.Buffers.Binary;
using System.Text;
using CompanyScorecard.Infrastructure.Security;

namespace CompanyScorecard.Infrastructure.UnitTests.Security;

public sealed class PasswordHasherTests
{
    private const string Password = "Örnek-Parola-2026!";

    [Fact]
    public void PasswordHasher_StoresPbkdf2()
    {
        var service = new PasswordHashService();

        var hash = service.Hash(Password);

        // ASP.NET Core Identity V3 biçimi: 0x01 | PRF (UInt32 BE) | iterasyon | tuz uzunluğu | tuz | alt anahtar.
        var bytes = Convert.FromBase64String(hash);
        bytes[0].ShouldBe((byte)0x01, "V3 (PBKDF2) biçim işareti");
        var prf = BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(1, 4));
        prf.ShouldBe(2u, "KeyDerivationPrf.HMACSHA512");
        BinaryPrimitives
            .ReadUInt32BigEndian(bytes.AsSpan(5, 4))
            .ShouldBeGreaterThanOrEqualTo(100_000u);
        BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(9, 4)).ShouldBeGreaterThanOrEqualTo(16u);
        hash.ShouldNotContain(Password);
        Encoding.UTF8.GetString(bytes).ShouldNotContain(Password);
        service.Verify(hash, Password).ShouldBeTrue();
    }

    [Fact]
    public void Hash_SamePasswordTwice_UsesDifferentSalt()
    {
        var service = new PasswordHashService();

        service.Hash(Password).ShouldNotBe(service.Hash(Password));
    }

    [Theory]
    [InlineData("yanlis-parola")]
    [InlineData("")]
    public void Verify_WrongPassword_ReturnsFalse(string attempt)
    {
        var service = new PasswordHashService();

        service.Verify(service.Hash(Password), attempt).ShouldBeFalse();
    }

    [Fact]
    public void Verify_NoStoredHash_ReturnsFalse()
    {
        new PasswordHashService().Verify(null, Password).ShouldBeFalse();
    }

    [Fact]
    public void Verify_PlainTextStoredAsHash_ReturnsFalse()
    {
        new PasswordHashService().Verify(Password, Password).ShouldBeFalse();
    }
}
