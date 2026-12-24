using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using ShiftWork.Api.Models;
using ShiftWork.Api.Services;

namespace ShiftWork.Api.Data
{
    /// <summary>
    /// A punch can arrive after its person deleted their account: kept on a tablet, or accepted by the office.
    /// The hours count; photo, place, device and typed answers are not stored. Done where everything is saved,
    /// so that no route can forget it.
    /// </summary>
    internal static class ErasedPeople
    {
        // Until they are back everything is covered; once back, only what happened before, whatever their status becomes.
        private sealed record Gone(string CompanyId, int PersonId, DateTime ErasedAt, DateTime? ReturnedAt, bool Inactive)
        {
            public bool Covers(string? companyId, int personId, DateTime at) =>
                personId == PersonId && string.Equals(companyId, CompanyId, StringComparison.OrdinalIgnoreCase) && (ReturnedAt is { } back ? at < back : Inactive || at <= ErasedAt);
        }

        public static async Task ForgetAsync(ShiftWorkContext db, bool sync, CancellationToken cancel = default)
        {
            var changed = db.ChangeTracker.Entries().Where(e => e.State is EntityState.Added or EntityState.Modified).ToList();
            var punches = changed.Select(e => e.Entity).OfType<ShiftEvent>().ToList();
            var held = changed.Select(e => e.Entity).OfType<KioskRefusedPunch>().ToList();
            var answers = changed.Where(e => e.State == EntityState.Added).Select(e => e.Entity).OfType<KioskAnswer>().ToList();
            if (punches.Count == 0 && held.Count == 0 && answers.Count == 0) return;

            async Task<List<T>> Read<T>(IQueryable<T> query) => sync ? query.ToList() : await query.ToListAsync(cancel);

            // Answers can come on their own, after their punch.
            var answered = punches.ToDictionary(p => p.EventLogId);
            var missing = answers.Select(a => a.ShiftEventId).Distinct().Where(id => !answered.ContainsKey(id)).ToList();
            if (missing.Count > 0)
                foreach (var punch in await Read(db.ShiftEvents.AsNoTracking().Where(e => missing.Contains(e.EventLogId))))
                    answered[punch.EventLogId] = punch;

            var ids = answered.Values.Select(p => p.PersonId).Concat(held.Select(h => h.PersonId)).Distinct().ToList();
            if (ids.Count == 0) return;
            var gone = (await Read(db.Persons.AsNoTracking().Where(p => ids.Contains(p.PersonId) && p.ErasedAt != null)
                    .Select(p => new { p.CompanyId, p.PersonId, p.ErasedAt, p.ReturnedAt, p.Status })))
                .Select(p => new Gone(p.CompanyId, p.PersonId, p.ErasedAt!.Value, p.ReturnedAt, p.Status == "Inactive")).ToList();
            if (gone.Count == 0) return;

            bool Erased(string? company, int person, DateTime at) => gone.Any(g => g.Covers(company, person, at));

            var questionIds = answers.Select(a => a.KioskQuestionId).ToList();
            var typed = held.Where(h => h.AnswersJson != null && Erased(h.CompanyId, h.PersonId, h.EventDate))
                .ToDictionary(h => h, h => JsonSerializer.Deserialize<List<GivenAnswer>>(h.AnswersJson!)!);
            questionIds.AddRange(typed.Values.SelectMany(v => v).Select(a => a.KioskQuestionId));
            var questions = (await Read(db.KioskQuestions.AsNoTracking().Where(q => questionIds.Contains(q.KioskQuestionId))))
                .ToDictionary(q => q.KioskQuestionId);

            var photos = new HashSet<string>(StringComparer.Ordinal);
            foreach (var punch in punches.Where(p => Erased(p.CompanyId, p.PersonId, p.EventDate)))
            {
                if (punch.PhotoUrl != null) photos.Add(punch.PhotoUrl);
                punch.PhotoUrl = punch.GeoLocation = punch.KioskDevice = null;
                punch.GeofenceDistanceMeters = null;
            }
            foreach (var punch in held.Where(h => Erased(h.CompanyId, h.PersonId, h.EventDate)))
            {
                if (punch.PhotoUrl != null) photos.Add(punch.PhotoUrl);
                punch.PhotoUrl = punch.GeoLocation = punch.KioskDevice = null;
            }
            foreach (var (punch, given) in typed)
                punch.AnswersJson = JsonSerializer.Serialize(given.Select(a =>
                    a with { AnswerText = KioskAnswers.WithoutTypedText(a.AnswerText, questions.GetValueOrDefault(a.KioskQuestionId)) }));
            foreach (var answer in answers)
                if (answered.TryGetValue(answer.ShiftEventId, out var punch) && Erased(punch.CompanyId, punch.PersonId, punch.EventDate))
                    answer.AnswerText = KioskAnswers.WithoutTypedText(answer.AnswerText, questions.GetValueOrDefault(answer.KioskQuestionId));

            var now = DateTime.UtcNow;
            foreach (var url in photos)
            {
                // The address, not yet the file's name: FileDeletions knows which storage is ours.
                var address = url.Split('?')[0];
                if (address.Length <= 1024)
                    db.PendingFileDeletions.Add(new PendingFileDeletion { Bucket = "", Key = address, CreatedAt = now, NextAttemptAt = now });
            }
        }
    }
}
