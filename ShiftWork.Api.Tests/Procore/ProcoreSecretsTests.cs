using System.Net;
using AutoMapper;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using ShiftWork.Api.Controllers;
using ShiftWork.Api.Data;
using ShiftWork.Api.DTOs;
using ShiftWork.Api.Helpers;
using ShiftWork.Api.Models;
using ShiftWork.Api.Services;
using ShiftWork.Api.Tests.TestHelpers;
using Xunit;

namespace ShiftWork.Api.Tests.Procore;

public sealed class ProcoreSecretsTests : IDisposable
{
    private const string Company = "procore-co";
    private const string Key = "a-test-key-that-is-long-enough-0000000000";
    private const string NewKey = "another-test-key-long-enough-111111111111";
    private const string Secret = "client-secret-value-123";

    private readonly DbContextOptions<ShiftWorkContext> _options = new DbContextOptionsBuilder<ShiftWorkContext>()
        .UseTestDatabase(Guid.NewGuid().ToString())
        .AddInterceptors(new AuditInterceptor(new HttpContextAccessor()))
        .Options;
    private readonly ShiftWorkContext _db;
    private readonly ProcoreSecrets _secrets = new(Key);
    private readonly TokenEndpoint _http = new();

    public ProcoreSecretsTests() => _db = New();
    public void Dispose() => _db.Dispose();

    private ShiftWorkContext New() => new(_options);

    private ProcoreService Sut(ProcoreSecrets? secrets = null, ShiftWorkContext? db = null)
    {
        var factory = new Mock<IHttpClientFactory>();
        factory.Setup(f => f.CreateClient(It.IsAny<string>())).Returns(() => new HttpClient(_http, disposeHandler: false));
        return new ProcoreService(db ?? _db, factory.Object, new Mock<IWorkedTimeService>().Object,
            NullLogger<ProcoreService>.Instance, secrets ?? _secrets, new ProcoreHosts());
    }

    private static ProcoreConnectionInputDto Input(string? secret = Secret) =>
        new() { ClientId = "client", ClientSecret = secret, Enabled = true };

    private Task<ProcoreConnection> Stored(string company = Company) =>
        New().ProcoreConnections.AsNoTracking().SingleAsync(c => c.CompanyId == company);

    private ProcoreConnection Plain(string company, string? secret, string? token = null)
    {
        var connection = new ProcoreConnection
        {
            CompanyId = company, ClientId = "client", ClientSecret = secret, AccessToken = token,
            TokenExpiresAt = token == null ? null : DateTime.UtcNow.AddHours(1),
        };
        _db.ProcoreConnections.Add(connection);
        _db.SaveChanges();
        return connection;
    }

    [Fact]
    public async Task ASavedSecret_IsNotStoredAsTyped_NorKeptInTheHistory()
    {
        await Sut().SaveConnectionAsync(Company, Input());
        await Sut().SaveConnectionAsync(Company, Input("second-secret-value-456"));
        await Sut().TestConnectionAsync(Company);

        var row = await Stored();
        Assert.DoesNotContain("secret-value", row.ClientSecret);
        Assert.DoesNotContain("the-token", row.AccessToken);
        var history = await New().AuditHistories.ToListAsync();
        Assert.NotEmpty(history);
        Assert.DoesNotContain(history, h => $"{h.OldValue}{h.NewValue}{h.Metadata}".Contains("secret-value") || $"{h.OldValue}{h.NewValue}{h.Metadata}".Contains("the-token"));
        Assert.DoesNotContain(history, h => h.FieldName is "ClientSecret" or "AccessToken");
    }

    [Fact]
    public async Task ProcoreIsSentTheSecretAsTyped()
    {
        await Sut().SaveConnectionAsync(Company, Input());

        var result = await Sut().TestConnectionAsync(Company);

        Assert.True(result.Success, result.Message);
        Assert.Contains($"client_secret={Secret}", _http.Forms.Single());
    }

