using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using ShiftWork.Api.Data;
using ShiftWork.Api.DTOs;
using ShiftWork.Api.Models;

namespace ShiftWork.Api.Services
{
    /// <param name="Status">"accepted" or "needs_manager" when StatusCode is 200.</param>
    /// <param name="Code">Why not: "taken", "closed", "changed" or "cannot".</param>
    public sealed record ShiftOfferOutcome(int StatusCode, string? Status = null, string? Code = null);

    public interface IShiftOfferService
    {
        /// <summary>Remembers who was asked and returns them: active people of the company who don't have the shift already.</summary>
        Task<IReadOnlyList<int>> OfferAsync(string companyId, ReplacementRequest request, Schedule shift, IEnumerable<int> personIds, ActingPerson actor);

        Task<IReadOnlyList<ShiftOfferDto>> OpenForAsync(string companyId, int personId);
        Task<ShiftOfferOutcome> AcceptAsync(string companyId, int offerId, string version, int personId, ActingPerson actor);
        Task<ShiftOfferOutcome> DeclineAsync(string companyId, int offerId, int personId);
        Task<ShiftOffersDto> ForShiftAsync(string companyId, int shiftId);
    }

    public class ShiftOfferService : IShiftOfferService
    {
        private const string Taken = "taken", Closed = "closed", Changed = "changed", Mine = "mine";

        private readonly ShiftWorkContext _context;
        private readonly IReplacementService _replacements;
        private readonly ICompanySettingsService _settings;
        private readonly PushNotificationService _push;
        private readonly TimeProvider _time;
        private readonly ILogger<ShiftOfferService> _logger;

        public ShiftOfferService(ShiftWorkContext context, IReplacementService replacements, ICompanySettingsService settings,
            PushNotificationService push, TimeProvider time, ILogger<ShiftOfferService> logger)
        {
            _context = context;
            _replacements = replacements;
            _settings = settings;
            _push = push;
            _time = time;
            _logger = logger;
        }

        public async Task<IReadOnlyList<int>> OfferAsync(string companyId, ReplacementRequest request, Schedule shift, IEnumerable<int> personIds, ActingPerson actor)
        {
            var asked = personIds.Distinct().ToList();
            var people = (await _context.Persons.AsNoTracking()
                    .Where(p => p.CompanyId == companyId && asked.Contains(p.PersonId) && p.Status == "Active")
                    .Select(p => p.PersonId).ToListAsync())
                .Where(id => id.ToString() != shift.PersonId).ToList();
            var known = await _context.ShiftOffers
                .Where(o => o.CompanyId == companyId && o.RequestId == request.RequestId).ToDictionaryAsync(o => o.PersonId);

            foreach (var personId in people)
            {
                if (!known.TryGetValue(personId, out var offer))
                    _context.ShiftOffers.Add(offer = new ShiftOffer { CompanyId = companyId, RequestId = request.RequestId, PersonId = personId });
                offer.OfferedAt = _time.GetUtcNow().UtcDateTime;
                offer.OfferedByPersonId = actor.PersonId;
                offer.OfferedByCompanyUserId = actor.CompanyUserId;
                offer.Answer = null;
                offer.AnsweredAt = null;
                offer.Holder = shift.PersonId;
                offer.StartDate = shift.StartDate;
                offer.EndDate = shift.EndDate;
                offer.LocationId = shift.LocationId;
            }
            await _context.SaveChangesAsync();
            return people;
        }

        public async Task<IReadOnlyList<ShiftOfferDto>> OpenForAsync(string companyId, int personId)
        {
            var rows = await (from offer in _context.ShiftOffers.AsNoTracking()
                              join request in _context.ReplacementRequests.AsNoTracking() on offer.RequestId equals request.RequestId
                              where offer.CompanyId == companyId && offer.PersonId == personId && offer.Answer != ShiftOffer.Declined
                                    && request.CompanyId == companyId && request.Status == "Open"
                              select new { offer, request }).ToListAsync();

            var found = new List<ShiftOfferDto>();
            foreach (var row in rows)
            {
                var shift = await ShiftAsync(companyId, row.request.ShiftId);
                if (await WhyOverAsync(companyId, row.offer, row.request, shift) != null) continue;

                var (wanted, isRest) = await _replacements.WouldGetAsync(companyId, shift!, personId);
                var span = WorkSpan.Of(wanted.StartDate, wanted.EndDate);
                found.Add(new ShiftOfferDto(row.offer.ShiftOfferId, Wall(span.Start), Wall(span.End), shift!.Location?.Name, isRest,
                    await WeekHoursAsync(companyId, personId, span), row.offer.Answer == ShiftOffer.Asked, ReplacementService.VersionOf(shift, isRest)));
            }
            return found.OrderBy(o => o.Start).ToList();
        }

