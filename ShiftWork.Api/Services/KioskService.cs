using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using ShiftWork.Api.Data;
using ShiftWork.Api.DTOs;
using ShiftWork.Api.Models;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

namespace ShiftWork.Api.Services
{
    public class KioskService : IKioskService
    {
        private const int MaxWrongPins = 10;
        private static readonly TimeSpan WrongPinWindow = TimeSpan.FromMinutes(15);

        private readonly ShiftWorkContext _context;
        private readonly IShiftEventService _shiftEventService;
        private readonly IConfiguration? _configuration;

        // Optional so existing tests and callers that build the service directly keep working.
        public KioskService(ShiftWorkContext context, IShiftEventService shiftEventService, IConfiguration? configuration = null)
        {
            _context = context;
            _shiftEventService = shiftEventService;
            _configuration = configuration;
        }

        private bool EnforcePin =>
            bool.TryParse(_configuration?["KioskSettings:EnforcePinOnClock"], out var enforce) && enforce;

        // ── Helpers ──────────────────────────────────────────────────────────────

        private static KioskQuestionDto ToDto(KioskQuestion q) => new()
        {
            QuestionId    = q.KioskQuestionId,
            CompanyId     = q.CompanyId,
            QuestionText  = q.QuestionText,
            QuestionType  = q.QuestionType,
            Options       = string.IsNullOrWhiteSpace(q.OptionsJson)
                                ? null
                                : JsonSerializer.Deserialize<List<string>>(q.OptionsJson),
            IsRequired    = q.IsRequired,
            IsActive      = q.IsActive,
            DisplayOrder  = q.DisplayOrder,
        };

        private static string? SerializeOptions(List<string>? options) =>
            (options == null || options.Count == 0)
                ? null
                : JsonSerializer.Serialize(options);

        // ── Public endpoints ─────────────────────────────────────────────────────

        public async Task<List<KioskQuestionDto>> GetActiveQuestionsAsync(int companyId)
        {
            var questions = await _context.KioskQuestions
                .Where(q => q.CompanyId == companyId && q.IsActive)
                .OrderBy(q => q.DisplayOrder)
                .ToListAsync();
            return questions.Select(ToDto).ToList();
        }

        public async Task PostAnswersAsync(List<KioskAnswer> answers)
        {
            _context.KioskAnswers.AddRange(answers);
            await _context.SaveChangesAsync();
        }

        public async Task<List<KioskEmployeeDto>> GetKioskEmployeesAsync(string companyId)
        {
            return await _context.Persons
                .Where(p => p.CompanyId == companyId && p.Status == "Active")
                .OrderBy(p => p.Name)
                .Select(p => new KioskEmployeeDto
                {
                    PersonId = p.PersonId,
                    Name = p.Name,
                    PhotoUrl = p.PhotoUrl,
                    StatusShiftWork = p.StatusShiftWork,
                    PhotoExempt = p.PhotoExempt,
                })
                .ToListAsync();
        }

        public async Task<KioskConfigDto?> GetKioskConfigAsync(string companyId, int locationId)
        {
            var location = await _context.Locations
                .AsNoTracking()
                .FirstOrDefaultAsync(l => l.LocationId == locationId && l.CompanyId == companyId);
            if (location == null) return null;

            return new KioskConfigDto
            {
                RequirePin = location.RequirePin,
                RequirePhoto = location.RequirePhoto,
                QuestionsOnClockOutOnly = true,
                PinPublicKey = (await PinKeyAsync(companyId)).PublicKey,
            };
        }

        private async Task<KioskPinKey> PinKeyAsync(string companyId)
        {
            var key = await _context.KioskPinKeys.AsNoTracking().FirstOrDefaultAsync(k => k.CompanyId == companyId);
            if (key != null) return key;

            using var rsa = RSA.Create(2048);
            key = new KioskPinKey
            {
                CompanyId = companyId,
                PublicKey = Convert.ToBase64String(rsa.ExportSubjectPublicKeyInfo()),
                PrivateKey = Convert.ToBase64String(rsa.ExportPkcs8PrivateKey()),
            };
            _context.KioskPinKeys.Add(key);
            try
            {
                await _context.SaveChangesAsync();
                return key;
            }
            catch (DbUpdateException)
            {
                // Another tablet of the company asked first: all of them must get that key.
                _context.ChangeTracker.Clear();
                return await _context.KioskPinKeys.AsNoTracking().FirstAsync(k => k.CompanyId == companyId);
            }
        }