    [Fact]
    public async Task WithoutAKey_NothingIsSaved_AndItSaysWhatIsMissing()
    {
        var error = await Assert.ThrowsAsync<SecretsKeyMissingException>(() => Sut(new ProcoreSecrets(null)).SaveConnectionAsync(Company, Input()));

        Assert.Contains("SECRETS_KEY", error.Message);
        Assert.Empty(await New().ProcoreConnections.ToListAsync());
    }

    [Fact]
    public async Task WithoutAKey_ATokenIsNotKept()
    {
        Plain(Company, Secret);

        Assert.True((await Sut(new ProcoreSecrets("too-short")).TestConnectionAsync(Company)).Success);

        Assert.Null((await Stored()).AccessToken);
    }

    [Fact]
    public void AValue_OpensOnlyForItsCompanyAndPurpose()
    {
        var sealedValue = _secrets.Seal(Company, ProcoreSecrets.ClientSecret, Secret);

        Assert.Equal(Secret, _secrets.Open(Company, ProcoreSecrets.ClientSecret, sealedValue));
        Assert.Null(_secrets.Open("other-co", ProcoreSecrets.ClientSecret, sealedValue));
        Assert.Null(_secrets.Open(Company, ProcoreSecrets.AccessToken, sealedValue));
    }

    [Fact]
    public async Task ASecretThatCannotBeOpened_AsksToConnectAgain()
    {
        await Sut().SaveConnectionAsync(Company, Input());
        var other = Sut(new ProcoreSecrets(NewKey), New());
        var connection = (await other.GetConnectionAsync(Company))!;

        Assert.True(other.NeedsReconnect(connection));
        var result = await other.TestConnectionAsync(Company);
        Assert.False(result.Success);
        Assert.Contains("connected again", result.Message);
        Assert.Empty(_http.Forms);
        Assert.False(Sut(db: New()).NeedsReconnect(connection));
    }

    [Fact]
    public async Task ARefusalOfProcore_DoesNotRepeatWhatItSent()
    {
        _http.Refuse = true;
        await Sut().SaveConnectionAsync(Company, Input());

        var result = await Sut().TestConnectionAsync(Company);

        Assert.False(result.Success);
        Assert.DoesNotContain(Secret, result.Message);
    }

    [Fact]
    public async Task Starting_SealsWhatWasStoredAsTyped_AndCanRunAgain()
    {
        if (TestDatabase.Server == null) return;
        Plain(Company, Secret, "the-token");
        Plain("second-co", "another-secret");

        await ProcoreSecretsUpgrade.AtStartAsync(New(), _secrets, message => Assert.Fail(message));
        var first = await Stored();
        await ProcoreSecretsUpgrade.AtStartAsync(New(), _secrets, message => Assert.Fail(message));

        Assert.DoesNotContain(Secret, first.ClientSecret);
        Assert.Equal(first.ClientSecret, (await Stored()).ClientSecret);
        Assert.Equal(Secret, _secrets.Open(Company, ProcoreSecrets.ClientSecret, first.ClientSecret));
        Assert.Equal("the-token", _secrets.Open(Company, ProcoreSecrets.AccessToken, first.AccessToken));
        Assert.Equal("another-secret", _secrets.Open("second-co", ProcoreSecrets.ClientSecret, (await Stored("second-co")).ClientSecret));
    }

    [Fact]
    public async Task SeveralCopiesStartingAtOnce_LoseNothing()
    {
        if (TestDatabase.Server == null) return;
        for (var i = 0; i < 10; i++) Plain($"co-{i}", $"secret-{i}", $"token-{i}");

        await Task.WhenAll(Enumerable.Range(0, 3).Select(_ => Task.Run(async () =>
        {
            using var db = New();
            await ProcoreSecretsUpgrade.AtStartAsync(db, _secrets, message => Assert.Fail(message));
        })));

        for (var i = 0; i < 10; i++)
        {
            var row = await Stored($"co-{i}");
            Assert.NotEqual($"secret-{i}", row.ClientSecret);
            Assert.Equal($"secret-{i}", _secrets.Open($"co-{i}", ProcoreSecrets.ClientSecret, row.ClientSecret));
            Assert.Equal($"token-{i}", _secrets.Open($"co-{i}", ProcoreSecrets.AccessToken, row.AccessToken));
        }
    }

