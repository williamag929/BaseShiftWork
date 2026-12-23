using System.Security.Cryptography;
using Microsoft.AspNetCore.Identity;
using ShiftWork.Api.DTOs;
using ShiftWork.Api.Models;
using ShiftWork.Api.Services.Accounts;
using ShiftWork.Api.Tests.TestHelpers;
using Xunit;
using static ShiftWork.Api.Tests.TestHelpers.AccountsWorld;

namespace ShiftWork.Api.Tests.Accounts;

public class SecondStepTests : IDisposable
{
    private readonly AccountsWorld _w = new();
    private readonly Account _ana;
    private readonly long _step = DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 30;
    private string _secret = "";
    private IReadOnlyList<string> _recovery = Array.Empty<string>();
    private ISecondStepService Sut => _w.Get<ISecondStepService>();

    public SecondStepTests() => _ana = _w.Account("ana@x.com");
    public void Dispose() => _w.Dispose();

    /// <summary>What an authenticator app shows. Identity reads the real clock. Here it stays at the start of the test, so a slow run does not move to the next code.</summary>
    private string App(int stepsAway = 0)
    {
        const string alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
        var bits = string.Concat(_secret.Select(c => Convert.ToString(alphabet.IndexOf(c), 2).PadLeft(5, '0')));
        var key = Enumerable.Range(0, bits.Length / 8).Select(i => Convert.ToByte(bits.Substring(i * 8, 8), 2)).ToArray();
        var step = BitConverter.GetBytes(_step + stepsAway).Reverse().ToArray();
        var hash = HMACSHA1.HashData(key, step);
        var o = hash[^1] & 15;
        var number = ((hash[o] & 127) << 24) | (hash[o + 1] << 16) | (hash[o + 2] << 8) | hash[o + 3];
        return (number % 1_000_000).ToString("D6");
    }

    private async Task TurnOn()
    {
        var setup = (SecondStepSetup)(await Sut.StartAsync(_ana.Id, Password)).Body!;
        _secret = setup.Secret;
        Assert.Equal($"otpauth://totp/Loqzen:ana%40x.com?secret={_secret}&issuer=Loqzen&digits=6", setup.Uri);
        Assert.Equal(400, (await Sut.ConfirmAsync(_ana.Id, null, "000")).Status);
        _recovery = ((RecoveryCodes)(await Sut.ConfirmAsync(_ana.Id, null, App())).Body!).Codes;
    }

    private async Task<string> Ticket() => ((SecondStepNeeded)(await _w.Accounts.SignInAsync(new SignInRequest("ana@x.com", Password, "web", "Chrome", true), null)).Body!).Ticket;
    private async Task<int> Enter(string ticket, string code) => (await Sut.SignInAsync(ticket, code, null)).Status;

    [Fact]
    public async Task SignIn_AsksForTheCode_AndEachCodeWorksOnce()
    {
        await TurnOn();
        Assert.Equal(10, _recovery.Count);
        var ticket = await Ticket();
        Assert.Empty(_w.Db.AccountSessions);
        Assert.Equal(400, await Enter(ticket, App()));     // already used to turn it on
        Assert.Equal(200, await Enter(ticket, App(1)));
        Assert.Equal(("web", true, "Chrome"), (_w.Db.AccountSessions.Single().Client, _w.Db.AccountSessions.Single().Remember, _w.Db.AccountSessions.Single().Device));
        Assert.Equal(401, await Enter(ticket, App(2)));
    }

    [Fact]
    public async Task AfterFiveTries_ThePasswordIsNeededAgain()
    {
        await TurnOn();
        var ticket = await Ticket();
        for (var i = 0; i < 5; i++) Assert.Equal(400, await Enter(ticket, "12345"));
        Assert.Equal(401, await Enter(ticket, App(1)));
    }

    [Fact]
    public async Task GuessingCodes_WithTheRightPassword_LocksTheAccount()
    {
        await TurnOn();
        for (var i = 0; i < 5; i++) Assert.Equal(400, await Enter(await Ticket(), "12345"));
        Assert.Equal(429, (await _w.Accounts.SignInAsync(new SignInRequest("ana@x.com", Password), null)).Status);
        _w.Clock.Advance(TimeSpan.FromMinutes(5));
        Assert.Equal(200, await Enter(await Ticket(), App(1)));
        Assert.Equal(0, _w.Db.Users.Single().LockoutRound);
    }

    [Fact]
    public async Task TurningItOn_NeedsThePassword_AndAProvenMailbox_AndEndsOtherSessions()
    {
        Assert.Equal(403, (await Sut.StartAsync(_ana.Id, "wrong-password")).Status);
        _ana.EmailConfirmed = false;
        await _w.Db.SaveChangesAsync();
        Assert.Equal(409, (await Sut.StartAsync(_ana.Id, Password)).Status);
        _ana.EmailConfirmed = true;
        await _w.SignIn("ana@x.com");
        await TurnOn();
        Assert.NotNull(_w.Db.AccountSessions.Single().EndedAt);
    }

    [Fact]
    public async Task Ticket_Expires()
    {
        await TurnOn();
        var ticket = await Ticket();
        _w.Clock.Advance(TimeSpan.FromMinutes(5));
        Assert.Equal(401, await Enter(ticket, App(1)));
    }

    [Fact]
    public async Task RecoveryCode_WorksOnce()
    {
        await TurnOn();
        Assert.Equal(200, await Enter(await Ticket(), _recovery[0]));
        Assert.Equal(400, await Enter(await Ticket(), _recovery[0]));
    }

    [Fact]
    public async Task Disable_NeedsPasswordAndCode()
    {
        await TurnOn();
        Assert.Equal(409, (await Sut.StartAsync(_ana.Id, Password)).Status);
        Assert.Equal(403, (await Sut.DisableAsync(_ana.Id, "wrong-password", App(1))).Status);
        Assert.Equal(400, (await Sut.DisableAsync(_ana.Id, Password, "12345")).Status);
        Assert.Equal(204, (await Sut.DisableAsync(_ana.Id, Password, App(1))).Status);
        await _w.SignIn("ana@x.com");
    }

    [Fact]
    public async Task AReset_KeepsTheSecondStep()
    {
        await TurnOn();
        await _w.Accounts.ForgotPasswordAsync("ana@x.com");
        await _w.Accounts.ResetPasswordAsync(_w.Mail.Last("reset").Token, Other);
        Assert.IsType<SecondStepNeeded>((await _w.Accounts.SignInAsync(new SignInRequest("ana@x.com", Other), null)).Body);
    }
}
