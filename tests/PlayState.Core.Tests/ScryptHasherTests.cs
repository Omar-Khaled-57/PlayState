using PlayState.Core.Security;

namespace PlayState.Core.Tests;

public class ScryptHasherTests
{
    [Fact]
    public void Matches_rfc_7914_test_vector()
    {
        var actual = ScryptPasswordHasher.DeriveHex("password", "NaCl", 1024, 8, 16, 64);

        Assert.Equal(
            "fdbabe1c9d3472007856e7190d01e9fe7c6ad7cbc8237830e77376634b3731622eaf30d92e22a3886ff109279d9830dac727afb94a83ee6d8360cbdfa2cc0640",
            actual);
    }

    [Fact]
    public void Hash_and_verify_round_trip()
    {
        var hash = ScryptPasswordHasher.Hash("correct horse battery staple", 1024, 8, 1);

        Assert.StartsWith("scrypt$1024$8$1$", hash);
        Assert.True(ScryptPasswordHasher.Verify("correct horse battery staple", hash));
    }

    [Fact]
    public void Wrong_password_is_rejected()
    {
        var hash = ScryptPasswordHasher.Hash("right-password", 1024, 8, 1);

        Assert.False(ScryptPasswordHasher.Verify("wrong-password", hash));
    }

    [Theory]
    [InlineData("not-a-hash")]
    [InlineData("scrypt$1024$8$1$!!!$!!!")]
    [InlineData("scrypt$3$8$1$c2FsdA==$aGFzaA==")]
    [InlineData("scrypt$2097152$8$1$c2FsdA==$aGFzaA==")]
    [InlineData("scrypt$131072$33$1$c2FsdA==$aGFzaA==")]
    [InlineData("scrypt$131072$8$33$c2FsdA==$aGFzaA==")]
    public void Malformed_or_invalid_hash_is_rejected(string stored)
    {
        Assert.False(ScryptPasswordHasher.Verify("anything", stored));
    }
}