    [Fact]
    public async Task AfterTheKeyChanges_StartingSealsWithTheNewOne()
    {
        if (TestDatabase.Server == null) return;
        await Sut().SaveConnectionAsync(Company, Input());

        await ProcoreSecretsUpgrade.AtStartAsync(New(), new ProcoreSecrets(NewKey, Key), message => Assert.Fail(message));

        Assert.Equal(Secret, new ProcoreSecrets(NewKey).Open(Company, ProcoreSecrets.ClientSecret, (await Stored()).ClientSecret));
    }

    [Fact]
    public async Task OldValuesInTheHistory_AreBlanked_AndTheRowsStay()
    {
        if (TestDatabase.Server == null) return;
        _db.Companies.Add(new Company { CompanyId = Company, Name = "A", Address = "", PhoneNumber = "", Email = "a@example.test", TimeZone = "UTC" });
        AuditHistory Row(string entity, string? field, string? metadata = null) => new()
        {
            Id = Guid.NewGuid(), CompanyId = Company, EntityName = entity, EntityId = "1", ActionType = "Updated",
            ActionDate = new DateTime(2026, 5, 4), UserId = "u1", UserName = "Olga", FieldName = field,
            OldValue = field == null ? null : "old", NewValue = field == null ? null : "new", Metadata = metadata,
        };
        var secret = Row("ProcoreConnection", "ClientSecret");
        var token = Row("ProcoreConnection", "AccessToken");
        var created = Row("ProcoreConnection", null, """{"ClientId":"client","ClientSecret":"s","AccessToken":"t"}""");
        var other = Row("ProcoreConnection", "ClientId");
        // jsonb can't hold this character, which anybody could have typed in a field.
        var odd = Row("ProcoreConnection", null, """{"ClientId":"a\u0000b","ClientSecret":"s"}""");
        _db.AuditHistories.AddRange(secret, token, created, other, odd);
        await _db.SaveChangesAsync();

        await ProcoreSecretsUpgrade.AtStartAsync(New(), _secrets, message => Assert.Fail(message));

        var rows = await New().AuditHistories.ToDictionaryAsync(a => a.Id);
        Assert.Equal((null, null, "Olga"), (rows[secret.Id].OldValue, rows[secret.Id].NewValue, rows[secret.Id].UserName));
        Assert.Null(rows[token.Id].NewValue);
        Assert.Equal("old", rows[other.Id].OldValue);
        using var metadata = System.Text.Json.JsonDocument.Parse(rows[created.Id].Metadata!);
        Assert.Equal("client", metadata.RootElement.GetProperty("ClientId").GetString());
        Assert.Equal(System.Text.Json.JsonValueKind.Null, metadata.RootElement.GetProperty("ClientSecret").ValueKind);
        Assert.Equal(System.Text.Json.JsonValueKind.Null, metadata.RootElement.GetProperty("AccessToken").ValueKind);
        Assert.DoesNotContain("\"s\"", rows[odd.Id].Metadata);
    }

    [Fact]
    public async Task TheApi_AnswersWithoutTheSecret_AndSaysWhenTheKeyIsMissing()
    {
        var mapper = new MapperConfiguration(c => c.AddProfile<MappingProfiles>()).CreateMapper();
        var controller = new ProcoreController(Sut(new ProcoreSecrets(null)), mapper, NullLogger<ProcoreController>.Instance);

        var result = await controller.SaveConnection(Company, Input());

        var refused = Assert.IsType<ObjectResult>(result.Result);
        Assert.Equal(503, refused.StatusCode);
        Assert.DoesNotContain(Secret, System.Text.Json.JsonSerializer.Serialize(refused.Value));
        Assert.Contains("secrets_key_missing", System.Text.Json.JsonSerializer.Serialize(refused.Value));
    }

