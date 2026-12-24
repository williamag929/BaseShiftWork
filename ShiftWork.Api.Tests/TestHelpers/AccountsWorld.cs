using System.Security.Claims;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using Moq;
using ShiftWork.Api.Authorization;
using ShiftWork.Api.Data;
using ShiftWork.Api.DTOs;
using ShiftWork.Api.Models;
using ShiftWork.Api.Services;
using ShiftWork.Api.Services.Accounts;

namespace ShiftWork.Api.Tests.TestHelpers;

public record SentEmail(string Kind, string To, string? Link)
{
    public string Token => Regex.Match(Link!, "token=(.+)$").Groups[1].Value;
}

public sealed class FakeAccountEmails : IAccountEmails
{
    public List<SentEmail> Sent { get; } = new();
    public void Queue(string kind, string to, string name, string? language, string? link = null, string? company = null) => Sent.Add(new SentEmail(kind, to, link));
    public SentEmail Last(string kind) => Sent.Last(e => e.Kind == kind);
    public int Count(string kind) => Sent.Count(e => e.Kind == kind);
}

/// <summary>The account services as Program.cs wires them, with a clock and a mailbox the test controls. Companies A and B.</summary>
public sealed class AccountsWorld : IDisposable
{
    public const int Admin = 1, Supervisor = 2, Employee = 3, EmployeeB = 4;
    public const string Password = "tejas rojas 2027", Other = "otra clave larga 9";
    public static readonly SigningKeys Keys = new("a-key-only-for-these-tests-0123456789", null);

    public FakeTimeProvider Clock { get; } = new(new DateTimeOffset(2027, 2, 1, 12, 0, 0, TimeSpan.Zero));
    public FakeAccountEmails Mail { get; } = new();
    public IMemoryCache Cache { get; } = new MemoryCache(new MemoryCacheOptions());
    private readonly ServiceProvider _root;
    private readonly IServiceScope _scope;

    public AccountsWorld(Action<IServiceCollection>? more = null)
    {
        var name = Guid.NewGuid().ToString();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDbContext<ShiftWorkContext>((sp, o) => o.UseTestDatabase(name).ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .AddInterceptors(sp.GetServices<IInterceptor>()));
        services.AddLoqzenAccounts();
        services.AddSingleton<TimeProvider>(Clock).AddSingleton(Cache).AddSingleton(Keys).AddSingleton<IAccountEmails>(Mail);
        services.AddScoped<IRoleSeedService, RoleSeedService>().AddScoped<IRoleGrantRule, RoleGrantRule>().AddScoped<IUserRoleService, UserRoleService>();
        services.AddScoped<IActingPersonService, ActingPersonService>().AddScoped<ICompanyUserService, CompanyUserService>();
        services.AddSingleton(new Mock<ISandboxService>().Object).AddSingleton(new Mock<IAuditLogService>().Object);
        more?.Invoke(services);
        _root = services.BuildServiceProvider();
        _scope = _root.CreateScope();

        Db.Companies.AddRange(Company("A", "Techos Peña"), Company("B", "Other"));
        Db.Permissions.AddRange(new Permission { PermissionId = 1, Key = "people.read", Name = "r" }, new Permission { PermissionId = 2, Key = "people.update", Name = "u" }, new Permission { PermissionId = 3, Key = "roles.update", Name = "a" });
        Role(Admin, "A", "Admin", 1, 2, 3);
        Role(Supervisor, "A", "Supervisor", 1, 2);
        Role(Employee, "A", "Employee", 1);
        Role(EmployeeB, "B", "Employee", 1);
        Db.SaveChanges();
    }

    public void Dispose() { _scope.Dispose(); _root.Dispose(); }

    public T Get<T>() where T : notnull => _scope.ServiceProvider.GetRequiredService<T>();
    public ShiftWorkContext Db => Get<ShiftWorkContext>();
    public IAccountService Accounts => Get<IAccountService>();
    public IAccountSessionService Sessions => Get<IAccountSessionService>();
    public IServiceScope NewRequest() => _root.CreateScope();

    private static Company Company(string id, string name) => new() { CompanyId = id, Name = name, Address = "", PhoneNumber = "", Email = $"{id}@company.com", TimeZone = "UTC" };

    private void Role(int id, string company, string name, params int[] permissions)
    {
        Db.Roles.Add(new Role { RoleId = id, CompanyId = company, Name = name, Description = "" });
        Db.RolePermissions.AddRange(permissions.Select(p => new RolePermission { RoleId = id, PermissionId = p }));
    }

    public Person Person(int id, string company, string email, string? bcryptOf = null, Guid? account = null, string status = "Active")
    {
        var person = new Person { PersonId = id, CompanyId = company, Name = $"P{id}", Email = email, Status = status, AccountId = account, PasswordHash = bcryptOf == null ? null : BCrypt.Net.BCrypt.HashPassword(bcryptOf, 4) };
        Db.Persons.Add(person);
        Db.SaveChanges();
        return person;
    }

    public CompanyUser User(string id, string company, string email, int role, Guid? account = null, int? person = null, bool active = true)
    {
        var user = new CompanyUser { CompanyUserId = id, Uid = $"uid-{id}", CompanyId = company, Email = email, DisplayName = id, AccountId = account, IsActive = active };
        Db.CompanyUsers.Add(user);
        Db.UserRoles.Add(new UserRole { CompanyUserId = id, CompanyId = company, RoleId = role });
        if (person != null) Db.CompanyUserProfiles.Add(new CompanyUserProfile { CompanyUserId = id, CompanyId = company, RoleId = role, PersonId = person, IsActive = true });
        Db.SaveChanges();
        return user;
    }

    public Account Account(string email, string? password = Password, bool confirmed = true)
    {
        var account = Accounts.New(email, "Ana", "es");
        // Task.Run leaves the few threads of xUnit. Without it, on a machine with few cores, they all wait for each other.
        if (password != null) Task.Run(() => Accounts.SetPasswordAsync(account, password)).GetAwaiter().GetResult();
        account.EmailConfirmed = confirmed;
        Db.Users.Add(account);
        Db.SaveChanges();
        return account;
    }

    public async Task<SessionTokens> SignIn(string email, string password = Password) =>
        (SessionTokens)(await Accounts.SignInAsync(new SignInRequest(email, password, "phone", "Pixel"), null)).Body!;

    /// <summary>A request of this account to a route of this company, after the claims transformation.</summary>
    public async Task<ClaimsPrincipal> In(string? company, Guid accountId)
    {
        var http = Http(company);
        var principal = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim("iss", AccountAccessToken.Issuer), new Claim("sub", accountId.ToString()), new Claim("sid", Guid.NewGuid().ToString()) }, "Bearer"));
        var transformation = new AccountClaimsTransformation(Db, new HttpContextAccessor { HttpContext = http });
        return await transformation.TransformAsync(await transformation.TransformAsync(principal));
    }

    public static DefaultHttpContext Http(string? company)
    {
        var http = new DefaultHttpContext();
        if (company != null) http.Features.Set<IRouteValuesFeature>(new RouteValuesFeature { RouteValues = new RouteValueDictionary { ["companyId"] = company } });
        return http;
    }

    public static ClaimsPrincipal Firebase(string uid) => new(new ClaimsIdentity(new[] { new Claim("iss", "https://securetoken.google.com/p"), new Claim(ClaimTypes.NameIdentifier, uid) }, "test"));
}
