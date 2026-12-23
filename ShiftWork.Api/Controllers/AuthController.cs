using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.DependencyInjection;
using ShiftWork.Api.Authorization;
using AutoMapper;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.Tokens;
using ShiftWork.Api.Data;
using ShiftWork.Api.DTOs;
using ShiftWork.Api.Helpers;
using ShiftWork.Api.Models;
using ShiftWork.Api.Services;
using ShiftWork.Api.Services.Accounts;
using System;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using BCrypt.Net;

namespace ShiftWork.Api.Controllers
{
    /// <summary>
    /// API controller for handling authentication.
    /// </summary>
    [ApiController]
    [Route("api/[controller]")]
    public class AuthController : ControllerBase
    {
        private readonly ShiftWorkContext _context;
        private readonly IMapper _mapper;
        private readonly ILogger<AuthController> _logger;
        private readonly IConfiguration _configuration;
        private readonly INotificationService _notificationService;
        private readonly ICompanyRegistrationService _registration;
        private readonly IAccountSessionService _sessions;

        /// <summary>
        /// Initializes a new instance of the <see cref="AuthController"/> class.
        /// </summary>
        public AuthController(
            ShiftWorkContext context,
            IMapper mapper,
            ILogger<AuthController> logger,
            IConfiguration configuration,
            INotificationService notificationService,
            ICompanyRegistrationService registration,
            IAccountSessionService sessions)
        {
            _registration = registration ?? throw new ArgumentNullException(nameof(registration));
            _sessions = sessions ?? throw new ArgumentNullException(nameof(sessions));
            _context = context ?? throw new ArgumentNullException(nameof(context));
            _mapper = mapper ?? throw new ArgumentNullException(nameof(mapper));
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
            _configuration = configuration ?? throw new ArgumentNullException(nameof(configuration));
            _notificationService = notificationService ?? throw new ArgumentNullException(nameof(notificationService));
        }

        /// <summary>
        /// DEV ONLY — sends a test email to verify SMTP configuration.
        /// Requires a valid admin JWT.
        /// </summary>
        [HttpPost("test-email")]
        [Authorize]
        public async Task<IActionResult> TestEmail([FromBody] TestEmailRequest request)
        {
            if (!HttpContext.RequestServices.GetRequiredService<IHostEnvironment>().IsDevelopment())
                return NotFound();
            if (string.IsNullOrWhiteSpace(request.To))
                return BadRequest(new { message = "'to' email address is required." });

            var smtpHost = _configuration["Smtp:Host"];
            var smtpPort = _configuration["Smtp:Port"];
            var smtpUser = _configuration["Smtp:Username"];
            var smtpFrom = _configuration["Smtp:From"] ?? _configuration["Email:From"];

            _logger.LogInformation(
                "[test-email] SMTP config — Host={Host} Port={Port} User={User} From={From}",
                smtpHost ?? "(not set)", smtpPort ?? "(not set)",
                smtpUser ?? "(not set)", smtpFrom ?? "(not set)");

            await _notificationService.SendEmailAsync(
                request.To,
                request.Subject ?? "ShiftWork SMTP Test",
                $"<p>This is a test email sent at <strong>{DateTime.UtcNow:u}</strong>.</p>" +
                $"<p>SMTP Host: <code>{smtpHost}</code> | Port: <code>{smtpPort}</code></p>");

            return Ok(new
            {
                message = $"Test email dispatched to {request.To}. Check the API logs for any SMTP errors.",
                smtpHost,
                smtpPort,
                smtpFrom
            });
        }

        /// <summary>
        /// Retrieves a user by their email address.
        /// </summary>
        /// <param name="id">The email address of the user.</param>
        /// <returns>The person associated with the email.</returns>
        // Anonymous because kiosk setup resolves its company from an email before any session exists.
        // Only the company id is returned: this used to send the whole Person, PIN and password hash included.
        [AllowAnonymous]
        [HttpGet("user/{id}")]
        [ProducesResponseType(typeof(CompanyLookupResponse), 200)]
        [ProducesResponseType(404)]
        [ProducesResponseType(500)]
        public async Task<ActionResult<CompanyLookupResponse>> GetUser(string id)
        {
            if (string.IsNullOrEmpty(id))
            {
                return BadRequest("User ID cannot be null or empty.");
            }

            try
            {
                var person = await _context.Persons.OrderBy(p => p.PersonId).FirstOrDefaultAsync(p => p.Email == id.Trim());

                if (person == null)
                {
                    return NotFound($"User with email '{id}' not found.");
                }

                return Ok(new CompanyLookupResponse(person.CompanyId));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "An error occurred while retrieving user with email {UserEmail}.", id);
                return StatusCode(500, "An internal server error occurred.");
            }
        }