    [Fact]
    public async Task Starting_Seals_EvenWhenTheHistoryCannotBeCleaned()
    {
        if (TestDatabase.Server == null) return;
        Plain(Company, Secret);
        await New().Database.ExecuteSqlRawAsync("DROP TABLE \"AuditHistories\"");
        var warnings = new List<string>();

        await ProcoreSecretsUpgrade.AtStartAsync(New(), _secrets, warnings.Add);

        Assert.NotEqual(Secret, (await Stored()).ClientSecret);
        Assert.Single(warnings);
    }

    [Theory]
    [InlineData("https://api.procore.com", true)]
    [InlineData("https://login.procore.com/oauth/token", true)]
    [InlineData("https://sandbox.procore.com", true)]
    [InlineData("https://LOGIN-SANDBOX.procore.com/oauth/token", true)]
    [InlineData("https://us02.procore.com", true)]
    [InlineData("https://procore.example.test/oauth/token", true)]
    [InlineData("http://api.procore.com", false)]
    [InlineData("https://api.procore.com:8443", false)]
    [InlineData("https://someone@api.procore.com", false)]
    [InlineData("https://api.procore.com.example.org", false)]
    [InlineData("https://elsewhere.example.org/oauth/token", false)]
    [InlineData("api.procore.com", false)]
    [InlineData("", false)]
    public void OnlyKnownAddresses_AreAccepted(string address, bool accepted) =>
        Assert.Equal(accepted, new ProcoreHosts(" procore.example.test , other.example.test").Allows(address));

    [Theory]
    [InlineData("https://elsewhere.example.org", null)]
    [InlineData(null, "https://elsewhere.example.org/oauth/token")]
    public async Task AnotherAddress_IsNotSaved(string? baseUrl, string? tokenUrl)
    {
        var input = Input();
        input.BaseUrl = baseUrl;
        input.TokenUrl = tokenUrl;

        var error = await Assert.ThrowsAsync<ProcoreException>(() => Sut().SaveConnectionAsync(Company, input));

        Assert.Equal("address_refused", error.Code);
        Assert.Empty(await New().ProcoreConnections.ToListAsync());
    }

    [Theory]
    [InlineData("https://api.procore.com", "https://elsewhere.example.org/oauth/token")]
    [InlineData("https://elsewhere.example.org", "https://login.procore.com/oauth/token")]
    public async Task AStoredAddressThatIsNotAccepted_GetsNothing(string baseUrl, string tokenUrl)
    {
        var connection = Plain(Company, Secret, "the-token");
        (connection.BaseUrl, connection.TokenUrl) = (baseUrl, tokenUrl);
        await _db.SaveChangesAsync();

        var result = await Sut(db: New()).TestConnectionAsync(Company);

        Assert.False(result.Success);
        Assert.Equal("address_refused", result.Code);
        Assert.Empty(_http.Forms);
    }

    [Theory]
    [InlineData("client-2", null, null)]
    [InlineData("client", "https://sandbox.procore.com", null)]
    [InlineData("client", null, "https://login-sandbox.procore.com/oauth/token")]
    public async Task ChangingWhereTheSecretGoes_AsksForItAgain(string clientId, string? baseUrl, string? tokenUrl)
    {
        await Sut().SaveConnectionAsync(Company, Input());
        var input = Input(null);
        (input.ClientId, input.BaseUrl, input.TokenUrl) = (clientId, baseUrl, tokenUrl);

        var error = await Assert.ThrowsAsync<ProcoreException>(() => Sut(db: New()).SaveConnectionAsync(Company, input));
        Assert.Equal("secret_needed", error.Code);
        Assert.Equal("client", (await Stored()).ClientId);

        input.ClientSecret = Secret;
        await Sut(db: New()).SaveConnectionAsync(Company, input);
        Assert.Equal(clientId, (await Stored()).ClientId);
    }