        public async Task<KioskClockResponse> ClockFromKioskAsync(string companyId, KioskClockRequest request)
        {
            var person = await _context.Persons
                .FirstOrDefaultAsync(p => p.PersonId == request.PersonId && p.CompanyId == companyId);
            if (person == null)
                throw new ArgumentException($"Person {request.PersonId} not found in company {companyId}.");

            var eventId = request.EventLogId ?? Guid.NewGuid();

            // A retried punch returns the original result instead of creating a second event.
            if (request.EventLogId.HasValue)
            {
                var existing = await _context.ShiftEvents.AsNoTracking()
                    .FirstOrDefaultAsync(e => e.EventLogId == eventId);
                if (existing != null)
                {
                    if (existing.CompanyId != companyId || existing.PersonId != request.PersonId)
                        throw new KioskPunchRejectedException(409, "This event id was already used for a different punch.");
                    return ToClockResponse(existing, person);
                }
            }

            var now = DateTime.UtcNow;

            // A refused punch keeps its answer, so sending it again is not a new attempt.
            var refused = await _context.KioskRefusedPunches.AsNoTracking()
                .FirstOrDefaultAsync(r => r.CompanyId == companyId && r.EventLogId == eventId);
            if (refused != null) throw Rejection(refused.Reason);

            DateTime eventDate;
            try
            {
                eventDate = PunchTime.Resolve(request.EventDate, now);
            }
            catch (ArgumentException) when (request.EventDate < now)
            {
                await KeepRefusedAsync(companyId, request, eventId, now, "too_old");
                throw;
            }

            var problem = await PinProblemAsync(companyId, request, person, now);
            if (problem != null)
            {
                await KeepRefusedAsync(companyId, request, eventId, now, problem);
                if (problem == "unknown_site")
                    throw new ArgumentException($"Location {request.LocationId} not found in company {companyId}.");
                throw Rejection(problem);
            }

            var shiftEvent = new ShiftEvent
            {
                EventLogId = eventId,
                EventDate = eventDate,
                EventType = PunchTypes.Normalize(request.EventType),
                CompanyId = companyId,
                PersonId = request.PersonId,
                PhotoUrl = request.PhotoUrl,
                GeoLocation = request.GeoLocation,
                KioskDevice = request.KioskDevice,
                CreatedAt = now,
            };
            _context.ShiftEvents.Add(shiftEvent);

            if (request.Answers != null && request.Answers.Count > 0)
            {
                var answers = request.Answers.Select(a => new KioskAnswer
                {
                    ShiftEventId = eventId,
                    KioskQuestionId = a.KioskQuestionId,
                    AnswerText = a.AnswerText,
                }).ToList();
                _context.KioskAnswers.AddRange(answers);
            }

            try
            {
                await _context.SaveChangesAsync();
            }
            catch (DbUpdateException) when (request.EventLogId.HasValue)
            {
                // A concurrent retry inserted the same event id first: return that one.
                _context.ChangeTracker.Clear();
                var winner = await _context.ShiftEvents.AsNoTracking().FirstOrDefaultAsync(e =>
                    e.EventLogId == eventId && e.CompanyId == companyId && e.PersonId == request.PersonId);
                if (winner != null) return ToClockResponse(winner, person);
                throw;
            }

            // Kiosk devices are enrolled to a fixed site (request.LocationId), so this always
            // resolves a geofence target; it also fixes StatusShiftWork, which previously never
            // updated for kiosk clock-ins (see ShiftEventService.CreateShiftEventAsync for the
            // mobile/API-direct equivalent of this same logic).
            await _shiftEventService.ApplyStatusAndGeofenceAsync(shiftEvent, request.LocationId);

            return ToClockResponse(shiftEvent, person);
        }

        private static KioskClockResponse ToClockResponse(ShiftEvent e, Person person) => new()
        {
            EventLogId = e.EventLogId,
            // Installed kiosk apps compare this against the names they sent.
            EventType = PunchTypes.Normalize(e.EventType) switch
            {
                PunchTypes.ClockIn => "ClockIn",
                PunchTypes.ClockOut => "ClockOut",
                _ => e.EventType ?? string.Empty,
            },
            EventDate = e.EventDate,
            PersonName = person.Name,
        };

        private static KioskPunchRejectedException Rejection(string reason) =>
            new(403, "A valid PIN is required at this site.", reason);

