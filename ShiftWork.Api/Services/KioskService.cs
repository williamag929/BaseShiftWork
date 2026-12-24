using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using ShiftWork.Api.Data;
using ShiftWork.Api.DTOs;
using ShiftWork.Api.Helpers;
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
        // Wrong PINs make one person on one tablet wait. Only punches tapped close together add up, so a saved
        // queue sent at once is not taken for guessing; the daily figure bounds guesses with made-up times.
        private const int MaxWrongPins = 10;
        private const int MaxWrongPinsPerDay = 50;
        private static readonly TimeSpan WrongPinWindow = TimeSpan.FromMinutes(15);
        private const int RefusedPageSize = 20;

        private readonly ShiftWorkContext _context;
        private readonly IShiftEventService _shiftEventService;
        private readonly IConfiguration? _configuration;
        private readonly KioskSecretBox _secrets;

        // Optional so existing tests and callers that build the service directly keep working.
        public KioskService(ShiftWorkContext context, IShiftEventService shiftEventService, IConfiguration? configuration = null,
            KioskSecretBox? secrets = null)
        {
            _context = context;
            _shiftEventService = shiftEventService;
            _configuration = configuration;
            _secrets = secrets ?? new KioskSecretBox();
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

        /// <summary>The options to store, or an <see cref="ArgumentException"/> whose message is the code of what is wrong.</summary>
        private static string? CheckedOptions(string type, List<string>? options)
        {
            if (type is "text" or "yes_no") return null;
            if (type != "multiple_choice") throw new ArgumentException("question_type");
            var choices = (options ?? new()).Select(o => o?.Trim() ?? string.Empty).Where(o => o.Length > 0).Distinct().ToList();
            return choices.Count >= 2 ? JsonSerializer.Serialize(choices) : throw new ArgumentException("question_options");
        }

        // ── Public endpoints ─────────────────────────────────────────────────────

        public async Task<List<KioskQuestionDto>> GetActiveQuestionsAsync(string companyId)
        {
            var questions = await _context.KioskQuestions
                .Where(q => q.CompanyId == companyId && q.IsActive)
                .OrderBy(q => q.DisplayOrder)
                .ToListAsync();
            return questions.Select(ToDto).ToList();
        }

        public async Task PostAnswersAsync(List<KioskAnswer> answers)
        {
            var punches = answers.Select(a => a.ShiftEventId).Distinct().ToList();
            var companies = await _context.ShiftEvents.AsNoTracking()
                .Where(e => punches.Contains(e.EventLogId))
                .ToDictionaryAsync(e => e.EventLogId, e => e.CompanyId);
            foreach (var group in answers.GroupBy(a => a.ShiftEventId))
            {
                if (!companies.TryGetValue(group.Key, out var company)) continue;
                // One at a time per punch: answers sent twice at once would each find none and both be kept.
                await using var only = await DevicePunches.LockAsync(_context, $"answers|{group.Key}");
                await KioskAnswers.AddAsync(_context, company, group.Key, group.Select(a => new GivenAnswer(a.KioskQuestionId, a.AnswerText)));
                await _context.SaveChangesAsync();
                if (only != null) await only.CommitAsync();
            }
        }

        public Task<List<KioskEmployeeDto>> GetKioskEmployeesAsync(string companyId) =>
            EmployeesAsync(_context.Persons.Where(p => p.CompanyId == companyId && p.Status == "Active"));

        public Task<List<KioskEmployeeDto>> GetKioskEmployeesOfAsync(string companyId, IReadOnlyCollection<int> personIds)
        {
            var ids = personIds.ToList();
            return EmployeesAsync(_context.Persons.Where(p => p.CompanyId == companyId && p.Status == "Active" && ids.Contains(p.PersonId)));
        }

        private static async Task<List<KioskEmployeeDto>> EmployeesAsync(IQueryable<Person> people)
        {
            return await people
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
                HasNfcTag = !string.IsNullOrEmpty(location.NfcTagKey),
            };
        }

        /// <summary>The company's key pair. One that this server can no longer open is replaced.</summary>
        private async Task<KioskPinKey> PinKeyAsync(string companyId)
        {
            var key = await _context.KioskPinKeys.FirstOrDefaultAsync(k => k.CompanyId == companyId);
            if (key != null && _secrets.Open(companyId, key.PrivateKey) != null) return key;

            using var rsa = RSA.Create(2048);
            if (key == null)
            {
                key = new KioskPinKey { CompanyId = companyId };
                _context.KioskPinKeys.Add(key);
            }
            key.PublicKey = Convert.ToBase64String(rsa.ExportSubjectPublicKeyInfo());
            key.PrivateKey = _secrets.Seal(companyId, rsa.ExportPkcs8PrivateKey());
            try
            {
                await _context.SaveChangesAsync();
                return key;
            }
            catch (DbUpdateException)
            {
                // Another tablet of the company asked first: all of them must get that key.
                _context.Entry(key).State = EntityState.Detached;
                var winner = await _context.KioskPinKeys.AsNoTracking().FirstOrDefaultAsync(k => k.CompanyId == companyId);
                if (winner == null) throw;
                return winner;
            }
        }

        public async Task<KioskClockResponse> ClockFromKioskAsync(string companyId, KioskClockRequest request)
        {
            // As phones: only a photo uploaded here is kept. The punch is never refused for it.
            if (!PhotoLinks.IsOurs(request.PhotoUrl, _configuration == null ? PhotoFile.DefaultBucket : PhotoFile.Bucket(_configuration)))
                request.PhotoUrl = null;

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
            if (refused != null) throw Rejection();

            var tapped = request.EventDate is not { } date ? now
                : date.Kind == DateTimeKind.Local ? date.ToUniversalTime()
                : DateTime.SpecifyKind(date, DateTimeKind.Utc);

            DateTime eventDate;
            try
            {
                eventDate = PunchTime.Resolve(request.EventDate, now);
            }
            catch (ArgumentException)
            {
                await KeepRefusedAsync(companyId, request, eventId, tapped, now, tapped > now ? "future" : "too_old");
                throw Rejection();
            }

            await CheckPinAsync(companyId, request, person, eventId, tapped, now);

            await using var only = await DevicePunches.LockAsync(_context, companyId, request.PersonId);
            var same = (request.EventLogId.HasValue
                    ? await _context.ShiftEvents.AsNoTracking().FirstOrDefaultAsync(e =>
                        e.EventLogId == eventId && e.CompanyId == companyId && e.PersonId == request.PersonId)
                    : null)
                ?? await DevicePunches.FindSameAsync(_context, companyId, request.PersonId, PunchTypes.Normalize(request.EventType), eventDate);
            if (same != null)
            {
                if (same.EventLogId != eventId) await AddMissingAsync(same.EventLogId, request);
                if (only != null) await only.CommitAsync();
                return ToClockResponse(same, person);
            }

            if (await DevicePunches.IsInactiveAsync(_context, companyId, request.PersonId))
            {
                await KeepRefusedAsync(companyId, request, eventId, tapped, now, "inactive");
                if (only != null) await only.CommitAsync();
                throw Rejection();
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

            if (request.Answers != null)
                await KioskAnswers.AddAsync(_context, companyId, eventId, request.Answers.Select(a => new GivenAnswer(a.KioskQuestionId, a.AnswerText)));

            try
            {
                await _context.SaveChangesAsync();
            }
            catch (DbUpdateException) when (request.EventLogId.HasValue)
            {
                // A concurrent retry inserted the same event id first: return that one.
                if (only != null) await only.RollbackAsync();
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
            if (only != null) await only.CommitAsync();

            return ToClockResponse(shiftEvent, person);
        }

        // The phone recorded this punch first: what only the tablet asked for must not be lost.
        private async Task AddMissingAsync(Guid eventLogId, KioskClockRequest request)
        {
            var stored = await _context.ShiftEvents.FirstAsync(e => e.EventLogId == eventLogId);
            if (string.IsNullOrEmpty(stored.PhotoUrl) && !string.IsNullOrEmpty(request.PhotoUrl)) stored.PhotoUrl = request.PhotoUrl;
            if (request.Answers != null)
                await KioskAnswers.AddAsync(_context, stored.CompanyId!, eventLogId, request.Answers.Select(a => new GivenAnswer(a.KioskQuestionId, a.AnswerText)));
            await _context.SaveChangesAsync();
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

        // One answer for every reason, so that nothing is learned by trying: the reason is only in the office.
        private static KioskPunchRejectedException Rejection() =>
            new(403, "This punch was not accepted. The office has it.", "not_accepted");

        private static KioskPunchRejectedException Wait(TimeSpan time) =>
            new(429, "Too many wrong PINs. Try again later.", retryAfter: time);

        /// <summary>
        /// Activated tablets, tablets that seal the PIN and every tablet of a company that requires activation are
        /// checked. For the others it depends on KioskSettings:EnforcePinOnClock, off by default.
        /// </summary>
        private async Task<bool> ChecksPinAsync(string companyId, KioskClockRequest request) =>
            EnforcePin || request.FromActivatedTablet || request.PinProof != null ||
            await _context.CompanySettings.AnyAsync(s => s.CompanyId == companyId && s.KioskRequireDeviceKey);

        /// <summary>
        /// Returns when the punch can go on. Otherwise keeps it for the office and throws. An unknown site
        /// (no LocationId) is treated as PIN-required.
        /// </summary>
        private async Task CheckPinAsync(string companyId, KioskClockRequest request, Person person, Guid eventId, DateTime tapped, DateTime now)
        {
            if (!await ChecksPinAsync(companyId, request)) return;

            async Task Hold(string reason)
            {
                await KeepRefusedAsync(companyId, request, eventId, tapped, now, reason);
                throw Rejection();
            }

            if (request.LocationId.HasValue)
            {
                var location = await _context.Locations.AsNoTracking().FirstOrDefaultAsync(l =>
                    l.LocationId == request.LocationId.Value && l.CompanyId == companyId);
                if (location == null) await Hold("unknown_site");
                // Rules are those at the tap: a tablet did not ask for a PIN before the site did.
                if (!location!.RequirePin || location.RequirePinSince > tapped) return;
            }

            if (string.IsNullOrEmpty(request.Pin) && string.IsNullOrEmpty(request.PinProof)) await Hold("missing_pin");
            if (string.IsNullOrEmpty(person.Pin)) await Hold("no_pin");

            var pin = string.IsNullOrEmpty(request.PinProof) ? request.Pin : await OpenProofAsync(companyId, request);

            // Counting and adding happen under one lock, or requests sent at once would all pass the count.
            await using var transaction = _context.Database.IsNpgsql() ? await _context.Database.BeginTransactionAsync() : null;
            if (transaction != null)
                await _context.Database.ExecuteSqlInterpolatedAsync(
                    $"SELECT pg_advisory_xact_lock(hashtextextended({$"kiosk-pin|{companyId}|{person.PersonId}"}, 0))");

            var tablet = Cut(request.TabletId, 100) ?? string.Empty;
            var wrong = _context.KioskRefusedPunches.Where(r => r.CompanyId == companyId && r.PersonId == person.PersonId &&
                r.Tablet == tablet && r.Reason == "wrong_pin");
            var lately = now - WrongPinWindow;
            var from = tapped - WrongPinWindow;
            var to = tapped + WrongPinWindow;
            // Asked before the PIN is looked at, so that waiting says nothing about it.
            if (await wrong.CountAsync(r => r.RecordedAt > lately && r.EventDate >= from && r.EventDate <= to) >= MaxWrongPins)
                throw Wait(WrongPinWindow);
            var yesterday = now.AddDays(-1);
            if (await wrong.CountAsync(r => r.RecordedAt > yesterday) >= MaxWrongPinsPerDay) throw Wait(TimeSpan.FromHours(1));

            if (pin != null && BCrypt.Net.BCrypt.Verify(pin, person.Pin)) return;

            await KeepRefusedAsync(companyId, request, eventId, tapped, now,
                pin == null ? "unverifiable" : person.PinChangedAt > tapped ? "pin_changed" : "wrong_pin");
            if (transaction != null) await transaction.CommitAsync();
            throw Rejection();
        }

        /// <summary>The PIN inside a proof, or null when it can't be opened or is not for this very punch.</summary>
        private async Task<string?> OpenProofAsync(string companyId, KioskClockRequest request)
        {
            var key = await _context.KioskPinKeys.AsNoTracking().FirstOrDefaultAsync(k => k.CompanyId == companyId);
            var privateKey = key == null ? null : _secrets.Open(companyId, key.PrivateKey);
            if (privateKey == null)
            {
                // Tablets take the new one with their next configuration.
                if (key != null) await PinKeyAsync(companyId);
                return null;
            }

            try
            {
                using var rsa = RSA.Create();
                rsa.ImportPkcs8PrivateKey(privateKey, out _);
                var parts = Encoding.UTF8.GetString(rsa.Decrypt(Convert.FromBase64String(request.PinProof!), RSAEncryptionPadding.OaepSHA256))
                    .Split('|', 6);
                // eventLogId|personId|eventType|eventDate|locationId|pin
                var matches = parts.Length == 6 &&
                    Guid.TryParse(parts[0], out var punch) && punch == request.EventLogId &&
                    parts[1] == request.PersonId.ToString(CultureInfo.InvariantCulture) &&
                    parts[2] == request.EventType &&
                    DateTimeOffset.TryParse(parts[3], CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var at) &&
                    request.EventDate is { } sent &&
                    Math.Abs((at.UtcDateTime - (sent.Kind == DateTimeKind.Local ? sent.ToUniversalTime() : sent)).TotalMilliseconds) < 1 &&
                    (parts[4].Length == 0 || parts[4] == request.LocationId?.ToString(CultureInfo.InvariantCulture));
                return matches ? parts[5] : null;
            }
            catch (Exception ex) when (ex is FormatException or CryptographicException)
            {
                return null;
            }
        }

        private static string? Cut(string? value, int length) => value?.Length > length ? value[..length] : value;

        private async Task KeepRefusedAsync(string companyId, KioskClockRequest request, Guid eventId, DateTime tapped, DateTime now, string reason)
        {
            if (!await DevicePunches.RoomToHoldAsync(_context, companyId, request.PersonId)) throw Wait(TimeSpan.FromHours(1));

            var answers = request.Answers is { Count: > 0 }
                ? await KioskAnswers.ForHoldingAsync(_context, companyId, request.Answers.Select(a => new GivenAnswer(a.KioskQuestionId, a.AnswerText)))
                : null;
            // Under the person's lock, so that it is not missed while their account is being deleted.
            await using var only = await DevicePunches.LockAsync(_context, companyId, request.PersonId);
            var row = new KioskRefusedPunch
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
                AnswersJson = answers,
                Tablet = Cut(request.TabletId, 100) ?? string.Empty,
                Reason = reason,
                RecordedAt = now,
            };
            _context.KioskRefusedPunches.Add(row);
            try
            {
                await _context.SaveChangesAsync();
                if (only != null) await only.CommitAsync();
            }
            catch (DbUpdateException)
            {
                if (only != null) await only.RollbackAsync();
                // Only the same punch arriving twice at once is fine; any other failure must reach the tablet, which tries again.
                _context.Entry(row).State = EntityState.Detached;
                if (!await _context.KioskRefusedPunches.AnyAsync(r => r.CompanyId == companyId && r.EventLogId == eventId)) throw;
            }
        }

        public async Task<KioskRefusedPageDto> GetRefusedPunchesAsync(string companyId, int page = 1, SiteScope? scope = null)
        {
            var open = _context.KioskRefusedPunches.AsNoTracking()
                .Where(r => r.CompanyId == companyId && r.ReviewedAt == null);
            if (scope is { Limited: true })
            {
                var (allowed, people) = (scope.Sites.ToList(), scope.People.ToList());
                open = open.Where(r => r.LocationId != null && allowed.Contains(r.LocationId.Value) && people.Contains(r.PersonId));
            }
            var punches = await open
                .OrderByDescending(r => r.EventDate).ThenByDescending(r => r.KioskRefusedPunchId)
                .Skip((Math.Max(page, 1) - 1) * RefusedPageSize)
                .Take(RefusedPageSize)
                .ToListAsync();
            var ids = punches.Select(r => r.PersonId).Distinct().ToList();
            var names = await _context.Persons.AsNoTracking()
                .Where(p => p.CompanyId == companyId && ids.Contains(p.PersonId))
                .ToDictionaryAsync(p => p.PersonId, p => p.Name);
            var sites = await _context.Locations.AsNoTracking()
                .Where(l => l.CompanyId == companyId)
                .ToDictionaryAsync(l => l.LocationId);

            return new KioskRefusedPageDto(punches.Select(r =>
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
                    Source = r.Tablet == DevicePunches.PhoneSource ? "phone" : "tablet",
                    ArrivedLateHours = (int)Math.Max(0, (r.RecordedAt - r.EventDate).TotalHours),
                };
            }).ToList(), await open.CountAsync());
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

        public async Task<List<KioskQuestionDto>> GetAllQuestionsAsync(string companyId)
        {
            var questions = await _context.KioskQuestions
                .Where(q => q.CompanyId == companyId)
                .OrderBy(q => q.DisplayOrder)
                .ToListAsync();
            return questions.Select(ToDto).ToList();
        }

        public async Task<KioskQuestionDto> GetQuestionAsync(string companyId, int questionId)
        {
            var q = await _context.KioskQuestions
                .FirstOrDefaultAsync(q => q.KioskQuestionId == questionId && q.CompanyId == companyId)
                ?? throw new KeyNotFoundException($"Question {questionId} not found.");
            return ToDto(q);
        }

        public async Task<KioskQuestionDto> CreateQuestionAsync(string companyId, CreateKioskQuestionDto dto)
        {
            var options = CheckedOptions(dto.QuestionType, dto.Options);
            var question = new KioskQuestion
            {
                CompanyId    = companyId,
                QuestionText = dto.QuestionText,
                QuestionType = dto.QuestionType,
                OptionsJson  = options,
                IsRequired   = dto.IsRequired,
                IsActive     = dto.IsActive,
                DisplayOrder = dto.DisplayOrder,
            };
            _context.KioskQuestions.Add(question);
            await _context.SaveChangesAsync();
            return ToDto(question);
        }

        public async Task<KioskQuestionDto> UpdateQuestionAsync(string companyId, int questionId, UpdateKioskQuestionDto dto)
        {
            var question = await _context.KioskQuestions
                .FirstOrDefaultAsync(q => q.KioskQuestionId == questionId && q.CompanyId == companyId)
                ?? throw new KeyNotFoundException($"Question {questionId} not found.");

            var options = CheckedOptions(dto.QuestionType, dto.Options);
            question.QuestionText = dto.QuestionText;
            question.QuestionType = dto.QuestionType;
            question.OptionsJson  = options;
            question.IsRequired   = dto.IsRequired;
            question.IsActive     = dto.IsActive;
            question.DisplayOrder = dto.DisplayOrder;

            await _context.SaveChangesAsync();
            return ToDto(question);
        }

        public async Task DeleteQuestionAsync(string companyId, int questionId)
        {
            var question = await _context.KioskQuestions
                .FirstOrDefaultAsync(q => q.KioskQuestionId == questionId && q.CompanyId == companyId)
                ?? throw new KeyNotFoundException($"Question {questionId} not found.");

            _context.KioskQuestions.Remove(question);
            await _context.SaveChangesAsync();
        }
    }
}
