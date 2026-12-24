using Amazon.S3;
using Amazon.S3.Model;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using ShiftWork.Api.Data;
using ShiftWork.Api.DTOs;
using ShiftWork.Api.Helpers;
using ShiftWork.Api.Models;
using ShiftWork.Api.Services;
using ShiftWork.Api.Services.Accounts;
using ShiftWork.Api.Tests.Billing;
using ShiftWork.Api.Tests.TestHelpers;
using Xunit;
using static ShiftWork.Api.Tests.TestHelpers.AccountsWorld;

namespace ShiftWork.Api.Tests.Accounts;

public sealed class FakeDepartureNotices : IDepartureNotices
{
    public List<Departure> Told { get; } = new();
    public string? FailFor { get; set; }
    public int Failed { get; private set; }
    public Task? Hold { get; set; }

    public async Task TellAsync(IReadOnlyList<Departure> departures)
    {
        if (Hold != null) await Hold;
        if (departures.Any(d => d.CompanyId == FailFor))
        {
            Failed++;
            throw new InvalidOperationException("push is down");
        }
        Told.AddRange(departures);
    }
}

/// <summary>Deleting an account erases what is the person's and keeps what is the company's payroll record.</summary>
public class AccountDeletionTests : IDisposable
{
    private const string Email = "ana@x.com", Phone = "+1 555 0100", Coordinates = "40.712800,-74.006000";
    private const string PunchPhoto = "https://shiftwork-photos.s3.us-east-1.amazonaws.com/punch-ana.jpg";
    private const string Face = "https://shiftwork-photos.s3.us-east-1.amazonaws.com/face-ana.jpg";

    private readonly FakeStripeGateway _stripe = new();
    private readonly FakeDepartureNotices _notices = new();
    private readonly Mock<IAmazonS3> _s3 = new();
    private readonly List<string> _removed = new();
    private bool _storageFails;
    private AccountsWorld? _world;
    private AccountsWorld _w => _world ??= Build();
    public void Dispose() => _world?.Dispose();