        /// <summary>
        /// Activated tablets, tablets that seal the PIN and every tablet of a company that requires activation are
        /// checked. For the others it depends on KioskSettings:EnforcePinOnClock, off by default.
        /// </summary>
        private async Task<bool> ChecksPinAsync(string companyId, KioskClockRequest request) =>
            EnforcePin || request.FromActivatedTablet || request.PinProof != null ||
            await _context.CompanySettings.AnyAsync(s => s.CompanyId == companyId && s.KioskRequireDeviceKey);

        /// <summary>Why the punch can't be accepted, or null. An unknown site (no LocationId) is treated as PIN-required.</summary>
        private async Task<string?> PinProblemAsync(string companyId, KioskClockRequest request, Person person, DateTime now)
        {
            if (!await ChecksPinAsync(companyId, request)) return null;

            if (request.LocationId.HasValue)
            {
                var location = await _context.Locations.AsNoTracking().FirstOrDefaultAsync(l =>
                    l.LocationId == request.LocationId.Value && l.CompanyId == companyId);
                if (location == null) return "unknown_site";
                if (!location.RequirePin) return null;
            }

            if (string.IsNullOrEmpty(request.Pin) && string.IsNullOrEmpty(request.PinProof)) return "missing_pin";
            if (string.IsNullOrEmpty(person.Pin)) return "no_pin";

            var since = now - WrongPinWindow;
            var wrong = await _context.KioskRefusedPunches.CountAsync(r => r.CompanyId == companyId &&
                r.PersonId == person.PersonId && r.Reason == "wrong_pin" && r.RecordedAt > since);
            if (wrong >= MaxWrongPins) return "too_many_attempts";

            var pin = string.IsNullOrEmpty(request.PinProof) ? request.Pin : await OpenProofAsync(companyId, request);
            return pin != null && BCrypt.Net.BCrypt.Verify(pin, person.Pin) ? null : "wrong_pin";
        }

        /// <summary>The PIN inside a proof, or null when the proof is not for this very punch and person.</summary>
        private async Task<string?> OpenProofAsync(string companyId, KioskClockRequest request)
        {
            var key = await _context.KioskPinKeys.AsNoTracking().FirstOrDefaultAsync(k => k.CompanyId == companyId);
            if (key == null) return null;
            try
            {
                using var rsa = RSA.Create();
                rsa.ImportPkcs8PrivateKey(Convert.FromBase64String(key.PrivateKey), out _);
                var parts = Encoding.UTF8.GetString(rsa.Decrypt(Convert.FromBase64String(request.PinProof!), RSAEncryptionPadding.OaepSHA256))
                    .Split('|');
                return parts.Length == 3 && Guid.TryParse(parts[0], out var punch) && punch == request.EventLogId &&
                    parts[1] == request.PersonId.ToString(CultureInfo.InvariantCulture)
                    ? parts[2]
                    : null;
            }
            catch (Exception ex) when (ex is FormatException or CryptographicException)
            {
                return null;
            }
        }

        private async Task KeepRefusedAsync(string companyId, KioskClockRequest request, Guid eventId, DateTime now, string reason)
        {
            static string? Cut(string? value, int length) => value?.Length > length ? value[..length] : value;
            var tapped = request.EventDate is not { } date ? now
                : date.Kind == DateTimeKind.Local ? date.ToUniversalTime()
                : DateTime.SpecifyKind(date, DateTimeKind.Utc);

            _context.KioskRefusedPunches.Add(new KioskRefusedPunch
            {
                CompanyId = companyId,
                PersonId = request.PersonId,
                EventLogId = eventId,
                EventType = PunchTypes.Normalize(request.EventType),
                EventDate = tapped,
                LocationId = request.LocationId,
                KioskDevice = Cut(request.KioskDevice, 200),
                PhotoUrl = Cut(request.PhotoUrl, 2048),
                GeoLocation = Cut(request.GeoLocation, 200),
                Reason = reason,
                RecordedAt = now,
            });
            try
            {
                await _context.SaveChangesAsync();
            }
            catch (DbUpdateException)
            {
                // The same punch arrived twice at once and is already kept.
                _context.ChangeTracker.Clear();
            }
        }