        /// <summary>
        /// DEPRECATED — use POST /api/companies/{companyId}/people/{personId}/verify-pin, which is
        /// scoped to one company and rate-limited per person. Kept so older app builds keep working;
        /// now rate-limited per client IP, and scoped to CompanyId when the body includes it.
        /// </summary>
        [HttpPost("verify-pin")]
        [AllowAnonymous]
        [LegacyPinKioskKey]
        [EnableRateLimiting(RateLimitPolicies.PinVerifyLegacy)]
        public async Task<IActionResult> VerifyPin([FromBody] PinVerificationRequest request)
        {
            var companyId = request.CompanyId;
            if (string.IsNullOrWhiteSpace(companyId))
            {
                // Legacy clients send no company: fall back to the person's own company.
                companyId = await _context.Persons
                    .Where(p => p.PersonId == request.PersonId)
                    .Select(p => p.CompanyId)
                    .FirstOrDefaultAsync();
            }

            var result = await PinVerification.CheckAsync(_context, companyId ?? string.Empty, request.PersonId, request.Pin);
            if (result == PinCheckResult.NotFound)
            {
                return NotFound("Person not found or PIN not set.");
            }

            return Ok(new { verified = result == PinCheckResult.Verified });
        }

        [Authorize]
        [HttpGet("user")]
        public async Task<ActionResult<PersonDto>> GetCurrentUser()
        {
            var person = await FindOwnPersonAsync();
            return person == null ? NotFound("Person not found.") : Ok(_mapper.Map<PersonDto>(person));
        }

        private async Task<Person?> FindOwnPersonAsync()
        {
            // Without a company in the route, only an account with one employee record is clear.
            if (UserClaims.AccountId(User) is { } accountId)
            {
                var own = await _context.Persons.Where(p => p.AccountId == accountId && p.Status != "Inactive").Take(2).ToListAsync();
                return own.Count == 1 ? own[0] : null;
            }
            if (UserClaims.IsApiSession(User))
            {
                var companyId = User.FindFirstValue("companyId");
                return int.TryParse(User.FindFirstValue("personId"), out var id)
                    ? await _context.Persons.FirstOrDefaultAsync(p => p.PersonId == id && p.CompanyId == companyId)
                    : null;
            }
            var email = UserClaims.EmailFor(User, companyId: null);
            return email == null ? null : await _context.Persons.OrderBy(p => p.PersonId).FirstOrDefaultAsync(p => p.Email == email);
        }

        /// <summary>
        /// Registers a new customer: creates company, admin CompanyUser, and seeds sandbox data.
        /// Caller MUST send a valid Firebase ID token as Authorization: Bearer {token}.
        /// The FirebaseUid in the body MUST match the JWT sub claim.
        /// Rate-limited: max 5 attempts per IP per hour.
        /// </summary>
        [HttpPost("register")]
        [Authorize]
        [EnableRateLimiting("registration-limit")]
        [ProducesResponseType(typeof(CompanyRegistrationResponse), 201)]
        [ProducesResponseType(400)]
        [ProducesResponseType(401)]
        [ProducesResponseType(409)]
        [ProducesResponseType(429)]
        [ProducesResponseType(500)]
        public async Task<ActionResult<CompanyRegistrationResponse>> Register(
            [FromBody] CompanyRegistrationRequest request)
        {
            if (!ModelState.IsValid)
                return BadRequest(ModelState);

            // Require a valid Firebase Bearer token whose sub claim matches FirebaseUid.
            // This proves the caller owns the Firebase account they are registering.
            var tokenUid = User.FindFirst(ClaimTypes.NameIdentifier)?.Value
                ?? User.FindFirst("sub")?.Value;
            if (string.IsNullOrEmpty(tokenUid))
                return Unauthorized("A valid Firebase Bearer token is required.");
            if (tokenUid != request.FirebaseUid)
                return BadRequest("FirebaseUid does not match the authenticated token.");

            // Duplicate UID check
            var existingUser = await _context.CompanyUsers
                .FirstOrDefaultAsync(u => u.Uid == request.FirebaseUid);
            if (existingUser != null)
                return Conflict("A user account with this Firebase UID already exists.");

            // Duplicate company email check
            var existingCompany = await _context.Companies
                .FirstOrDefaultAsync(c => c.Email == request.CompanyEmail);
            if (existingCompany != null)
                return Conflict("A company with this email already exists.");

            try
            {
                _logger.LogInformation("{EventName} {Email}", FunnelEventNames.RegistrationStarted, request.UserEmail);
                var (company, companyUser) = await _registration.CreateAsync(
                    new NewCompany(request.CompanyName, request.CompanyEmail, request.CompanyPhone, request.TimeZone),
                    new NewOwner(request.FirebaseUid, request.UserEmail, request.UserDisplayName));
                _logger.LogInformation("{EventName} {CompanyId}", "registration_completed", company.CompanyId);

                var response = new CompanyRegistrationResponse
                {
                    CompanyId = company.CompanyId,
                    Plan = "Free",
                    TrialEndsAt = company.TrialEndsAt,
                    OnboardingStatus = "Pending",
                    AdminUser = _mapper.Map<CompanyUserDto>(companyUser)
                };

                return CreatedAtAction(nameof(Register), response);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Registration failed for {Email}", request.UserEmail);
                return StatusCode(500, "Registration failed. Please try again.");
            }
        }

