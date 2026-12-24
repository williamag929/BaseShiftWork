using Microsoft.EntityFrameworkCore;
using ShiftWork.Api.Data;
using ShiftWork.Api.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;

namespace ShiftWork.Api.Services
{
    /// <summary>An answer to be written. The text is what was kept with a held punch, if anything.</summary>
    public record GivenAnswer(int KioskQuestionId, string AnswerText, string? QuestionText = null);

    public static class KioskAnswers
    {
        public const int MaxLength = 500;

        /// <summary>In place of what somebody typed, once they deleted their account.</summary>
        public const string Erased = "\u2014";

        private static readonly HashSet<string> YesOrNo = new(StringComparer.OrdinalIgnoreCase) { "yes", "no", "true", "false", "si", "s\u00ed" };

        /// <summary>Yes, no and one of the offered choices stay. Anything typed can say something about somebody's health.</summary>
        public static string WithoutTypedText(string answer, KioskQuestion? question)
        {
            if (YesOrNo.Contains(answer.Trim())) return answer;
            var offered = question is { QuestionType: "multiple_choice", OptionsJson: { } json }
                ? JsonSerializer.Deserialize<List<string>>(json) : null;
            return offered?.Contains(answer) == true ? answer : Erased;
        }

        /// <summary>
        /// Adds a punch's answers to the context without saving. One answer per question, none to another company's
        /// question. A question that no longer exists keeps its answer: it may have been deleted while this one was on its way.
        /// </summary>
        public static async Task AddAsync(ShiftWorkContext context, string companyId, Guid punchId, IEnumerable<GivenAnswer> given)
        {
            var answers = given.Where(a => !string.IsNullOrWhiteSpace(a.AnswerText)).DistinctBy(a => a.KioskQuestionId).ToList();
            if (answers.Count == 0) return;

            var questions = await QuestionsAsync(context, answers.Select(a => a.KioskQuestionId));
            var already = await context.KioskAnswers.Where(a => a.ShiftEventId == punchId).Select(a => a.KioskQuestionId).ToListAsync();

            foreach (var answer in answers)
            {
                var question = questions.GetValueOrDefault(answer.KioskQuestionId);
                if (already.Contains(answer.KioskQuestionId) || (question != null && !SameCompany(question.CompanyId, companyId))) continue;
                context.KioskAnswers.Add(new KioskAnswer
                {
                    ShiftEventId = punchId,
                    KioskQuestionId = answer.KioskQuestionId,
                    AnswerText = Cut(answer.AnswerText),
                    QuestionText = answer.QuestionText ?? question?.QuestionText,
                });
            }
        }

        /// <summary>
        /// Answers to keep with a held punch. The question's words are kept now: it can change or go before the
        /// office accepts the punch.
        /// </summary>
        public static async Task<string> ForHoldingAsync(ShiftWorkContext context, string companyId, IEnumerable<GivenAnswer> given)
        {
            var answers = given.Where(a => !string.IsNullOrWhiteSpace(a.AnswerText)).DistinctBy(a => a.KioskQuestionId).ToList();
            var questions = await QuestionsAsync(context, answers.Select(a => a.KioskQuestionId));
            return JsonSerializer.Serialize(answers
                .Select(a => (Answer: a, Question: questions.GetValueOrDefault(a.KioskQuestionId)))
                .Where(a => a.Question == null || SameCompany(a.Question.CompanyId, companyId))
                .Select(a => new GivenAnswer(a.Answer.KioskQuestionId, Cut(a.Answer.AnswerText), a.Question?.QuestionText)));
        }

        public static Task<Dictionary<int, KioskQuestion>> QuestionsAsync(ShiftWorkContext context, IEnumerable<int> ids)
        {
            var wanted = ids.Distinct().ToList();
            return context.KioskQuestions.AsNoTracking().Where(q => wanted.Contains(q.KioskQuestionId)).ToDictionaryAsync(q => q.KioskQuestionId);
        }

        public static bool SameCompany(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

        public static string Cut(string text) => text.Length > MaxLength ? text[..MaxLength] : text;
    }
}
