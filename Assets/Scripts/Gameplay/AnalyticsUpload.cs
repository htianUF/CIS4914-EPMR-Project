using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;

namespace Epmr.Gameplay
{
    [Serializable]
    public class SessionAnalytics
    {
        public string datetime { get; set; }
        public string client_session_id { get; set; }
        public int total_notes_pressed { get; set; }
        public int offnote_hits { get; set; }
        public int speed_level { get; set; }
        public int strength_level { get; set; }
        public int total_notes_spawned { get; set; }
        public double? completion_percentage { get; set; }
    }

    [Serializable]
    public class ShortPressAnalytics
    {
        public int song_id { get; set; }
        public int lane { get; set; }
        public double start_time { get; set; }
        public double accuracy { get; set; }
    }

    [Serializable]
    public class LongPressAnalytics
    {
        public int song_id { get; set; }
        public int lane { get; set; }
        public double start_time { get; set; }
        public double duration { get; set; }
        public double max_force { get; set; }
        public double avg_force { get; set; }
        public double seconds_sustained_above_target_force { get; set; }

    }

    [Serializable]
    public class AnalyticsSongRun
    {
        // The Functions SDK uses System.Text.Json, which serializes properties
        // by default. Keep transport objects separate from Unity's field records.
        public SessionAnalytics session { get; set; }
        public List<ShortPressAnalytics> short_presses { get; set; }
        public List<LongPressAnalytics> long_presses { get; set; }
    }

    public class AnalyticsReceipt
    {
        public List<SongRunReceipt> song_runs { get; set; }
    }

    public class SongRunReceipt
    {
        // Nullable values distinguish missing fields from legitimate zero counts.
        public int? song_run_index { get; set; }
        public int? session_id { get; set; }
        public int? short_press_count { get; set; }
        public int? long_press_count { get; set; }
    }

    public static class AnalyticsUpload
    {
        public static bool ReceiptMatches(string json, IList<AnalyticsSongRun> submitted)
        {
            if (string.IsNullOrWhiteSpace(json)) return false;
            AnalyticsReceipt receipt;
            try
            {
                receipt = JsonSerializer.Deserialize<AnalyticsReceipt>(json);
            }
            catch (JsonException)
            {
                return false;
            }
            if (receipt?.song_runs == null || receipt.song_runs.Count != submitted.Count)
                return false;

            var sessionIDs = new HashSet<int>();
            for (int index = 0; index < submitted.Count; index++)
            {
                SongRunReceipt saved = receipt.song_runs[index];
                if (saved == null || saved.song_run_index != index ||
                    saved.session_id.GetValueOrDefault() <= 0 ||
                    !sessionIDs.Add(saved.session_id.Value) ||
                    saved.short_press_count != submitted[index].short_presses.Count ||
                    saved.long_press_count != submitted[index].long_presses.Count)
                    return false;
            }
            return true;
        }

        // Validation belongs here before serialization: JSON cannot represent NaN
        // or Infinity, and the endpoint assumes valid gameplay measurements.
        public static List<AnalyticsSongRun> Prepare(
            IList<GameplaySession> runs, string userId)
        {
            if (string.IsNullOrEmpty(userId))
                throw new ArgumentException("Sign in before uploading analytics.");
            if (runs.Count == 0)
                throw new ArgumentException("There are no song runs to upload.");

            var songRuns = new List<AnalyticsSongRun>();
            foreach (GameplaySession run in runs)
            {
                SessionRecord session = run.Session;
                if (session.user_id != userId)
                    throw new ArgumentException("These song runs belong to a different signed-in user.");
                if (!DateTimeOffset.TryParse(session.datetime, CultureInfo.InvariantCulture,
                    DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
                    out DateTimeOffset startedAt))
                    throw new ArgumentException("The song run has an invalid start timestamp.");
                if (session.speed_level < 0 || session.strength_level < 0 || session.total_notes_spawned < 0)
                    throw new ArgumentException("Session levels and note counts must be nonnegative.");
                RequireNonnegative(session.completion_percentage, "Completion percentage");
                if (session.completion_percentage > 100)
                    throw new ArgumentException("Completion percentage must be at most 100.");

                foreach (ShortPressRecord press in run.ShortPresses)
                {
                    ValidatePress(press.lane, press.start_time, startedAt);
                    RequireNonnegative(press.accuracy, "Accuracy");
                }
                foreach (LongPressRecord press in run.LongPresses)
                {
                    ValidatePress(press.lane, press.start_time, startedAt);
                    RequireNonnegative(press.duration, "Duration");
                    RequireNonnegative(press.max_force, "Maximum force");
                    RequireNonnegative(press.avg_force, "Average force");
                    RequireNonnegative(press.seconds_sustained_above_target_force, "Sustained time");

                }
                songRuns.Add(new AnalyticsSongRun {
                    session = new SessionAnalytics {
                        datetime = session.datetime,
                        speed_level = session.speed_level,
                        strength_level = session.strength_level,
                        total_notes_spawned = session.total_notes_spawned,
                        total_notes_pressed = session.total_notes_pressed, offnote_hits = session.offnote_hits,
                        completion_percentage = null // TODO: define playlist session completion
                    },
                    short_presses = run.ShortPresses.Select(press => new ShortPressAnalytics {
                        song_id = press.song_id, lane = press.lane,
                        start_time = press.start_time,
                        accuracy = press.accuracy
                    }).ToList(),
                    long_presses = run.LongPresses.Select(press => new LongPressAnalytics {
                        song_id = press.song_id, lane = press.lane,
                        start_time = press.start_time,
                        duration = press.duration,
                        max_force = press.max_force,
                        avg_force = press.avg_force,
                        seconds_sustained_above_target_force = press.seconds_sustained_above_target_force,

                    }).ToList()
                });
            }
            return songRuns;
        }

        private static void ValidatePress(int lane, double seconds, DateTimeOffset startedAt)
        {
            if (lane < 0 || lane > 3)
                throw new ArgumentException("A press lane must be between 0 and 3.");
            RequireNonnegative(seconds, "Press start time");
            // The backend converts this offset to an absolute timestamp.
            double secondsRemaining = (DateTimeOffset.MaxValue - startedAt).TotalSeconds;
            if (seconds >= secondsRemaining)
                throw new ArgumentException("Press start time is outside the supported date range.");
        }

        private static void RequireNonnegative(double value, string field)
        {
            if (double.IsNaN(value) || double.IsInfinity(value) || value < 0)
                throw new ArgumentException(field + " must be a finite, nonnegative number.");
        }
    }
}