        // ── API-based authentication (Firebase auth disabled for mobile) ──────────

        /// <summary>
        /// Authenticates a Person with email and password, returns a signed JWT.
        /// Firebase is NOT involved; use this from the mobile app when Firebase is disabled.
        /// </summary>
        [HttpPost("login")]
        [AllowAnonymous]
        [ProducesResponseType(200)]
        [ProducesResponseType(401)]
        public async Task<IActionResult> Login([FromBody] ApiLoginRequest request)
        {
            if (string.IsNullOrWhiteSpace(request.Email) || string.IsNullOrWhiteSpace(request.Password))
                return BadRequest("Email and password are required.");
            request = request with { Email = request.Email.Trim() };

            var attempts = HttpContext.RequestServices.GetRequiredService<LoginAttempts>();
            if (attempts.IsBlocked(request.Email))
                return StatusCode(429, new { message = "Too many attempts. Try again in 15 minutes." });

            // The same address can belong to people in several companies: use the one whose password matches.
            var candidates = await _context.Persons
                .Where(p => p.Email == request.Email && p.PasswordHash != null && p.PasswordHash != "" && p.Status != "Inactive")
                .OrderBy(p => p.PersonId)
                .ToListAsync();
            var person = candidates.FirstOrDefault(p => BCrypt.Net.BCrypt.Verify(request.Password, p.PasswordHash));
            if (person == null)
            {
                attempts.Failed(request.Email);
                return Unauthorized(new { message = "Invalid email or password." });
            }
            // This route has no way to ask for the code.
            if (await HasSecondStepAsync(person))
                return Unauthorized(new { message = "Update Loqzen to sign in with your second step." });
            attempts.Succeeded(request.Email);

            // Blocked by an admin on the web: no phone session either.
            if (await _context.CompanyUsers.AnyAsync(cu => cu.Email == person.Email && cu.CompanyId == person.CompanyId && !cu.IsActive))
                return Unauthorized(new { message = "Invalid email or password." });

            // Look up CompanyUser.Uid so the JWT subject matches what PermissionAuthorizationHandler
            // and UserRoleService use for role/permission lookups.
            var companyUser = await _context.CompanyUsers
                .FirstOrDefaultAsync(cu => cu.Email == person.Email && cu.CompanyId == person.CompanyId);

            // Auto-sync: if CompanyUserProfiles has roles but UserRoles doesn't, populate UserRoles
            if (companyUser != null)
            {
                var hasUserRoles = await _context.UserRoles
                    .AnyAsync(ur => ur.CompanyUserId == companyUser.CompanyUserId && ur.CompanyId == person.CompanyId);

                if (!hasUserRoles)
                {
                    var profileRoles = await _context.CompanyUserProfiles
                        .Where(p => p.CompanyUserId == companyUser.CompanyUserId
                                 && p.CompanyId == person.CompanyId
                                 && p.IsActive)
                        .Select(p => p.RoleId)
                        .ToListAsync();

                    if (profileRoles.Count > 0)
                    {
                        foreach (var roleId in profileRoles)
                        {
                            _context.UserRoles.Add(new UserRole
                            {
                                CompanyUserId = companyUser.CompanyUserId,
                                RoleId = roleId,
                                CompanyId = person.CompanyId
                            });
                        }
                        await _context.SaveChangesAsync();
                        _logger.LogInformation("Auto-synced {Count} role(s) to UserRoles for {Email} on login",
                            profileRoles.Count, person.Email);
                    }
                }
            }

            var token = await GenerateApiJwtAsync(person, companyUser?.Uid);
            _logger.LogInformation("API login successful for {Email}", person.Email);

            return Ok(new
            {
                token,
                personId = person.PersonId,
                companyId = person.CompanyId,
                email = person.Email,
                name = person.Name,
                photoUrl = person.PhotoUrl,
            });
        }

