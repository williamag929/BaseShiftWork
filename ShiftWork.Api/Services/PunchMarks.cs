using System;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace ShiftWork.Api.Services
{
    /// <summary>What only a correction may write on a punch: each of these changes how its time is checked or counted.</summary>
    public static class PunchMarks
    {
        private static readonly string[] CorrectionKeys = { "manualClockIn", "manualClockOut", "autoClockOut", "breakMinutes" };

        public static string? Remove(string? eventObject)
        {
            if (string.IsNullOrWhiteSpace(eventObject)) return eventObject;
            try
            {
                if (JsonNode.Parse(eventObject) is not JsonObject data) return null;
                var found = data.Select(p => p.Key).Where(k => CorrectionKeys.Contains(k, StringComparer.OrdinalIgnoreCase)).ToList();
                if (found.Count == 0) return eventObject;
                foreach (var key in found) data.Remove(key);
                return data.ToJsonString();
            }
            // A key written twice only shows when the object is read.
            catch (Exception ex) when (ex is JsonException or ArgumentException)
            {
                return null;
            }
        }
    }
}
