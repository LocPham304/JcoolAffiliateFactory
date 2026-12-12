using System.Security.Cryptography;
using System.Text.Json;
using Xunit;

namespace T00.Tests;

public sealed class OtherProbes
{
    [Theory]
    [InlineData("Mẫu B 500 ml")]
    [InlineData("Bình nước A 500 ml đang giảm 10%")]
    [InlineData("Mình đã dùng bình nước A 500 ml")]
    [InlineData("Bình nước A 500 ml https://example.invalid")]
    [InlineData("Tìm hiểu ngay bình nước A với dung tích 500 ml chính hãng.")]
    [InlineData("Bình nước A 500 ml chính hãng.")]
    [InlineData("Bình nước A 500 ml siêu bền.")]
    public void RejectsUnsupportedDraftClaims(string text)
    {
        var data = CopyDemo.Fixture.Deserialize<Dictionary<string, string>>()!;
        data["reply"] = text;
        Assert.Throws<AiError>(() => CopyDemo.Validate(JsonSerializer.SerializeToElement(data)));
    }

    [Fact]
    public async Task SimulatedConsentRestoreExpiryRevocationAndLogout()
    {
        var folder = Directory.CreateTempSubdirectory("jcool-session-");
        try
        {
            var issuer = new TestAuthority();
            using (var vault = new Vault(folder.FullName))
            {
                var connection = new AccountProbe(vault, issuer, TimeProvider.System);
                Assert.Equal(Connection.Disconnected, await connection.StatusAsync(default));
                await connection.ConnectAsync(default);
            }
            using var reopened = new Vault(folder.FullName);
            var restored = new AccountProbe(reopened, issuer, TimeProvider.System);
            Assert.Equal(Connection.Connected, await restored.StatusAsync(default));
            issuer.Active = false;
            Assert.Equal(Connection.Revoked, await restored.StatusAsync(default));
            reopened.State.Session = new Grant { Token = "expired", Expires = DateTimeOffset.MinValue };
            Assert.Equal(Connection.Expired, await restored.StatusAsync(default));
            await restored.ConnectAsync(default);
            await restored.LogoutAsync(default);
            Assert.False(issuer.Active);
            Assert.Equal(Connection.Disconnected, await restored.StatusAsync(default));
        }
        finally
        {
            foreach (var file in folder.GetFiles()) file.Delete();
            folder.Delete();
        }
    }

    private sealed class TestAuthority : IAccountAuthority
    {
        private string? token;
        public bool Active;
        public Task<Grant> AuthorizeAsync(CancellationToken ct)
        {
            token = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
            Active = true;
            return Task.FromResult(new Grant { Token = token, Expires = DateTimeOffset.UtcNow.AddMinutes(5) });
        }
        public Task<bool> IsActiveAsync(string value, CancellationToken ct) => Task.FromResult(value == token && Active);
        public Task RevokeAsync(string value, CancellationToken ct)
        {
            if (value == token) Active = false;
            return Task.CompletedTask;
        }
    }

    [Fact]
    public void AcceptsManualEntryWithAnOptionalEstimate()
    {
        var item = ManualImport.Parse("https://shopee.vn/p", "https://example.invalid/a", "Bình", "1200.50");
        Assert.Equal(1200.50m, item.EstimatedVnd);
        Assert.Null(ManualImport.Parse("https://vt.tiktok.com/a", "https://example.invalid/b", "A", "").EstimatedVnd);
    }

    [Theory]
    [InlineData("https://shopee.vn.invalid/a", "https://example.invalid/b", "0")]
    [InlineData("https://shopee.vn/a", "javascript:alert(1)", "0")]
    [InlineData("http://lazada.vn/a", "https://example.invalid/b", "0")]
    [InlineData("https://lazada.vn/a", "https://lazada.vn/a", "0")]
    [InlineData("https://tiktok.com/a", "https://example.invalid/b", "-10")]
    public void RejectsInvalidManualData(string original, string converted, string amount) =>
        Assert.Throws<AiError>(() => ManualImport.Parse(original, converted, "A", amount));
}