        public async Task<ShiftOfferOutcome> AcceptAsync(string companyId, int offerId, string version, int personId, ActingPerson actor)
        {
            var offer = await _context.ShiftOffers.FirstOrDefaultAsync(o => o.CompanyId == companyId && o.ShiftOfferId == offerId && o.PersonId == personId);
            if (offer == null) return new ShiftOfferOutcome(404);
            var request = await RequestAsync(companyId, offer.RequestId);
            var shift = request == null ? null : await ShiftAsync(companyId, request.ShiftId);

            var over = await WhyOverAsync(companyId, offer, request, shift);
            // The answer to the first tap can be lost on the way.
            if (over == Mine) return new ShiftOfferOutcome(200, "accepted");
            if (over == null && offer.Answer == ShiftOffer.Declined) over = Closed;
            if (over != null) return new ShiftOfferOutcome(409, Code: over);

            var result = await _replacements.AcceptAsync(companyId, offer.RequestId, personId, acceptWarnings: false,
                new ActingPerson(personId, actor.CompanyUserId), version);
            if (result.Request != null)
            {
                await AnswerAsync(offer, ShiftOffer.Accepted);
                await TellWhoOfferedAsync(companyId, offer, "shift_offer_accepted", request!.ShiftId);
                return new ShiftOfferOutcome(200, "accepted");
            }

            if (result.Errors.Count == 0 && result.Warnings.Count > 0)
            {
                if (offer.Answer != ShiftOffer.Asked)
                {
                    await AnswerAsync(offer, ShiftOffer.Asked);
                    await TellWhoOfferedAsync(companyId, offer, "shift_offer_needs_manager", request!.ShiftId);
                }
                return new ShiftOfferOutcome(200, "needs_manager");
            }

            var now = await RequestAsync(companyId, offer.RequestId);
            var code = now?.Status == "Accepted" ? (now.AcceptedBy == personId ? Mine : Taken)
                : now?.Status != "Open" ? Closed
                : result.Errors.Contains(ReplacementService.ShiftChanged) ? Changed : "cannot";
            return code == Mine ? new ShiftOfferOutcome(200, "accepted") : new ShiftOfferOutcome(409, Code: code);
        }

        public async Task<ShiftOfferOutcome> DeclineAsync(string companyId, int offerId, int personId)
        {
            var offer = await _context.ShiftOffers.FirstOrDefaultAsync(o => o.CompanyId == companyId && o.ShiftOfferId == offerId && o.PersonId == personId);
            if (offer == null) return new ShiftOfferOutcome(404);
            if (offer.Answer is ShiftOffer.Declined or ShiftOffer.Accepted) return new ShiftOfferOutcome(200);

            await AnswerAsync(offer, ShiftOffer.Declined);
            var request = await RequestAsync(companyId, offer.RequestId);
            if (request?.Status == "Open" && !await _context.ShiftOffers.AsNoTracking()
                    .AnyAsync(o => o.CompanyId == companyId && o.RequestId == offer.RequestId && o.Answer != ShiftOffer.Declined))
                await TellWhoOfferedAsync(companyId, offer, "shift_offer_all_declined", request.ShiftId);
            return new ShiftOfferOutcome(200);
        }

