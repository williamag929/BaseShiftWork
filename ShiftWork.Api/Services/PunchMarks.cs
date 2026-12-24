using System;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace ShiftWork.Api.Services
{
    /// <summary>What a punch's EventObject says about how its time is checked and counted.</summary>
    public readonly record struct PunchMark(int? LocationId, bool AutoClockOut, bool ManualClockIn, bool ManualClockOut, int? BreakMinutes)
    {
        public bool Manual => ManualClockIn || ManualClockOut;
    }

    /// <summary>
    /// The one reading of those marks: the hours, the checks on a new punch and the removal of what only a correction
    /// may write have to agree on what is a mark.
    /// </summary>
    public static class PunchMarks
    {
        private static readonly string[] CorrectionKeys = { "manualclockin", "manualclockout", "autoclockout", "breakminutes", "photoat" };

        private static string Name(string key) => key.ToLowerInvariant();

        public static PunchMark Read(string? eventObject)
        {
            if (string.IsNullOrWhiteSpace(eventObject)) return default;
            try
            {
                using var doc = JsonDocument.Parse(eventObject);
                if (doc.RootElement.ValueKind != JsonValueKind.Object) return default;

                int? location = null, pause = null;
                bool auto = false, manualIn = false, manualOut = false;
                foreach (var property in doc.RootElement.EnumerateObject())
                {
                    var set = property.Value.ValueKind == JsonValueKind.True;
                    switch (Name(property.Name))
                    {
                        case "locationid": location = ReadInt(property.Value) is > 0 and var id ? id : null; break;
                        case "breakminutes": pause = ReadInt(property.Value) is >= 0 and var minutes ? minutes : null; break;
                        case "autoclockout": auto = set; break;
                        case "manualclockin": manualIn |= set; break;
                        case "manualclockout": manualOut |= set; break;
                    }
                }
                return new PunchMark(location, auto, manualIn, manualOut, pause);
            }
            catch (JsonException)
            {
                return default;
            }
        }

        public static string? Remove(string? eventObject)
        {
            if (string.IsNullOrWhiteSpace(eventObject)) return eventObject;
            try
            {
                if (JsonNode.Parse(eventObject) is not JsonObject data) return null;
                var found = data.Select(p => p.Key).Where(k => CorrectionKeys.Contains(Name(k))).ToList();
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

        private static int? ReadInt(JsonElement value) => value.ValueKind switch
        {
            JsonValueKind.Number when value.TryGetInt32(out var number) => number,
            JsonValueKind.String when int.TryParse(value.GetString(), out var number) => number,
            _ => null,
        };
    }
}