    [Fact]
    public async Task SavingWithoutChangingThose_KeepsTheSecret()
    {
        await Sut().SaveConnectionAsync(Company, Input());
        var input = Input(null);
        (input.BaseUrl, input.TokenUrl, input.Enabled) = ("https://api.procore.com/", "https://login.procore.com/oauth/token", false);

        await Sut(db: New()).SaveConnectionAsync(Company, input);

        Assert.False((await Stored()).Enabled);
    }

    [Fact]
    public void RedirectsAreNotFollowed()
    {
        using var services = new ServiceCollection().AddProcoreClient().BuildServiceProvider();

        var handler = services.GetRequiredService<IHttpMessageHandlerFactory>().CreateHandler("procore");
        while (handler is DelegatingHandler wrapper) handler = wrapper.InnerHandler!;

        Assert.False(Assert.IsType<HttpClientHandler>(handler).AllowAutoRedirect);
    }

    [Fact]
    public void SpacesAroundAKey_AreNotPartOfIt()
    {
        var sealedValue = _secrets.Seal(Company, ProcoreSecrets.ClientSecret, Secret);

        Assert.Equal(Secret, new ProcoreSecrets($"  {Key}\n").Open(Company, ProcoreSecrets.ClientSecret, sealedValue));
        Assert.Equal(Secret, new ProcoreSecrets(NewKey, $" {Key} ").Open(Company, ProcoreSecrets.ClientSecret, sealedValue));
    }

    [Fact]
    public async Task WithoutTheKey_ItDoesNotAskTheOfficeForTheSecret()
    {
        await Sut().SaveConnectionAsync(Company, Input());
        var sut = Sut(new ProcoreSecrets(null), New());
        var connection = (await sut.GetConnectionAsync(Company))!;

        Assert.True(sut.ServerKeyMissing);
        Assert.False(sut.NeedsReconnect(connection));
        Assert.Equal("secrets_key_missing", (await sut.TestConnectionAsync(Company)).Code);
    }

    [Fact]
    public async Task ATokenAskedForBeforeTheOfficeSaved_IsNotKept()
    {
        await Sut().SaveConnectionAsync(Company, Input());
        _http.Meanwhile = () => Sut(db: New()).SaveConnectionAsync(Company, Input("second-secret-value-456"));

        await Sut(db: New()).TestConnectionAsync(Company);

        Assert.Null((await Stored()).AccessToken);
    }

    [Fact]
    public async Task ATokenKeptWhileTheOfficeWasSaving_IsDropped()
    {
        await Sut().SaveConnectionAsync(Company, Input());
        var office = New();
        await Sut(db: office).GetConnectionAsync(Company);
        await Sut(db: New()).TestConnectionAsync(Company);

        await Sut(db: office).SaveConnectionAsync(Company, Input("second-secret-value-456"));

        Assert.Null((await Stored()).AccessToken);
    }

    private sealed class TokenEndpoint : HttpMessageHandler
    {
        public List<string> Forms { get; } = new();
        public bool Refuse { get; set; }
        public Func<Task>? Meanwhile { get; set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var form = await request.Content!.ReadAsStringAsync(cancellationToken);
            Forms.Add(form);
            if (Meanwhile is { } meanwhile) await meanwhile();
            return Refuse
                ? new HttpResponseMessage(HttpStatusCode.Unauthorized) { Content = new StringContent($"refused: {Uri.UnescapeDataString(form)}") }
                : new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("""{"access_token":"the-token","expires_in":3600}""") };
        }
    }
}