    private AccountsWorld Build()
    {
        _s3.Setup(s => s.DeleteObjectAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns((string bucket, string key, CancellationToken _) =>
            {
                if (_storageFails) throw new AmazonS3Exception("down");
                _removed.Add($"{bucket}/{key}");
                return Task.FromResult(new DeleteObjectResponse());
            });
        return new AccountsWorld(services =>
        {
            // As Program.cs has it, so the test sees what the audit history would really keep.
            services.AddSingleton<IHttpContextAccessor, HttpContextAccessor>().AddScoped<IInterceptor, AuditInterceptor>();
            services.AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["AWS_S3_BUCKET_NAME"] = "documents" }).Build());
            services.AddSingleton(_s3.Object).AddSingleton<IStripeGateway>(_stripe).AddSingleton<IDepartureNotices>(_notices);
            services.AddSingleton(new StripeSettings { SecretKey = "sk_test" });
            services.AddSingleton<Microsoft.Extensions.Hosting.IHostEnvironment>(new Microsoft.Extensions.Hosting.Internal.HostingEnvironment { EnvironmentName = "Production" });
            services.AddScoped<IPlanService, PlanService>().AddScoped<IBillingService, BillingService>();
            services.AddScoped<IFileDeletions, FileDeletions>().AddScoped<IAccountDeletionService, AccountDeletionService>();
            services.AddSingleton<MaintenanceSignal>().AddScoped<IAfterDeletion, AfterDeletion>();
        });
    }

    private IAccountDeletionService Sut => _w.Get<IAccountDeletionService>();
    /// <summary>Deletes, and then does what the server does in the background.</summary>
    private async Task<int> Delete(Account account, string password = Password, string? code = null)
    {
        var status = (await Sut.DeleteAsync(account.Id, password, code)).Status;
        await Afterwards();
        return status;
    }

    private async Task Afterwards()
    {
        using var later = _w.NewRequest();
        await later.ServiceProvider.GetRequiredService<IAfterDeletion>().RunDueAsync();
    }
    private async Task<DeletionPreview> Preview(Account account) => (DeletionPreview)(await Sut.PreviewAsync(account.Id)).Body!;

    /// <summary>Ana, employee 3 of company A, with a little of everything.</summary>
    private Account Ana()
    {
        var account = _w.Account(Email);
        _w.Account("boss@x.com");
        _w.User("boss", "A", "boss@x.com", Admin);
        var person = _w.Person(30, "A", Email, "phone pass", account.Id);
        person.PhoneNumber = Phone;
        person.Address = "1 Main St";
        person.City = "Queens";
        person.Pin = "4321";
        person.PhotoUrl = Face;
        person.ExternalCode = "E-7";
        person.EmployeeNumber = "00030";
        person.PreferredLanguage = "es";
        _w.User("ana", "A", Email, Employee, account.Id, 30);
        _w.Db.SaveChanges();
        return account;
    }

    private Guid Punch(int person, string type, DateTime at, string? photo = null)
    {
        var punch = new ShiftEvent { EventLogId = Guid.NewGuid(), CompanyId = "A", PersonId = person, EventType = type, EventDate = at, GeoLocation = Coordinates, KioskDevice = "Pixel 8 of Ana", PhotoUrl = photo, CreatedAt = at };
        _w.Db.ShiftEvents.Add(punch);
        _w.Db.SaveChanges();
        return punch.EventLogId;
    }

    private static readonly DateTime Monday = new(2027, 1, 25, 13, 0, 0, DateTimeKind.Utc);

    [PostgresFact]
    public async Task WrongPassword_DeletesNothing()
    {
        var ana = Ana();
        Assert.Equal(403, await Delete(ana, Other));
        Assert.Equal(Email, _w.Db.Persons.AsNoTracking().Single(p => p.PersonId == 30).Email);
        Assert.Contains(_w.Db.Users.AsNoTracking(), a => a.Id == ana.Id);
    }

    [PostgresFact]
    public async Task WithASecondStep_ThePasswordAloneIsNotEnough()
    {
        var ana = Ana();
        ana.TwoFactorEnabled = true;
        _w.Db.SaveChanges();
        Assert.Equal(400, await Delete(ana));
        Assert.Equal(400, await Delete(ana, Password, "000000"));
        Assert.Contains(_w.Db.Users.AsNoTracking(), a => a.Id == ana.Id);
    }

    [PostgresFact]
    public async Task WhatIsThePersonsGoes_AndThePayrollRecordStays()
    {
        var ana = Ana();
        await _w.SignIn(Email);
        var clockIn = Punch(30, "clockin", Monday, PunchPhoto);
        Punch(30, "clockout", Monday.AddHours(8));
        _w.Db.TimeOffRequests.AddRange(
            new TimeOffRequest { TimeOffRequestId = 1, CompanyId = "A", PersonId = 30, Type = "Sick", Status = "Approved", Reason = "surgery", ApprovalNotes = "get well after surgery", HoursRequested = 8, StartDate = Monday, EndDate = Monday },
            new TimeOffRequest { TimeOffRequestId = 2, CompanyId = "A", PersonId = 30, Status = "Pending", Reason = "clinic", StartDate = Monday.AddDays(30), EndDate = Monday.AddDays(30) });
        _w.Db.Credentials.Add(new Credential { CredentialId = Guid.NewGuid(), CompanyId = "A", PersonId = 30, Name = "OSHA 30", CredentialNumber = "998877", ExpiryDate = Monday.AddYears(1), DocumentUrl = "credentials/A/30/x/OSHA_30" });
        _w.Db.DeviceTokens.Add(new DeviceToken { CompanyId = "A", PersonId = 30, Token = "ExponentPushToken[ana]", Platform = "android" });
        _w.Db.Invitations.Add(new Invitation { InvitationId = Guid.NewGuid(), CompanyId = "B", PersonId = 99, Email = Email, Hash = "h1", CreatedAt = Monday, ExpiresAt = Monday.AddYears(1) });
        _w.Db.SignInEvents.Add(new SignInEvent { Email = Email, Result = "unknown", Device = "Pixel", Address = "8.8.8.8", At = Monday });
        _w.Db.AuditHistories.Add(new AuditHistory { Id = Guid.NewGuid(), CompanyId = "A", EntityName = "Person", EntityId = "30", ActionType = "Updated", ActionDate = Monday, UserId = "uid-ana", UserName = Email, FieldName = "PhoneNumber", OldValue = "+1 555 0199", NewValue = Phone });
        // The database had not given the id yet when the history of the creation was written.
        _w.Db.AuditHistories.Add(new AuditHistory { Id = Guid.NewGuid(), CompanyId = "A", EntityName = "Person", EntityId = "-2147482647", ActionType = "Created", ActionDate = Monday, UserId = "boss", Metadata = $$"""{"Name":"P30","Email":"{{Email}}","Address":"9 Old Rd"}""" });
        _w.Db.SaveChanges();

        Assert.Equal(204, await Delete(ana));

        var person = _w.Db.Persons.AsNoTracking().Single(p => p.PersonId == 30);
        Assert.Equal(("P30", "E-7", "Inactive"), (person.Name, person.ExternalCode, person.Status));
        Assert.Equal("00030", person.EmployeeNumber);
        Assert.Equal("", person.Email);
        Assert.All(new[] { person.PhoneNumber, person.Address, person.City, person.Pin, person.PhotoUrl, person.PasswordHash, person.PreferredLanguage }, Assert.Null);
        Assert.Null(person.AccountId);

        var punch = _w.Db.ShiftEvents.AsNoTracking().Single(e => e.EventLogId == clockIn);
        Assert.Equal((Monday.Ticks, "clockin"), (punch.EventDate.Ticks, punch.EventType));
        Assert.All(new[] { punch.GeoLocation, punch.KioskDevice, punch.PhotoUrl }, Assert.Null);

        var timeOff = _w.Db.TimeOffRequests.AsNoTracking().OrderBy(t => t.TimeOffRequestId).ToList();
        Assert.Equal(("Approved", 8m), (timeOff[0].Status, timeOff[0].HoursRequested!.Value));
        Assert.Equal("Cancelled", timeOff[1].Status);
        Assert.All(timeOff, t => Assert.Null(t.Reason));
        Assert.All(timeOff, t => Assert.Null(t.ApprovalNotes));

        Assert.Empty(_w.Db.Credentials);
        Assert.Empty(_w.Db.DeviceTokens);
        Assert.Empty(_w.Db.Invitations);
        Assert.Empty(_w.Db.AccountSessions);
        Assert.DoesNotContain(_w.Db.Users.AsNoTracking(), a => a.Id == ana.Id);
        Assert.All(_w.Db.SignInEvents.AsNoTracking().ToList(), e => { Assert.Equal("", e.Email); Assert.Null(e.Address); Assert.Null(e.Device); });
        var user = _w.Db.CompanyUsers.AsNoTracking().Single(u => u.CompanyUserId == "ana");
        Assert.Equal(("", false), (user.Email, user.IsActive));
        Assert.Null(user.AccountId);
        Assert.DoesNotContain(_w.Db.UserRoles.AsNoTracking(), r => r.CompanyUserId == "ana");
        Assert.DoesNotContain(_w.Db.CompanyUserProfiles.AsNoTracking(), r => r.CompanyUserId == "ana");

        var audit = string.Join("\n", _w.Db.AuditHistories.AsNoTracking().Where(a => a.CompanyId == "A").ToList().Select(a => $"{a.UserName}|{a.OldValue}|{a.NewValue}|{a.Metadata}"));
        Assert.All(new[] { Email, "555 0100", "555 0199", Coordinates, "surgery", "clinic", "998877", "punch-ana", "face-ana", "1 Main St", "9 Old Rd" }, secret => Assert.DoesNotContain(secret, audit));

        Assert.Equal(Email, _w.Mail.Last("account_deleted").To);
        Assert.Equal(("A", "P30"), (_notices.Told.Single().CompanyId, _notices.Told.Single().Name));
        Assert.Equal(new[] { "documents/credentials/A/30/x/OSHA_30", "shiftwork-photos/face-ana.jpg", "shiftwork-photos/punch-ana.jpg" }, _removed.Order());
        Assert.Empty(_w.Db.PendingFileDeletions);

        Assert.Equal(204, await Delete(ana)); // asked again, nothing left to do
    }

    [PostgresFact]
    public async Task EveryCompanyOfTheAccount_IsErased()
    {
        var ana = Ana();
        _w.Person(40, "B", Email, account: ana.Id);
        Assert.Equal(204, await Delete(ana));
        Assert.All(_w.Db.Persons.AsNoTracking().Where(p => p.PersonId == 30 || p.PersonId == 40).ToList(), p => Assert.Equal(("", "Inactive"), (p.Email, p.Status)));
        Assert.Equal(new[] { "A", "B" }, _notices.Told.Select(t => t.CompanyId).Order());
    }

    [PostgresFact]
    public async Task APhotoSomebodyElseShows_IsNotRemoved()
    {
        var ana = Ana();
        _w.Person(31, "A", "luis@x.com").PhotoUrl = Face + "?signed=1";
        _w.Db.SaveChanges();
        Assert.Equal(204, await Delete(ana));
        Assert.DoesNotContain("shiftwork-photos/face-ana.jpg", _removed);
    }

    [PostgresFact]
    public async Task AFileThatCannotBeRemoved_IsKeptAndTriedAgain()
    {
        var ana = Ana();
        _storageFails = true;
        Assert.Equal(204, await Delete(ana));
        Assert.Equal((1, "face-ana.jpg"), (_w.Db.PendingFileDeletions.AsNoTracking().Single().Attempts, _w.Db.PendingFileDeletions.AsNoTracking().Single().Key));
        _storageFails = false;
        _w.Clock.Advance(TimeSpan.FromDays(2));
        using var later = _w.NewRequest();
        await later.ServiceProvider.GetRequiredService<IFileDeletions>().RunDueAsync();
        Assert.Empty(_w.Db.PendingFileDeletions.AsNoTracking().ToList());
    }

    [PostgresFact]
    public async Task SomebodyClockedIn_ClocksOutFirst()
    {
        var ana = Ana();
        Punch(30, "clockin", Monday);
        Punch(30, "break_start", Monday.AddHours(2));
        Assert.Equal("clocked_in", (await Preview(ana)).Blockers.Single().Code);
        Assert.Equal(409, await Delete(ana));
        Punch(30, "clockout", Monday.AddHours(3));
        Assert.Empty((await Preview(ana)).Blockers);
        Assert.Equal(204, await Delete(ana));
    }

    [PostgresFact]
    public async Task TheOnlyAdminOfOthers_MakesSomebodyAdminFirst()
    {
        var ana = _w.Account(Email);
        _w.User("ana", "A", Email, Admin, ana.Id);
        _w.Person(31, "A", "luis@x.com");
        var preview = await Preview(ana);
        Assert.Equal(("only_admin", "Techos Peña"), (preview.Blockers.Single().Code, preview.Blockers.Single().CompanyName));
        Assert.Equal(409, await Delete(ana));
        _w.User("luis", "A", "luis@x.com", Admin, person: 31);
        Assert.Equal(204, await Delete(ana));
        Assert.Null(_w.Db.Companies.AsNoTracking().Single(c => c.CompanyId == "A").ClosedAt);
    }

    private Account Alone()
    {
        var ana = _w.Account(Email);
        _w.User("ana", "A", Email, Admin, ana.Id);
        var company = _w.Db.Companies.Single(c => c.CompanyId == "A");
        company.StripeSubscriptionId = "sub_1";
        company.SubscriptionStatus = "active";
        _w.Db.KioskDevices.Add(new KioskDevice { CompanyId = "A", Name = "Door", KeyHash = "k", CreatedAt = Monday });
        _w.Db.SaveChanges();
        _stripe.Subscriptions["sub_1"] = new StripeSubscriptionSnapshot("sub_1", "cus_A", "active", null, null);
        return ana;
    }

    [PostgresFact]
    public async Task TheOnlyAdminAlone_ClosesTheCompanyAndEndsItsSubscription()
    {
        var ana = Alone();
        var preview = await Preview(ana);
        Assert.Equal(new[] { "Techos Peña" }, preview.ClosingCompanies);
        Assert.Empty(preview.Blockers);

        Assert.Equal(204, await Delete(ana));

        Assert.Equal(new[] { "sub_1" }, _stripe.Cancelled);
        var company = _w.Db.Companies.AsNoTracking().Single(c => c.CompanyId == "A");
        Assert.NotNull(company.ClosedAt);
        Assert.Equal("canceled", company.SubscriptionStatus);
        Assert.NotNull(_w.Db.KioskDevices.AsNoTracking().Single().RevokedAt);
    }

    [PostgresFact]
    public async Task WhenStripeDoesNotCancel_NothingIsDeleted()
    {
        var ana = Alone();
        _stripe.FailCancel = new Stripe.StripeException("down");
        var result = await Sut.DeleteAsync(ana.Id, Password, null);
        Assert.Equal((502, "subscription_not_cancelled"), (result.Status, ((AccountError)result.Body!).Code));
        Assert.Contains(_w.Db.Users.AsNoTracking(), a => a.Id == ana.Id);
        Assert.Null(_w.Db.Companies.AsNoTracking().Single(c => c.CompanyId == "A").ClosedAt);
    }

    [PostgresFact]
    public async Task FilesAndNotices_WaitForTheBackground_AndAreNotLost()
    {
        var ana = Ana();
        Assert.Equal(204, (await Sut.DeleteAsync(ana.Id, Password, null)).Status);
        Assert.Empty(_removed);
        Assert.Empty(_notices.Told);
        Assert.Equal(("A", "P30"), (_w.Db.PendingDepartureNotices.AsNoTracking().Single().CompanyId, _w.Db.PendingDepartureNotices.AsNoTracking().Single().Name));

        await Afterwards();
        Assert.Contains("shiftwork-photos/face-ana.jpg", _removed);
        Assert.Single(_notices.Told);
        Assert.Empty(_w.Db.PendingDepartureNotices.AsNoTracking().ToList());
    }

    [PostgresFact]
    public async Task APunchBeingSavedAtThatMoment_IsNotMissed()
    {
        var ana = Ana();
        using var tablet = _w.NewRequest();
        var db = tablet.ServiceProvider.GetRequiredService<ShiftWorkContext>();
        await using var held = await DevicePunches.LockAsync(db, "A", 30);
        db.ShiftEvents.Add(new ShiftEvent { EventLogId = Guid.NewGuid(), CompanyId = "A", PersonId = 30, EventType = "clockin", EventDate = Monday, GeoLocation = Coordinates, CreatedAt = Monday });
        await db.SaveChangesAsync();

        var deleting = Task.Run(() => Sut.DeleteAsync(ana.Id, Password, null));
        await Task.Delay(2000);
        Assert.False(deleting.IsCompleted);
        await held!.CommitAsync();

        Assert.Equal(409, (await deleting).Status);
    }

    [PostgresFact]
    public async Task APunchThatArrivesLater_KeepsItsHoursAndNothingElse()
    {
        var ana = Ana();
        _w.Db.KioskQuestions.AddRange(
            new KioskQuestion { KioskQuestionId = 1, CompanyId = "A", QuestionText = "Fit to work?", QuestionType = "yes_no" },
            new KioskQuestion { KioskQuestionId = 2, CompanyId = "A", QuestionText = "Anything?", QuestionType = "text" });
        _w.Db.SaveChanges();
        Assert.Equal(204, await Delete(ana));

        using var later = _w.NewRequest();
        var db = later.ServiceProvider.GetRequiredService<ShiftWorkContext>();
        var id = Guid.NewGuid();
        db.ShiftEvents.Add(new ShiftEvent { EventLogId = id, CompanyId = "A", PersonId = 30, EventType = "clockin", EventDate = Monday, GeoLocation = Coordinates, KioskDevice = "Door", PhotoUrl = PunchPhoto + "?sig=1", CreatedAt = Monday });
        await KioskAnswers.AddAsync(db, "A", id, new[] { new GivenAnswer(1, "No"), new GivenAnswer(2, "my back hurts") });
        db.KioskRefusedPunches.Add(new KioskRefusedPunch { CompanyId = "A", PersonId = 30, EventLogId = Guid.NewGuid(), EventType = "clockout", EventDate = Monday, GeoLocation = Coordinates, KioskDevice = "Door", PhotoUrl = PunchPhoto, AnswersJson = """[{"KioskQuestionId":2,"AnswerText":"my back hurts"}]""", Tablet = "t", Reason = "inactive", RecordedAt = Monday });
        await db.SaveChangesAsync();

        var punch = _w.Db.ShiftEvents.AsNoTracking().Single(e => e.EventLogId == id);
        Assert.Equal((Monday.Ticks, "clockin"), (punch.EventDate.Ticks, punch.EventType));
        Assert.All(new[] { punch.GeoLocation, punch.KioskDevice, punch.PhotoUrl }, Assert.Null);
        var refused = _w.Db.KioskRefusedPunches.AsNoTracking().Single();
        Assert.All(new[] { refused.GeoLocation, refused.KioskDevice, refused.PhotoUrl }, Assert.Null);
        Assert.DoesNotContain("back hurts", refused.AnswersJson);
        Assert.Equal(new[] { "No", KioskAnswers.Erased }, _w.Db.KioskAnswers.AsNoTracking().OrderBy(a => a.KioskQuestionId).Select(a => a.AnswerText).ToList());

        await Afterwards();
        Assert.Contains("shiftwork-photos/punch-ana.jpg", _removed);
        Assert.Empty(_w.Db.PendingFileDeletions.AsNoTracking().ToList());
    }

    [PostgresFact]
    public async Task ALatePunchNamingSomebodyElsesPhoto_DoesNotRemoveIt()
    {
        var ana = Ana();
        const string theirs = "https://shiftwork-photos.s3.us-east-1.amazonaws.com/luis.jpg";
        _w.Person(31, "A", "luis@x.com").PhotoUrl = theirs;
        _w.Db.SaveChanges();
        Assert.Equal(204, await Delete(ana));
        Punch(30, "clockin", Monday, theirs);
        await Afterwards();
        Assert.DoesNotContain("shiftwork-photos/luis.jpg", _removed);
        Assert.Empty(_w.Db.PendingFileDeletions.AsNoTracking().ToList());
    }

    [PostgresFact]
    public async Task APhotoReplacedBefore_IsRemovedToo()
    {
        var ana = Ana();
        const string old = "https://shiftwork-photos.s3.us-east-1.amazonaws.com/old-face.jpg";
        _w.Db.AuditHistories.Add(new AuditHistory { Id = Guid.NewGuid(), CompanyId = "A", EntityName = "Person", EntityId = "30", ActionType = "Updated", ActionDate = Monday, UserId = "u", FieldName = "PhotoUrl", OldValue = old, NewValue = Face });
        _w.Db.SaveChanges();
        Assert.Equal(204, await Delete(ana));
        Assert.Contains("shiftwork-photos/old-face.jpg", _removed);
    }

    [PostgresFact]
    public async Task APhotoAnotherCompanyShows_IsNotRemoved()
    {
        var ana = Ana();
        _w.Person(50, "B", "sam@x.com").PhotoUrl = Face;
        _w.Db.SaveChanges();
        Assert.Equal(204, await Delete(ana));
        Assert.DoesNotContain("shiftwork-photos/face-ana.jpg", _removed);
    }

    private Guid History(string company, string entity, string id, string? field, string? old, string? metadata = null)
    {
        var row = new AuditHistory { Id = Guid.NewGuid(), CompanyId = company, EntityName = entity, EntityId = id, ActionType = "Updated", ActionDate = Monday, UserId = "boss", FieldName = field, OldValue = old, Metadata = metadata };
        _w.Db.AuditHistories.Add(row);
        _w.Db.SaveChanges();
        return row.Id;
    }

    private AuditHistory Row(Guid id) => _w.Db.AuditHistories.AsNoTracking().Single(a => a.Id == id);

    [PostgresFact]
    public async Task ACompanyNeverJoined_KeepsItsHistory()
    {
        var ana = Ana();
        var theirs = History("B", "Schedule", "1", "Notes", $"ask {Email}");
        Assert.Equal(204, await Delete(ana));
        Assert.Equal($"ask {Email}", Row(theirs).OldValue);
    }

    [PostgresFact]
    public async Task AnAddressNeverConfirmed_ErasesNothingByItself()
    {
        var account = _w.Account(Email, confirmed: false);
        _w.Person(30, "A", Email, account: account.Id);
        _w.Person(32, "A", Email);
        _w.Db.Invitations.Add(new Invitation { InvitationId = Guid.NewGuid(), CompanyId = "B", PersonId = 99, Email = Email, Hash = "h1", CreatedAt = Monday, ExpiresAt = Monday.AddYears(1) });
        _w.Db.SignInEvents.Add(new SignInEvent { Email = Email, Result = "unknown", Device = "Pixel", At = Monday });
        _w.Db.SaveChanges();
        var history = History("A", "Schedule", "1", "Notes", $"ask {Email}");

        Assert.Equal(204, await Delete(account));

        Assert.Single(_w.Db.Invitations.AsNoTracking().ToList());
        Assert.Equal(Email, _w.Db.SignInEvents.AsNoTracking().Single().Email);
        Assert.Equal(Email, _w.Db.Persons.AsNoTracking().Single(p => p.PersonId == 32).Email);
        Assert.Equal($"ask {Email}", Row(history).OldValue);
    }

    [PostgresFact]
    public async Task TheHistoryOfSomebodyElsesRecord_IsNotChanged()
    {
        var ana = Ana();
        _w.Person(31, "A", "luis@x.com");
        // Luis's address was typed as hers once.
        var changed = History("A", "Person", "31", "Email", Email);
        var created = History("A", "Person", "31", null, null, $$"""{"Name":"P31","Email":"{{Email}}","Address":"5 Elm"}""");
        Assert.Equal(204, await Delete(ana));
        Assert.Equal(Email, Row(changed).OldValue);
        Assert.Contains("5 Elm", Row(created).Metadata);
        Assert.Contains(Email, Row(created).Metadata);
    }

    // An owner may have registered somebody with the owner's own address: that record is another person's.
    [PostgresFact]
    public async Task ARecordThatOnlyShareTheAddress_IsNeverErased_AndCountsAsSomebodyElse()
    {
        var ana = _w.Account(Email);
        _w.User("ana", "A", Email, Admin, ana.Id);
        _w.Person(32, "A", Email).PhoneNumber = Phone;
        _w.Db.SaveChanges();

        Assert.Equal("only_admin", (await Preview(ana)).Blockers.Single().Code);
        Assert.Equal(409, await Delete(ana));

        _w.Account("boss@x.com");
        _w.User("boss", "A", "boss@x.com", Admin);
        Assert.Equal(204, await Delete(ana));
        var juan = _w.Db.Persons.AsNoTracking().Single(p => p.PersonId == 32);
        Assert.Equal((Email, Phone, "Active"), (juan.Email, juan.PhoneNumber, juan.Status));
    }

    [PostgresFact]
    public async Task ThePreviewNamesEachRecord_WhenThereIsMoreThanOne()
    {
        var ana = Ana();
        Assert.Empty((await Preview(ana)).Records);
        _w.Person(40, "B", "ana.b@x.com", account: ana.Id);
        Assert.Equal(new[] { new DeletionRecord("P40", "Other"), new DeletionRecord("P30", "Techos Peña") }, (await Preview(ana)).Records);
    }

    private async Task<Guid> LatePunch(DateTime at)
    {
        using var later = _w.NewRequest();
        var db = later.ServiceProvider.GetRequiredService<ShiftWorkContext>();
        var id = Guid.NewGuid();
        db.ShiftEvents.Add(new ShiftEvent { EventLogId = id, CompanyId = "A", PersonId = 30, EventType = "clockin", EventDate = at, GeoLocation = Coordinates, CreatedAt = at });
        await db.SaveChangesAsync();
        return id;
    }

    private string? PlaceOf(Guid punch) => _w.Db.ShiftEvents.AsNoTracking().Single(e => e.EventLogId == punch).GeoLocation;

    private async Task SetStatus(string status)
    {
        using var office = _w.NewRequest();
        var db = office.ServiceProvider.GetRequiredService<ShiftWorkContext>();
        (await db.Persons.SingleAsync(p => p.PersonId == 30)).Status = status;
        await db.SaveChangesAsync();
    }

    [PostgresFact]
    public async Task SomebodyRehired_KeepsWhatTheyPunchAfterReturning()
    {
        var ana = Ana();
        Assert.Equal(204, await Delete(ana));
        await SetStatus("Active");
        var before = new DateTime(2020, 1, 1, 8, 0, 0, DateTimeKind.Utc);
        var after = Monday.AddYears(1);

        Assert.Equal(Coordinates, PlaceOf(await LatePunch(after)));
        await SetStatus("Inactive");
        Assert.Equal(Coordinates, PlaceOf(await LatePunch(after.AddDays(1))));
        Assert.Null(PlaceOf(await LatePunch(before)));
    }

    [PostgresFact]
    public async Task SomebodyRehiredWhoDeletesAgain_IsErasedAgain()
    {
        Assert.Equal(204, await Delete(Ana()));
        await SetStatus("Active");
        var again = _w.Account("ana2@x.com");
        _w.Db.ChangeTracker.Clear();
        _w.Db.Persons.Single(p => p.PersonId == 30).AccountId = again.Id;
        _w.Db.SaveChanges();

        Assert.Equal(204, await Delete(again));

        Assert.Null(_w.Db.Persons.AsNoTracking().Single(p => p.PersonId == 30).ReturnedAt);
        Assert.Null(PlaceOf(await LatePunch(new DateTime(2026, 1, 1, 8, 0, 0, DateTimeKind.Utc))));
    }

    [PostgresFact]
    public async Task WhetherAPhotoIsShared_IsLookedAtAfterwards()
    {
        var ana = Ana();
        _w.Person(50, "B", "sam@x.com").PhotoUrl = Face + "?signed=1";
        _w.Db.SaveChanges();
        Assert.Equal(204, (await Sut.DeleteAsync(ana.Id, Password, null)).Status);
        Assert.Equal("face-ana.jpg", _w.Db.PendingFileDeletions.AsNoTracking().Single().Key);
        await Afterwards();
        Assert.Empty(_removed);
        Assert.Empty(_w.Db.PendingFileDeletions.AsNoTracking().ToList());
    }

    [PostgresFact]
    public async Task ANoticeThatFails_IsTriedAFewTimes_AndHoldsNothingElseBack()
    {
        var ana = Ana();
        _w.Person(40, "B", "ana.b@x.com", account: ana.Id);
        _notices.FailFor = "A";
        Assert.Equal(204, await Delete(ana));
        Assert.Equal("B", _notices.Told.Single().CompanyId);
        Assert.Equal(1, _w.Db.PendingDepartureNotices.AsNoTracking().Single().Attempts);
        await Afterwards(); // not yet due again
        Assert.Equal(1, _w.Db.PendingDepartureNotices.AsNoTracking().Single().Attempts);
        for (var i = 0; i < 10; i++)
        {
            _w.Clock.Advance(TimeSpan.FromDays(1));
            await Afterwards();
        }
        Assert.Equal(AfterDeletion.MaxAttempts, _notices.Failed);
        Assert.Empty(_w.Db.PendingDepartureNotices.AsNoTracking().ToList());
    }

    [PostgresFact]
    public async Task TwoServers_TellANoticeOnce()
    {
        var ana = Ana();
        Assert.Equal(204, (await Sut.DeleteAsync(ana.Id, Password, null)).Status);
        var release = new TaskCompletionSource();
        _notices.Hold = release.Task;
        var first = Task.Run(Afterwards);
        await Task.Delay(1000);
        var second = Task.Run(Afterwards);
        await Task.Delay(1000);
        release.SetResult();
        await Task.WhenAll(first, second);
        Assert.Single(_notices.Told);
    }

    [PostgresFact]
    public async Task AColleagueWhoHadThatAddressAndChangedIt_KeepsTheirHistory()
    {
        var ana = Ana();
        _w.Person(31, "A", "luis@x.com");
        History("A", "Person", "31", "Email", Email);
        var created = History("A", "Person", "-5", null, null, $$"""{"Name":"P31","Email":"{{Email}}","Address":"5 Elm"}""");
        Assert.Equal(204, await Delete(ana));
        Assert.Contains("5 Elm", Row(created).Metadata);
        Assert.Contains(Email, Row(created).Metadata);
    }

    [PostgresFact]
    public async Task AClosedCompanysAddress_CanBeUsedAgain()
    {
        var ana = Alone();
        Assert.Equal(204, await Delete(ana));
        Assert.Equal("", _w.Db.Companies.AsNoTracking().Single(c => c.CompanyId == "A").Email);
    }

    [PostgresFact]
    public async Task TheMigration_CanRunAgainOverItself()
    {
        foreach (var operation in new ShiftWork.Api.Migrations.StoreRequirements().UpOperations)
        {
            var sql = Assert.IsType<Microsoft.EntityFrameworkCore.Migrations.Operations.SqlOperation>(operation).Sql;
            await _w.Db.Database.ExecuteSqlRawAsync(sql);
        }
    }

    [PostgresFact]
    public async Task AnswersInTheirOwnWords_AreErased_AndYesOrNoStays()
    {
        var ana = Ana();
        var punch = Punch(30, "clockout", Monday);
        _w.Db.KioskQuestions.AddRange(
            new KioskQuestion { KioskQuestionId = 1, CompanyId = "A", QuestionText = "Fit?", QuestionType = "yes_no" },
            new KioskQuestion { KioskQuestionId = 2, CompanyId = "A", QuestionText = "Anything?", QuestionType = "text" },
            new KioskQuestion { KioskQuestionId = 3, CompanyId = "A", QuestionText = "Where?", QuestionType = "multiple_choice", OptionsJson = """["Roof","Yard"]""" });
        _w.Db.KioskAnswers.AddRange(
            new KioskAnswer { ShiftEventId = punch, KioskQuestionId = 1, AnswerText = "Yes" },
            new KioskAnswer { ShiftEventId = punch, KioskQuestionId = 2, AnswerText = "migraine again" },
            new KioskAnswer { ShiftEventId = punch, KioskQuestionId = 3, AnswerText = "Roof" });
        _w.Db.SaveChanges();
        Assert.Equal(204, await Delete(ana));
        Assert.Equal(new[] { "Yes", KioskAnswers.Erased, "Roof" }, _w.Db.KioskAnswers.AsNoTracking().OrderBy(a => a.KioskQuestionId).Select(a => a.AnswerText).ToList());
    }

    [PostgresFact]
    public async Task AnAddressInSomebodyElsesApprovalNote_BecomesTheName()
    {
        var ana = Ana();
        _w.Person(31, "A", "luis@x.com");
        _w.Db.TimeOffRequests.Add(new TimeOffRequest { TimeOffRequestId = 9, CompanyId = "A", PersonId = 31, Status = "Cancelled", ApprovalNotes = $"↩ {Email}, 2027-01-20: came to work", StartDate = Monday, EndDate = Monday });
        _w.Db.SaveChanges();
        Assert.Equal(204, await Delete(ana));
        Assert.Equal("↩ P30, 2027-01-20: came to work", _w.Db.TimeOffRequests.AsNoTracking().Single().ApprovalNotes);
    }
}