        public async Task<List<KioskRefusedPunchDto>> GetRefusedPunchesAsync(string companyId)
        {
            var punches = await _context.KioskRefusedPunches.AsNoTracking()
                .Where(r => r.CompanyId == companyId && r.ReviewedAt == null)
                .OrderByDescending(r => r.EventDate)
                .Take(200)
                .ToListAsync();
            var ids = punches.Select(r => r.PersonId).Distinct().ToList();
            var names = await _context.Persons.AsNoTracking()
                .Where(p => p.CompanyId == companyId && ids.Contains(p.PersonId))
                .ToDictionaryAsync(p => p.PersonId, p => p.Name);
            var sites = await _context.Locations.AsNoTracking()
                .Where(l => l.CompanyId == companyId)
                .ToDictionaryAsync(l => l.LocationId);

            return punches.Select(r =>
            {
                var site = r.LocationId is { } id && sites.TryGetValue(id, out var found) ? found : null;
                var utc = DateTime.SpecifyKind(r.EventDate, DateTimeKind.Utc);
                return new KioskRefusedPunchDto
                {
                    KioskRefusedPunchId = r.KioskRefusedPunchId,
                    PersonId = r.PersonId,
                    PersonName = names.GetValueOrDefault(r.PersonId) ?? string.Empty,
                    EventType = r.EventType,
                    EventDate = utc,
                    LocalTime = !string.IsNullOrEmpty(site?.TimeZone) && TimeZoneInfo.TryFindSystemTimeZoneById(site.TimeZone, out var zone)
                        ? TimeZoneInfo.ConvertTimeFromUtc(utc, zone).ToString("yyyy-MM-ddTHH:mm", CultureInfo.InvariantCulture)
                        : null,
                    LocationName = site?.Name,
                    PhotoUrl = r.PhotoUrl,
                    Reason = r.Reason,
                };
            }).ToList();
        }

        public async Task<bool> MarkRefusedPunchReviewedAsync(string companyId, int refusedPunchId)
        {
            var punch = await _context.KioskRefusedPunches
                .FirstOrDefaultAsync(r => r.KioskRefusedPunchId == refusedPunchId && r.CompanyId == companyId);
            if (punch == null) return false;

            punch.ReviewedAt ??= DateTime.UtcNow;
            await _context.SaveChangesAsync();
            return true;
        }

        // ── Management CRUD ───────────────────────────────────────────────────────

        public async Task<List<KioskQuestionDto>> GetAllQuestionsAsync(int companyId)
        {
            var questions = await _context.KioskQuestions
                .Where(q => q.CompanyId == companyId)
                .OrderBy(q => q.DisplayOrder)
                .ToListAsync();
            return questions.Select(ToDto).ToList();
        }

        public async Task<KioskQuestionDto> GetQuestionAsync(int companyId, int questionId)
        {
            var q = await _context.KioskQuestions
                .FirstOrDefaultAsync(q => q.KioskQuestionId == questionId && q.CompanyId == companyId)
                ?? throw new KeyNotFoundException($"Question {questionId} not found.");
            return ToDto(q);
        }

        public async Task<KioskQuestionDto> CreateQuestionAsync(int companyId, CreateKioskQuestionDto dto)
        {
            var question = new KioskQuestion
            {
                CompanyId    = companyId,
                QuestionText = dto.QuestionText,
                QuestionType = dto.QuestionType,
                OptionsJson  = SerializeOptions(dto.Options),
                IsRequired   = dto.IsRequired,
                IsActive     = dto.IsActive,
                DisplayOrder = dto.DisplayOrder,
            };
            _context.KioskQuestions.Add(question);
            await _context.SaveChangesAsync();
            return ToDto(question);
        }

        public async Task<KioskQuestionDto> UpdateQuestionAsync(int companyId, int questionId, UpdateKioskQuestionDto dto)
        {
            var question = await _context.KioskQuestions
                .FirstOrDefaultAsync(q => q.KioskQuestionId == questionId && q.CompanyId == companyId)
                ?? throw new KeyNotFoundException($"Question {questionId} not found.");

            question.QuestionText = dto.QuestionText;
            question.QuestionType = dto.QuestionType;
            question.OptionsJson  = SerializeOptions(dto.Options);
            question.IsRequired   = dto.IsRequired;
            question.IsActive     = dto.IsActive;
            question.DisplayOrder = dto.DisplayOrder;

            await _context.SaveChangesAsync();
            return ToDto(question);
        }

        public async Task DeleteQuestionAsync(int companyId, int questionId)
        {
            var question = await _context.KioskQuestions
                .FirstOrDefaultAsync(q => q.KioskQuestionId == questionId && q.CompanyId == companyId)
                ?? throw new KeyNotFoundException($"Question {questionId} not found.");

            _context.KioskQuestions.Remove(question);
            await _context.SaveChangesAsync();
        }
    }
}