        public async Task<ShiftOffersDto> ForShiftAsync(string companyId, int shiftId)
        {
            var request = await (from r in _context.ReplacementRequests.AsNoTracking()
                                 where r.CompanyId == companyId && r.ShiftId == shiftId
                                       && _context.ShiftOffers.Any(o => o.CompanyId == companyId && o.RequestId == r.RequestId)
                                 orderby r.RequestId descending
                                 select r).FirstOrDefaultAsync();
            if (request == null) return new ShiftOffersDto(null, null, Array.Empty<ShiftOfferAnswerDto>());

            var offers = await _context.ShiftOffers.AsNoTracking()
                .Where(o => o.CompanyId == companyId && o.RequestId == request.RequestId).ToListAsync();
            var ids = offers.Select(o => o.PersonId).ToList();
            var names = await _context.Persons.AsNoTracking().Where(p => p.CompanyId == companyId && ids.Contains(p.PersonId))
                .ToDictionaryAsync(p => p.PersonId, p => p.Name);
            var shift = await ShiftAsync(companyId, shiftId);

            var answers = new List<ShiftOfferAnswerDto>();
            foreach (var offer in offers)
            {
                var over = await WhyOverAsync(companyId, offer, request, shift);
                var answer = over == Mine ? "accepted"
                    : offer.Answer == ShiftOffer.Declined ? "declined"
                    : over == Changed ? "changed"
                    : over != null ? "closed"
                    : offer.Answer == ShiftOffer.Asked ? "asked" : "waiting";
                answers.Add(new ShiftOfferAnswerDto(offer.PersonId, names.GetValueOrDefault(offer.PersonId) ?? "", answer));
            }
            return new ShiftOffersDto(request.RequestId, request.Status, answers.OrderBy(a => a.Name).ToList());
        }

        /// <summary>Why the offer can no longer be answered; null while it can.</summary>
        private async Task<string?> WhyOverAsync(string companyId, ShiftOffer offer, ReplacementRequest? request, Schedule? shift)
        {
            if (request?.Status == "Accepted") return request.AcceptedBy == offer.PersonId ? Mine : Taken;
            if (request == null || shift == null || string.Equals(shift.Status, "void", StringComparison.OrdinalIgnoreCase)) return Closed;
            if (shift.PersonId != offer.Holder) return Taken;
            if (request.Status != "Open") return Closed;
            if (shift.StartDate != offer.StartDate || shift.EndDate != offer.EndDate || shift.LocationId != offer.LocationId) return Changed;
            if (!ShiftSnapshot.IsVisible(shift.Status)) return Closed;
            return await _replacements.CannotOpenAsync(companyId, shift.ScheduleId) != null ? Closed : null;
        }

        private Task<ReplacementRequest?> RequestAsync(string companyId, int requestId) =>
            _context.ReplacementRequests.AsNoTracking().FirstOrDefaultAsync(r => r.CompanyId == companyId && r.RequestId == requestId);

        private Task<Schedule?> ShiftAsync(string companyId, int shiftId) =>
            _context.Schedules.AsNoTracking().Include(s => s.Location).FirstOrDefaultAsync(s => s.CompanyId == companyId && s.ScheduleId == shiftId);

        private static DateTime Wall(DateTime value) => DateTime.SpecifyKind(value, DateTimeKind.Utc);

        private async Task<decimal> WeekHoursAsync(string companyId, int personId, WorkSpan shift)
        {
            var settings = await _settings.GetOrCreateSettings(companyId);
            var (from, to) = ShiftRules.Around(settings, shift.Start, shift.End);
            var person = personId.ToString();
            var saved = (await _context.Schedules.AsNoTracking()
                    .Where(s => s.CompanyId == companyId && s.PersonId == person && s.StartDate >= from && s.StartDate < to)
                    .Where(s => s.Status.ToLower() == "published" || s.Status.ToLower() == "locked")
                    .Select(s => new { s.StartDate, s.EndDate }).ToListAsync())
                .Select(s => WorkSpan.Of(s.StartDate, s.EndDate)).ToList();
            return Math.Round(ShiftRules.Evaluate(settings, shift, saved).WeekHours, 2);
        }

        private async Task AnswerAsync(ShiftOffer offer, string answer)
        {
            offer.Answer = answer;
            offer.AnsweredAt = _time.GetUtcNow().UtcDateTime;
            await _context.SaveChangesAsync();
        }

        // The answer is already saved, so a notice that fails must not look like a failed answer.
        private async Task TellWhoOfferedAsync(string companyId, ShiftOffer offer, string template, int shiftId)
        {
            try
            {
                var name = await _context.Persons.AsNoTracking().Where(p => p.CompanyId == companyId && p.PersonId == offer.PersonId)
                    .Select(p => p.Name).FirstOrDefaultAsync();
                await _push.NotifyShiftOfferAnswerAsync(companyId, offer.OfferedByPersonId, offer.OfferedByCompanyUserId, template,
                    name ?? "", offer.StartDate, shiftId);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Answer saved for offer {OfferId}, but the notification failed.", offer.ShiftOfferId);
            }
        }
    }
}