        /// <summary>
        /// Sets or updates the API password for a Person (BCrypt hashed).
        /// Requires an authenticated session (Firebase or API JWT).
        /// </summary>
        [HttpPost("set-password")]
        [Authorize]
        public async Task<IActionResult> SetPassword([FromBody] SetPasswordRequest request)
        {
            if (string.IsNullOrWhiteSpace(request.Password) || request.Password.Length < 6)
                return BadRequest("Password must be at least 6 characters.");

            // An account changes its password with the current one: api/auth/password/change.
            var person = UserClaims.AccountId(User) == null ? await FindOwnPersonAsync() : null;
            if (person == null || person.PersonId != request.PersonId)
                return StatusCode(403, new { message = "You can only change your own password." });

            person.PasswordHash = BCrypt.Net.BCrypt.HashPassword(request.Password);
            await _context.SaveChangesAsync();

            return Ok(new { success = true });
        }

        /// <summary>
        /// Syncs the API BCrypt password hash for the authenticated user.
        /// Called by the Angular/Mobile app after a successful Firebase sign-in
        /// (including after a Firebase password reset) so both auth systems stay in sync.
        /// The user identity is taken from the validated Firebase JWT — never from the request body.
        /// </summary>
        [HttpPost("sync-password")]
        [Authorize]
        public async Task<IActionResult> SyncPassword([FromBody] SyncPasswordRequest request)
        {
            if (string.IsNullOrWhiteSpace(request.Password) || request.Password.Length < 6)
                return BadRequest("Password must be at least 6 characters.");

            // Only a verified address: otherwise signing up with someone else's email would set their password.
            var email = UserClaims.EmailFor(User, companyId: null);
            if (email == null)
                return StatusCode(403, new { message = "Verify your email address first." });

            var person = await _context.Persons.OrderBy(p => p.PersonId).FirstOrDefaultAsync(p => p.Email == email);
            if (person == null)
                return NotFound(new { message = "No person record found for this account." });

            person.PasswordHash = BCrypt.Net.BCrypt.HashPassword(request.Password);
            await _context.SaveChangesAsync();

            return Ok(new { success = true });
        }

        // ── Helpers ──────────────────────────────────────────────────────────

        /// <summary>
        /// Activates an employee invite and sets their mobile login password.
        /// Replaces the Firebase-based complete-invite flow.
        /// Called by the mobile app when the employee taps the invite link.
        /// Anonymous — no existing auth session required.
        /// </summary>
        [HttpPost("accept-invite")]
        [AllowAnonymous]
        [ProducesResponseType(200)]
        [ProducesResponseType(400)]
        [ProducesResponseType(404)]
        public async Task<IActionResult> AcceptInvite([FromBody] AcceptInviteRequest request)
        {
            if (string.IsNullOrWhiteSpace(request.Token) ||
                string.IsNullOrWhiteSpace(request.Password) ||
                request.Password.Length < 6)
                return BadRequest("A valid invite token and a password of at least 6 characters are required.");

            // Find the pending CompanyUser by token (Uid = "invite_{guid}")
            var companyUser = await _context.CompanyUsers
                .FirstOrDefaultAsync(u => u.Uid == request.Token && u.CompanyId == request.CompanyId);

            if (companyUser == null || !InviteToken.IsValid(companyUser))
                return NotFound(new { message = "Invalid or expired invite token." });

            // Email must match what was on the invite
            if (!string.Equals(companyUser.Email, request.Email, StringComparison.OrdinalIgnoreCase))
                return BadRequest(new { message = "Email address does not match the invite." });

            // Find the Person record
            var person = await _context.Persons
                .FirstOrDefaultAsync(p => p.PersonId == request.PersonId && p.CompanyId == request.CompanyId);

            if (person == null)
                return NotFound(new { message = "Employee record not found." });

            // The person id comes from the link, so it must be the person who was invited.
            if (!string.Equals(person.Email, companyUser.Email, StringComparison.OrdinalIgnoreCase))
                return BadRequest(new { message = "This invitation is for another employee." });

            if (await HasSecondStepAsync(person))
                return Unauthorized(new { message = "Update Loqzen to sign in with your second step." });

            // Set password and activate CompanyUser
            // Only this company's phone password. A company chooses its employees' emails, so nothing here may
            // touch the account, which can belong to other companies too.
            person.PasswordHash = BCrypt.Net.BCrypt.HashPassword(request.Password);
            companyUser.Uid = $"api_{Guid.NewGuid():N}";   // stable non-invite UID
            companyUser.EmailVerified = true;
            companyUser.UpdatedAt = DateTime.UtcNow;

            // Sync roles from CompanyUserProfiles → UserRoles so permissions work immediately
            var profileRoles = await _context.CompanyUserProfiles
                .Where(p => p.CompanyUserId == companyUser.CompanyUserId
                         && p.CompanyId == request.CompanyId
                         && p.IsActive)
                .Select(p => p.RoleId)
                .ToListAsync();

            if (profileRoles.Count > 0)
            {
                // Remove any stale UserRoles for this CompanyUser
                var existingRoles = await _context.UserRoles
                    .Where(ur => ur.CompanyUserId == companyUser.CompanyUserId && ur.CompanyId == request.CompanyId)
                    .ToListAsync();
                if (existingRoles.Count > 0)
                    _context.UserRoles.RemoveRange(existingRoles);

                foreach (var roleId in profileRoles)
                {
                    _context.UserRoles.Add(new UserRole
                    {
                        CompanyUserId = companyUser.CompanyUserId,
                        RoleId = roleId,
                        CompanyId = request.CompanyId
                    });
                }
            }

            await _context.SaveChangesAsync();

            // Issue a JWT so the user is immediately logged in after accepting.
            // Pass the new CompanyUser.Uid as subject so all Uid-based auth lookups work.
            var token = await GenerateApiJwtAsync(person, companyUser.Uid);
            _logger.LogInformation("Invite accepted: PersonId={PersonId}, CompanyId={CompanyId}, Roles={Roles}",
                person.PersonId, person.CompanyId, string.Join(",", profileRoles));

            return Ok(new
            {
                token,
                personId = person.PersonId,
                companyId = person.CompanyId,
                email = person.Email,
                name = person.Name,
                photoUrl = person.PhotoUrl,
            });
        }

        // ── Helpers ───────────────────────────────────────────────────────────────

        /// <summary>
        /// Generates an API JWT. Pass <paramref name="companyUserUid"/> so the token subject
        /// matches <c>CompanyUser.Uid</c>, which is required by PermissionAuthorizationHandler
        /// and UserRoleService. Falls back to personId when no CompanyUser record exists.
        /// </summary>
        private async Task<bool> HasSecondStepAsync(Person person) =>
            person.AccountId != null && await _context.Users.AnyAsync(a => a.Id == person.AccountId && a.TwoFactorEnabled);

        private async Task<string> GenerateApiJwtAsync(Person person, string? companyUserUid = null)
        {
            int expirationDays = int.TryParse(_configuration["JwtSettings:ExpirationDays"], out var d) ? d : 30;
            Guid? sessionId = person.AccountId is { } accountId ? await _sessions.StartForOldPhoneAsync(accountId, expirationDays) : null;
            // Program.cs already refused to start a server with a missing or published key.
            return ApiToken.Create(person, companyUserUid, ApiToken.ResolveSecret(_configuration, isDevelopment: true), expirationDays, sessionId);
        }
    }

        // ── Request DTOs (local to avoid cluttering the DTOs folder) ─────────────────

    public record ApiLoginRequest(string Email, string Password);
    public record SetPasswordRequest(int PersonId, string Password);
    public record SyncPasswordRequest(string Password);
    public record TestEmailRequest(string To, string? Subject);

    /// <summary>
    /// Payload for the accept-invite endpoint (no Firebase required).
    /// The token + companyId + personId come from the invite URL query params.
    /// </summary>
    public record AcceptInviteRequest(
        string Token,
        string CompanyId,
        int PersonId,
        string Email,
        string Password
    );

    public record CompanyLookupResponse(string CompanyId);
}
